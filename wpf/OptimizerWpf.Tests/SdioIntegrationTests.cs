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
        Assert.True(script.IndexOf("onerror goto :end", System.StringComparison.Ordinal) < script.IndexOf("init", System.StringComparison.Ordinal));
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
        Assert.Contains("enableinstall on", script);
        Assert.Contains("\r\ninstall\r\n", script);
    }

    [Fact]
    public void UnknownActionFailsClosed() =>
        Assert.Throws<System.ArgumentOutOfRangeException>(() => SdioService.BuildScript((SdioAction)999));
}
