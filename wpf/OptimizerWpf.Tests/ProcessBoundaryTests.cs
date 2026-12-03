using System.IO;
using System.Text.RegularExpressions;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ProcessBoundaryTests
{
    [Fact]
    public void NoWindowsToolIsStartedByBareName()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Services"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var root = Path.Combine(dir!.FullName, "OptimizerWpf");
        var problems = new List<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.StartsWith("bin/") || relative.StartsWith("obj/")) continue;
            foreach (Match match in Regex.Matches(File.ReadAllText(file),
                         @"(?:ProcessStartInfo\(\s*|Process\.Start\(\s*|\bFileName\s*=\s*)""[^""\\/:]+\.(?:exe|msc)"""))
                problems.Add(relative + ": " + match.Value);
        }
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void NoChildPipeIsReadWithoutABound()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Services"))) dir = dir.Parent;
        var offenders = Directory.EnumerateFiles(Path.Combine(dir!.FullName, "OptimizerWpf"), "*.cs", SearchOption.AllDirectories)
            .Where(file => Regex.IsMatch(File.ReadAllText(file), @"Standard(?:Output|Error)\??\.ReadToEnd"))
            .Select(Path.GetFileName).ToArray();
        Assert.True(offenders.Length == 0, string.Join(", ", offenders));
    }

    [Fact]
    public async Task ExternalToolDeadlineAlsoCoversASilentProcess()
    {
        // ping to loopback only waits; it changes nothing.
        var info = new System.Diagnostics.ProcessStartInfo(SystemExecutables.System32("PING.EXE"), "-n 30 127.0.0.1")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var process = System.Diagnostics.Process.Start(info)!;
        Assert.Null(await BoundedProcessOutput.ReadToolAsync(process, TimeSpan.FromMilliseconds(500), 4096));
        Assert.True(process.WaitForExit(5000));
    }

    [Fact]
    public void SystemToolsResolveToExistingWindowsFiles()
    {
        foreach (var name in new[] { "cmd.exe", "netsh.exe", "cmdkey.exe", "notepad.exe", "control.exe" })
        {
            var path = SystemExecutables.System32(name);
            Assert.True(Path.IsPathFullyQualified(path) && File.Exists(path), path);
        }
        Assert.True(File.Exists(SystemExecutables.PowerShell));
        Assert.True(File.Exists(SystemExecutables.Explorer));
        var console = NetworkService.ConsoleStart("ipconfig /all");
        Assert.Equal(SystemExecutables.System32("cmd.exe"), console.FileName);
        Assert.Equal(Environment.SystemDirectory, console.WorkingDirectory);
        Assert.True(console.RedirectStandardError);
    }

    [Fact]
    public void BitLockerQueriesAreFixedReadOnlyVerbsForOneDriveLetter()
    {
        var info = RecoveryMetadataProbe.BitLockerStart("-protectors -get", "C:");
        Assert.Equal(new[] { "-protectors", "-get", "C:" }, info.ArgumentList);
        Assert.Throws<ArgumentException>(() => RecoveryMetadataProbe.BitLockerStart("-off", "C:"));
        Assert.Throws<ArgumentException>(() => RecoveryMetadataProbe.BitLockerStart("-status", "C: & calc"));
    }

    [Fact]
    public async Task CredentialCleanupCountsOnlyConfirmedRemovals()
    {
        // Synthetic listing; the real credential store is never read or changed.
        const string listing = "Target: LegacyGeneric:target=XblGrts|one\r\nTarget: XblTicket|two\r\nTarget: xblticket|TWO\r\nTarget: other";
        var attempted = new List<string>();
        var result = await AdvancedToolsService.CleanXboxCredentialsAsync(
            () => Task.FromResult((true, listing)),
            target => { attempted.Add(target); return Task.FromResult(target.StartsWith("XblGrts")); });
        Assert.Equal(new AdvancedToolsService.CredentialCleanupResult(true, 1, 1), result);
        Assert.Equal(new[] { "XblGrts|one", "XblTicket|two" }, attempted);
    }

    [Fact]
    public async Task UnreadableCredentialListChangesNothing()
    {
        var result = await AdvancedToolsService.CleanXboxCredentialsAsync(
            () => Task.FromResult((false, "failed")),
            _ => throw new InvalidOperationException("must not delete"));
        Assert.Equal(new AdvancedToolsService.CredentialCleanupResult(false, 0, 0), result);
    }
}
