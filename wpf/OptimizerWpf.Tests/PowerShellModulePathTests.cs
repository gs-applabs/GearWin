using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class PowerShellModulePathTests
{
    [Fact]
    public void OnlyWindowsFoldersAndProtectedMachineAdditionsRemain()
    {
        var value = PowerShellModulePath.Build(
            @"C:\Profiles\someone\Documents\WindowsPowerShell\Modules;C:\Vendor\Modules\;relative;\\server\share;C:\Program Files\WindowsPowerShell\Modules",
            @"C:\Windows\system32", @"C:\Program Files", folder => folder == @"C:\Vendor\Modules");
        Assert.Equal(new[]
        {
            @"C:\Windows\system32\WindowsPowerShell\v1.0\Modules",
            @"C:\Program Files\WindowsPowerShell\Modules",
            @"C:\Vendor\Modules"
        }, value.Split(';'));
    }

    // Windows PowerShell must not add the Documents folder back, and Windows' own commands must resolve.
    [Fact]
    public void WindowsPowerShellKeepsTheRestrictedPath()
    {
        var start = new ProcessStartInfo(SystemExecutables.PowerShell, PowerShellArgs.Command(
            "$ProgressPreference='SilentlyContinue'; $env:PSModulePath; " +
            "foreach ($n in 'Get-NetAdapter','Get-AppxPackage','Get-CimInstance','Get-ScheduledTask') { if (-not (Get-Command $n -ErrorAction SilentlyContinue)) { 'missing ' + $n } }"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        var restricted = PowerShellModulePath.Current();
        start.Environment["PSModulePath"] = restricted;
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var lines = process.StandardOutput.ReadToEnd().Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        Assert.True(process.WaitForExit(60000));
        Assert.NotNull(errors);
        Assert.DoesNotContain(lines, l => l.StartsWith("missing ", StringComparison.Ordinal));
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.NotEmpty(lines);
        Assert.All(lines[0].Split(';'), folder => Assert.False(folder.StartsWith(documents, StringComparison.OrdinalIgnoreCase), folder));
    }
}
