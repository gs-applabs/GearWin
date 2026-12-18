using System.IO;
using System.Text.RegularExpressions;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ProcessBoundaryTests
{
    [Fact]
    public void ProcessTerminationRequiresSamePidNameSessionAndCreationTime()
    {
        int pid = Environment.ProcessId == 4242 ? 4243 : 4242;
        var started = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var row = new ProcessRow(pid, "Example", 20, false)
        { StartedUtc = started, SessionId = 1, CanTerminate = true };
        Assert.True(SystemService.MatchesProcessIdentity(row, pid, "example", 1, started, 1));
        Assert.False(SystemService.MatchesProcessIdentity(row, pid + 1, "example", 1, started, 1));
        Assert.False(SystemService.MatchesProcessIdentity(row, pid, "other", 1, started, 1));
        Assert.False(SystemService.MatchesProcessIdentity(row, pid, "example", 1, started.AddTicks(1), 1));
        Assert.False(SystemService.MatchesProcessIdentity(row, pid, "example", 1, started, 2));
        Assert.False(SystemService.MatchesProcessIdentity(row with { StartedUtc = null }, pid, "example", 1, started, 1));
        Assert.False(SystemService.MatchesProcessIdentity(row with { IsCritical = true }, pid, "example", 1, started, 1));
        Assert.False(SystemService.MatchesProcessIdentity(row with { Name = "lsass" }, pid, "lsass", 1, started, 1));
    }

    [Fact]
    public void ProcessRowWithoutIdentityEvidenceCannotEnableTermination()
    {
        var row = new ProcessRow(42, "Example", 20, false);
        var vm = new OptimizerWpf.Views.ProcessRowVm(row);
        Assert.False(vm.CanKill);
        Assert.False(SystemService.TerminateObservedProcess(row));
        Assert.Contains(LanguageService.T("Opt_Unknown"), vm.IdentityEvidence);
        Assert.Contains(LanguageService.T("Opt_Unknown"), vm.ResourceEvidence);
    }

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
                         @"(?:ProcessStartInfo\(\s*|Process\.Start\(\s*|\bFileName\s*=\s*|\bHidden\(\s*|\bRunAndWait\(\s*)""[^""\\/:]+\.(?:exe|msc)"""))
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

    [Theory]
    [InlineData(0, false)]
    [InlineData(3, false)]
    [InlineData(0, true)]
    [InlineData(3, true)]
    public async Task ExternalToolOutputRequiresSuccessfulExit(int exitCode, bool mutation)
    {
        var info = new System.Diagnostics.ProcessStartInfo(SystemExecutables.System32("cmd.exe"),
            $"/d /c echo fixture & exit /b {exitCode}")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var process = System.Diagnostics.Process.Start(info)!;
        var output = mutation
            ? await BoundedProcessOutput.ReadToolMutationAsync(process, 4096)
            : await BoundedProcessOutput.ReadToolAsync(process, TimeSpan.FromSeconds(10), 4096);
        if (exitCode == 0) Assert.Contains("fixture", output!);
        else Assert.Null(output);
    }

    [Fact]
    public void WslInventoryIgnoresLocalizedHeadersAndKeepsNamesWithSpaces()
    {
        var distros = WslService.ParseDistros("  NOM                 ETAT           VERSION\r\n" +
            "* Ubuntu Test         Running        2\r\n" +
            "  Debian              Stopped        1\r\n" +
            "  bogus               Not a row      X\r\n");
        Assert.Equal(2, distros.Count);
        Assert.Equal("Ubuntu Test", distros[0].Name);
        Assert.True(distros[0].IsDefault);
        Assert.Equal("1", distros[1].Version);
        Assert.False(distros[1].IsDefault);
    }

    // A08: a launch nobody observes cannot report failure. Only shell opens may be fire-and-forget.
    [Fact]
    public void NoHiddenProcessIsStartedAndForgotten()
    {
        var offenders = new List<string>();
        foreach (var file in AppSources())
            foreach (var line in File.ReadLines(file))
                if (Regex.IsMatch(line, @"^\s*(?:try\s*\{\s*)?(?:System\.Diagnostics\.)?Process\.Start\(") &&
                    !line.Contains("UseShellExecute = true") && !Regex.IsMatch(line, @"Process\.Start\(\s*\w+\s*\)"))
                    offenders.Add(Path.GetFileName(file) + ": " + line.Trim());
        Assert.True(offenders.Count == 0, string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public async Task EveryExitIsObserved()
    {
        Assert.Equal(3, await BoundedProcessOutput.RunForExitAsync(
            BoundedProcessOutput.Hidden(SystemExecutables.System32("cmd.exe"), "/c exit 3")));
        Assert.False(await BoundedProcessOutput.SucceedsAsync(
            BoundedProcessOutput.Hidden(SystemExecutables.System32("gearwin-missing-tool.exe"), "")));
    }

    [Fact]
    public void AnUnreadableProbeIsUnknownNotNo()
    {
        Assert.Null(NetworkService.ParsePositiveCount(""));
        Assert.False(NetworkService.ParsePositiveCount("0"));
        Assert.True(NetworkService.ParsePositiveCount(" 2 \r\n"));
        Assert.Null(NetworkService.ParseFirewallRules(""));
        Assert.Null(NetworkService.ParseFirewallRules("[{\"Name\":\"cut"));
        Assert.Null(NetworkService.ParseFirewallRules("{\"Unexpected\":1}"));
    }

    // A real inventory exceeded the former 64 Ki bound and was shown as zero rules.
    [Fact]
    public void LargeFirewallInventoryIsParsedWhole()
    {
        var rows = Enumerable.Range(0, 900).Select(i =>
            $"{{\"Name\":\"rule-{i}\",\"DisplayName\":\"{new string('x', 80)}\",\"Direction\":1,\"Action\":2,\"Enabled\":1}}");
        var json = "[" + string.Join(",", rows) + "]";
        Assert.True(json.Length > 65536 && json.Length < BoundedProcessOutput.InventoryChars);
        var rules = NetworkService.ParseFirewallRules(json);
        Assert.Equal(900, rules!.Count);
        Assert.True(rules[899].Enabled);
    }

    [Fact]
    public async Task MaintenanceScriptsParseAndNameRealPaths()
    {
        var scripts = new[]
        {
            AdvancedToolsService.WindowsUpdateResetScript(),
            AdvancedToolsService.GroupPolicyEditorScript()
        };
        foreach (var script in scripts)
        {
            // Parsing only: the script is turned into a block and never invoked.
            var info = BoundedProcessOutput.HiddenPowerShell("$null = [ScriptBlock]::Create($env:GEARWIN_PARSE)");
            info.Environment["GEARWIN_PARSE"] = script;
            Assert.True(await BoundedProcessOutput.SucceedsAsync(info), script);
            Assert.DoesNotContain("\\\"$env", script);
        }
        // The Group Policy package folder expression resolves to a real folder (read only).
        var folder = BoundedProcessOutput.HiddenPowerShell(
            "if (Test-Path -LiteralPath (Join-Path $env:SystemRoot 'servicing\\Packages')) { exit 0 } else { exit 1 }");
        Assert.True(await BoundedProcessOutput.SucceedsAsync(folder));
        Assert.Contains("Join-Path $env:SystemRoot 'servicing\\Packages'", AdvancedToolsService.GroupPolicyEditorScript());
    }

    private static IEnumerable<string> AppSources()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Services"))) dir = dir.Parent;
        var root = Path.Combine(dir!.FullName, "OptimizerWpf");
        return Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Where(file =>
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            return !relative.StartsWith("bin/") && !relative.StartsWith("obj/");
        });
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

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public async Task BackgroundLaunchRetainsExitEvidence(int code)
    {
        var info = new System.Diagnostics.ProcessStartInfo(SystemExecutables.System32("cmd.exe"), $"/d /c exit /b {code}")
        { UseShellExecute = false, CreateNoWindow = true };
        Assert.Equal(code, await BoundedProcessOutput.RunForExitAsync(info));
    }

    [Fact]
    public async Task BackgroundPowerShellMutationClientRetainsExitAndErrorEvidence()
    {
        // Read-only fixtures exercise the mutation-client transport, not Windows settings.
        Assert.True(await BoundedProcessOutput.RunPowerShellMutationAsync("Write-Output 'fixture'"));
        Assert.False(await BoundedProcessOutput.RunPowerShellMutationAsync("throw 'fixture error'"));
    }

}
