using System;
using System.IO;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class ElevatedToolGateTests
{
    [Fact]
    public void NothingIsAskedWhenNotElevatedOrWhenTheToolIsProtected()
    {
        int asked = 0;
        bool? Ask(string _) { asked++; return false; }
        Assert.True(new ElevatedToolGate(() => false, _ => false, Ask).Allows(@"C:\x\npm.cmd", true));
        Assert.True(new ElevatedToolGate(() => true, _ => true, Ask).Allows(@"C:\x\npm.cmd", true));
        Assert.Equal(0, asked);
    }

    [Fact]
    public void ARefusalStopsScansAndIsAskedAgainOnlyForAUserAction()
    {
        int asked = 0;
        var gate = new ElevatedToolGate(() => true, _ => false, _ => { asked++; return false; });
        Assert.False(gate.Allows(@"C:\x\npm.cmd", false));
        Assert.False(gate.Allows(@"C:\x\npm.cmd", false));
        Assert.Equal(1, asked);
        Assert.False(gate.Allows(@"C:\x\npm.cmd", true));
        Assert.Equal(2, asked);
    }

    [Fact]
    public void ApprovalLastsOnlyWhileTheFileIsUnchanged()
    {
        var file = Path.GetTempFileName();
        try
        {
            int asked = 0;
            var gate = new ElevatedToolGate(() => true, _ => false, _ => { asked++; return true; });
            Assert.True(gate.Allows(file, false));
            Assert.True(gate.Allows(file, true));
            Assert.Equal(1, asked);
            File.WriteAllText(file, "replaced");
            Assert.True(gate.Allows(file, false));
            Assert.Equal(2, asked);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void WithNobodyToAskTheToolDoesNotRunAndNothingIsRemembered()
    {
        bool? answer = null;
        var gate = new ElevatedToolGate(() => true, _ => false, _ => answer);
        Assert.False(gate.Allows(@"C:\x\npm.cmd", false));
        answer = true;
        Assert.True(gate.Allows(@"C:\x\npm.cmd", false));
    }

    [Fact]
    public void PathSearchSkipsRelativeAndNetworkEntries()
    {
        var path = string.Join(Path.PathSeparator, ".", "tools", @"\\server\share", @"C:\Profiles\someone\npm");
        Assert.Equal(@"C:\Profiles\someone\npm\npm.cmd",
            ElevatedToolGate.FindOnPath("npm", path, candidate => candidate.EndsWith("npm.cmd", StringComparison.Ordinal)));
        Assert.Null(ElevatedToolGate.FindOnPath(@"..\npm", path, _ => true));
        Assert.Null(ElevatedToolGate.FindOnPath("npm", path, _ => false));
    }

    [Fact]
    public void TheCommandNamesTheFileThatWasChecked()
    {
        var wrapper = ElevatedToolGate.Pin("cmd.exe", "/c npm outdated -g --json", _ => @"C:\Program Files\nodejs\npm.cmd");
        Assert.Equal(SystemExecutables.System32("cmd.exe"), wrapper!.Value.FileName);
        Assert.Equal("/d /s /c \"\"C:\\Program Files\\nodejs\\npm.cmd\" outdated -g --json\"", wrapper.Value.Arguments);
        var direct = ElevatedToolGate.Pin("python.exe", "-m pip list", _ => @"C:\Python\python.exe");
        Assert.Equal((@"C:\Python\python.exe", "-m pip list"), (direct!.Value.FileName, direct.Value.Arguments));
        Assert.Null(ElevatedToolGate.Pin("cmd.exe", "/c gem outdated", _ => null));
        Assert.Null(ElevatedToolGate.Pin("cmd.exe", "/c gem outdated", _ => @"C:\a%b\gem.cmd"));
    }

    // The quoting is only proven by cmd.exe itself.
    [Fact]
    public void AWrapperInAFolderWithSpacesReceivesItsArguments()
    {
        var folder = Path.Combine(Path.GetTempPath(), "gearwin gate " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "tool.cmd"), "@echo off\r\necho [%~1][%~2]\r\n");
            var pinned = ElevatedToolGate.Pin("cmd.exe", "/c tool install \"@scope/name@latest\"",
                name => ElevatedToolGate.FindOnPath(name, folder, File.Exists));
            var start = new System.Diagnostics.ProcessStartInfo(pinned!.Value.FileName, pinned.Value.Arguments)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var process = System.Diagnostics.Process.Start(start)!;
            var output = process.StandardOutput.ReadToEnd();
            Assert.True(process.WaitForExit(20000));
            Assert.Equal("[install][@scope/name@latest]", output.Trim());
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void OnlyWindowsOwnPackageToolsSkipTheCheck()
    {
        Assert.True(WingetService.IsWindowsPackageTool("winget.exe"));
        Assert.True(WingetService.IsWindowsPackageTool(SystemExecutables.PowerShell));
        Assert.True(WingetService.IsWindowsPackageTool(@"C:\Profiles\someone\AppData\Local\Microsoft\WindowsApps\store.exe"));
        Assert.False(WingetService.IsWindowsPackageTool("cmd.exe"));
        Assert.False(WingetService.IsWindowsPackageTool("python.exe"));
        Assert.False(WingetService.IsWindowsPackageTool("choco.exe"));
    }
}
