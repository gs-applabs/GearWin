using System.IO;
using System.Security.Principal;
using Microsoft.Win32;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// Disposable GitHub-hosted Windows runner only; does nothing anywhere else. A synthetic Run entry, the real Task
// Scheduler and the real protected checkpoint; nothing of the user's is touched.
public class NativeStartupDelayRecoveryTests
{
    // Creating is only reported as done when the registered task reads back as requested.
    [Fact]
    public async Task WeeklyMaintenanceTaskIsConfirmedAsRegistered()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted")
        {
            Console.WriteLine("Native task fixture needs a disposable hosted runner; NOT RUN here.");
            return;
        }

        string task = "GearWinFixture-Weekly-" + Guid.NewGuid().ToString("N");
        var xml = TaskSchedulerService.BuildWeeklyTaskXml(Environment.ExpandEnvironmentVariables(@"%SystemRoot%\System32\cmd.exe"),
            "/c exit 0", TaskSchedulerService.CurrentUserId(), "GearWin fixture");
        try
        {
            bool created = await TaskSchedulerService.CreateAsync(task, xml, replace: false);
            var (_, registered) = await RecoveryMetadataProbe.TaskQueryAsync(task, xml: true);
            Assert.True(created, registered);
        }
        finally
        {
            if (await TaskSchedulerService.ExistsAsync(task)) await TaskSchedulerService.DeleteAsync(task);
        }
    }

    [Fact]
    public void UnattendedLogsAreWrittenWhereOnlyAdministratorsCanChangeThem()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted")
        {
            Console.WriteLine("Protected log fixture needs an elevated disposable runner; NOT RUN here.");
            return;
        }

        string name = "GearWinFixture-" + Guid.NewGuid().ToString("N") + ".log";
        string path = AdvancedToolsService.WriteUnattendedLog(name, "first|", append: true);
        try
        {
            Assert.Equal(path, AdvancedToolsService.WriteUnattendedLog(name, "second|", append: true));
            Assert.Equal("first|second|", File.ReadAllText(path));
            Assert.True(SecureStorage.IsProtectedFile(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void UnattendedLogKeepsOnlyTheNewestText()
    {
        Assert.Equal("abcd", AdvancedToolsService.BoundedLog("ab", "cd", 4));
        Assert.Equal("cdef", AdvancedToolsService.BoundedLog("abcd", "ef", 4));
    }

    [Fact]
    public async Task DelayAndRestoreKeepTheExactRegistrationThroughAConflict()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted")
        {
            Console.WriteLine("Native recovery fixture needs a disposable hosted runner; NOT RUN here.");
            return;
        }

        Assert.True(OperatingSystem.IsWindows());
        using var identity = WindowsIdentity.GetCurrent();
        Assert.True(new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator));

        string name = "GearWinFixture-" + Guid.NewGuid().ToString("N");
        const string raw = "\"%SystemRoot%\\System32\\cmd.exe\" /c exit 0";
        string command = Environment.ExpandEnvironmentVariables(raw);
        string task = StartupDelayService.BuildScopedTaskName(name, identity.User!.Value);
        string run = SystemService.StartupMovePaths(false).Source;
        string parked = SystemService.StartupMovePaths(true).Source;

        (string? Raw, RegistryValueKind? Kind) Read(string path)
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            var value = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            return (value, value == null ? null : key!.GetValueKind(name));
        }
        void Write(string path, string value)
        {
            using var key = Registry.CurrentUser.CreateSubKey(path);
            key.SetValue(name, value, RegistryValueKind.ExpandString);
        }

        try
        {
            Write(run, raw);
            var item = new StartupItem(name, command, "HKCU", false);

            // Keep the product's own warnings: a refused settings write only reports through them.
            var trace = new StringWriter();
            using var listener = new System.Diagnostics.TextWriterTraceListener(trace);
            System.Diagnostics.Trace.Listeners.Add(listener);
            bool applied;
            try { applied = await StartupDelayService.ApplyDelayAsync(item, 90); }
            finally { System.Diagnostics.Trace.Listeners.Remove(listener); }
            if (!applied)
            {
                // Synthetic task on a disposable runner: its registered form names the step that refused.
                var (found, xml) = await RecoveryMetadataProbe.TaskQueryAsync(task, xml: true);
                Assert.Fail($"Delay not applied; task={found}; run={Read(run).Raw != null}; parked={Read(parked).Raw != null}; " +
                    $"checkpoint={StartupDelayService.HasTrackedOrLegacy}; saves={AppSettingsService.TrySave()}\n{trace}");
            }
            Assert.True(await TaskSchedulerService.ExistsAsync(task));
            Assert.Null(Read(run).Raw);
            Assert.Equal((raw, RegistryValueKind.ExpandString), Read(parked));
            Assert.True(StartupDelayService.HasTrackedOrLegacy);

            // Somebody else changed the parked entry: nothing may be restored or deleted.
            var disabled = item with { IsDisabled = true };
            Write(parked, raw + " changed");
            Assert.False(await StartupDelayService.RemoveDelayAsync(disabled));
            Assert.True(await TaskSchedulerService.ExistsAsync(task));
            Assert.Null(Read(run).Raw);
            Assert.True(StartupDelayService.Delays.ContainsKey(name));

            Write(parked, raw);
            Assert.True(await StartupDelayService.RemoveDelayAsync(disabled));
            Assert.Equal((raw, RegistryValueKind.ExpandString), Read(run));
            Assert.Null(Read(parked).Raw);
            Assert.False(await TaskSchedulerService.ExistsAsync(task));
            Assert.False(StartupDelayService.Delays.ContainsKey(name));
        }
        finally
        {
            // The runner is disposable; still leave no fixture behind after a failed assertion.
            foreach (var path in new[] { run, parked })
            {
                using var key = Registry.CurrentUser.OpenSubKey(path, writable: true);
                key?.DeleteValue(name, throwOnMissingValue: false);
            }
            if (await TaskSchedulerService.ExistsAsync(task)) await TaskSchedulerService.DeleteAsync(task);
            AppSettingsService.Current.DelayedStartupSeconds.Remove(name);
        }
    }
}
