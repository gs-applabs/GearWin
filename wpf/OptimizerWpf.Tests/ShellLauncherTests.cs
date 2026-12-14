using System;
using System.IO;
using System.Linq;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class ShellLauncherTests
{
    [Theory]
    [InlineData("https://github.com/gs-applabs/GearWin/releases")]
    [InlineData("steam://rungameid/570")]
    [InlineData("com.epicgames.launcher://apps/abc?action=launch&silent=true")]
    [InlineData("uplay://launch/1/0")]
    [InlineData("ms-settings:appsfeatures")]
    [InlineData("windowsdefender://scan/?scantype=quick")]
    public void AllowedTargetsAreHandedToTheShell(string target)
    {
        var start = ShellLauncher.Prepare(target);
        Assert.NotNull(start);
        Assert.Equal(SystemExecutables.Explorer, start!.FileName);
        Assert.Equal("\"" + target + "\"", start.Arguments);
        Assert.False(start.UseShellExecute);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("notepad.exe")]
    [InlineData(@"..\evil.exe")]
    [InlineData("file://server/share/evil.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ms-msdt:/id PCWDiagnostic")]
    [InlineData("search-ms:query=x")]
    [InlineData("https://example.com/\" /root,C:\\")]
    [InlineData("https://example.com/\r\ncalc")]
    [InlineData(@"\\server\share\tool.exe")]
    [InlineData(@"C:\does-not-exist-gearwin\tool.exe")]
    public void OtherTargetsAreRefused(string? target) => Assert.Null(ShellLauncher.Prepare(target));

    [Fact]
    public void ExistingLocalItemsAreAccepted()
    {
        var file = Path.GetTempFileName();
        try
        {
            Assert.NotNull(ShellLauncher.Prepare(file));
            Assert.NotNull(ShellLauncher.Prepare(Path.GetDirectoryName(file)));
        }
        finally { File.Delete(file); }
    }

    // Anything that starts through ShellExecute inherits the administrator token, so only
    // Windows' own tools and the vendor tool from Program Files may be started that way.
    [Fact]
    public void OnlyWindowsToolsAreStartedWithTheAdministratorToken()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "wpf", "OptimizerWpf", "OptimizerWpf.csproj"))) root = root.Parent;
        Assert.NotNull(root);
        var source = Path.Combine(root!.FullName, "wpf", "OptimizerWpf");
        var offenders = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .SelectMany(path => File.ReadLines(path).Select((line, index) => (path, line, index)))
            .Where(item => item.line.Contains("UseShellExecute = true"))
            .Where(item => !item.line.Contains("SystemExecutables.System32(")
                && !item.line.Contains("SystemExecutables.Windows(")
                && !item.line.Contains("SystemExecutables.Explorer")
                && !item.line.Contains("SystemExecutables.DellCommandUpdateUi()"))
            .Select(item => $"{Path.GetFileName(item.path)}:{item.index + 1}")
            .ToArray();
        Assert.Empty(offenders);
    }
}
