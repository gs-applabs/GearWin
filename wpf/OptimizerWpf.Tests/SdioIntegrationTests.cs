using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class SdioIntegrationTests
{
    [Theory]
    [InlineData(SdioAction.Download)]
    [InlineData(SdioAction.Review)]
    public void NonInstallingScriptsNeverEnableDriverInstallation(SdioAction action)
    {
        var script = SdioService.BuildScript(action);
        Assert.Contains("enableinstall off", script);
        Assert.DoesNotContain("enableinstall on", script);
        Assert.Contains("init\r\nonerror goto :end\r\n", script);
        Assert.Contains("checkupdates\r\nonerror goto :end\r\n", script);
        Assert.DoesNotContain("\r\ninstall\r\n", script);
        Assert.Contains("checkupdates", script);
        if (action == SdioAction.Review)
        {
            Assert.DoesNotContain("get driverpacks", script);
            Assert.Contains("select missing better", script);
        }
    }

    [Fact]
    public void ExplicitIntegrationRetainsDriverSelection()
    {
        var script = SdioService.BuildScript(SdioAction.Integrate);
        Assert.Contains("get indexes", script);
        Assert.Contains("select missing better", script);
        Assert.Contains("enableinstall on\r\nonerror goto :end\r\ninstall\r\nonerror goto :end\r\n", script);
    }

    [Theory]
    [InlineData(SdioAction.Download)]
    [InlineData(SdioAction.Review)]
    [InlineData(SdioAction.Integrate)]
    public void EachScriptUsesExplicitDirectoriesAndChecksPreviousCommand(SdioAction action)
    {
        var script = SdioService.BuildScript(action);
        foreach (var command in new[] {"logdir %1", "drpdir %2", "indexdir %3", "extractdir %4", "writedevicelist %5", "select missing better"})
            Assert.Contains(command + "\r\nonerror goto :end\r\n", script);
        Assert.True(script.IndexOf("logdir %1", System.StringComparison.Ordinal) < script.IndexOf("logging on", System.StringComparison.Ordinal));
        Assert.True(script.IndexOf("indexdir %3", System.StringComparison.Ordinal) < script.IndexOf("init\r\n", System.StringComparison.Ordinal));
        Assert.EndsWith(":end\r\nenableinstall off\r\nend\r\n", script);
        Assert.DoesNotContain("get driverpacks all", script);
        if (action == SdioAction.Download) Assert.Contains("get driverpacks selected\r\nonerror goto :end", script);
    }

    [Fact]
    public void NativeArgumentListKeepsSpacedPathsAsSingleScriptParameters()
    {
        var workspace = @"C:\Program Data\GearWin\Sdio";
        var script = System.IO.Path.Combine(workspace, "run.txt");
        var logs = System.IO.Path.Combine(workspace, "report one");
        var packs = System.IO.Path.Combine(workspace, "drivers");
        var indexes = System.IO.Path.Combine(workspace, "indexes");
        var extract = System.IO.Path.Combine(logs, "extract");
        var start = SdioService.BuildStartInfo(@"C:\Program Files\SDIO\sdio.exe", script, workspace, logs, packs, indexes, extract);
        Assert.False(start.UseShellExecute);
        Assert.Equal(workspace, start.WorkingDirectory);
        Assert.Equal(new[] {"-script:" + script, logs, packs, indexes, extract, System.IO.Path.Combine(logs, "devices.txt")}, start.ArgumentList);
    }

    [Fact]
    public void UnknownActionFailsClosed() =>
        Assert.Throws<System.ArgumentOutOfRangeException>(() => SdioService.BuildScript((SdioAction)999));
}
