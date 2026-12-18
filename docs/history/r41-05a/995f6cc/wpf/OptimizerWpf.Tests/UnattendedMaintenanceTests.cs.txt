using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class UnattendedMaintenanceTests
{
    private static string Weekly() => TaskSchedulerService.BuildWeeklyTaskXml(@"C:\GearWin\GearWin.exe",
        "--auto-maintenance", "S-1-5-18", "Maintenance");

    // The shape "schtasks /Query /XML" returns: elements holding their default are left out.
    private static string AsExported(string xml)
    {
        foreach (var element in new[]
        {
            "<Enabled>true</Enabled>", "<RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>",
            "<WakeToRun>false</WakeToRun>"
        }) xml = xml.Replace(element, "");
        return xml;
    }

    [Fact]
    public void WeeklyTaskWithOmittedDefaultsMatchesWhatWasRequested() =>
        Assert.True(TaskSchedulerService.RegistrationMatches(Weekly(), AsExported(Weekly())));

    // An omitted element means its default, so it is refused when GearWin asked for something else.
    [Theory]
    [InlineData("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>")]
    [InlineData("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>")]
    [InlineData("<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>")]
    [InlineData("<StartWhenAvailable>true</StartWhenAvailable>")]
    [InlineData("<RunLevel>HighestAvailable</RunLevel>")]
    public void OmittedNonDefaultValuesAreRefused(string element) =>
        Assert.False(TaskSchedulerService.RegistrationMatches(Weekly(), AsExported(Weekly()).Replace(element, "")));

    [Fact]
    public void UnattendedLogKeepsOnlyTheNewestText()
    {
        Assert.Equal("abcd", AdvancedToolsService.BoundedLog("ab", "cd", 4));
        Assert.Equal("cdef", AdvancedToolsService.BoundedLog("abcd", "ef", 4));
    }

    private static bool HostedRunner() =>
        Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" &&
        Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted";

    [Fact]
    public async Task WeeklyMaintenanceTaskIsConfirmedAsRegistered()
    {
        if (!HostedRunner()) { Console.WriteLine("Native task fixture needs a disposable hosted runner; NOT RUN here."); return; }

        string task = "GearWinFixture-Weekly-" + Guid.NewGuid().ToString("N");
        var xml = TaskSchedulerService.BuildWeeklyTaskXml(Environment.ExpandEnvironmentVariables(@"%SystemRoot%\System32\cmd.exe"),
            "/c exit 0", TaskSchedulerService.CurrentUserId(), "GearWin fixture");
        try { Assert.True(await TaskSchedulerService.CreateAsync(task, xml, replace: false)); }
        finally { if (await TaskSchedulerService.ExistsAsync(task)) await TaskSchedulerService.DeleteAsync(task); }
    }

    [Fact]
    public void UnattendedLogsAreWrittenWhereOnlyAdministratorsCanChangeThem()
    {
        if (!HostedRunner()) { Console.WriteLine("Protected log fixture needs an elevated disposable runner; NOT RUN here."); return; }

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
}
