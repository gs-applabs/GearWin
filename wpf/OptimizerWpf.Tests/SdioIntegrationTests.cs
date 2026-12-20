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
        Assert.DoesNotContain("enableinstall on", script);
        Assert.DoesNotContain("\r\ninstall\r\n", script);
        Assert.Contains("checkupdates", script);
        if (action == SdioAction.Review) Assert.DoesNotContain("get driverpacks", script);
    }

    [Fact]
    public void ExplicitIntegrationRetainsDriverSelection()
    {
        var script = SdioService.BuildScript(SdioAction.Integrate);
        Assert.Contains("select missing better", script);
        Assert.Contains("enableinstall on", script);
        Assert.Contains("\r\ninstall\r\n", script);
    }
}
