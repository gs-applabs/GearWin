using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class PackageProviderBoundaryRegressionTests
{
    [Theory]
    [InlineData("winget", "Microsoft.PowerToys", true)]
    [InlineData("winget", @"ARP\Machine\X64\{123}", true)]
    [InlineData("msstore", "9NBLGGH4NNS1", true)]
    [InlineData("npm (global)", "@scope/package", true)]
    [InlineData("pip", "example-package", true)]
    [InlineData("winget", "--all", false)]
    [InlineData("pip", "--upgrade", false)]
    [InlineData("winget", "example\\", false)]
    [InlineData("winget", "example\"", false)]
    [InlineData("winget", " example", false)]
    [InlineData("npm", "example\n", false)]
    [InlineData("npm", "example&other", false)]
    [InlineData("unknown", "example", false)]
    public void PackageIdentityIsValidated(string source, string id, bool expected)
        => Assert.Equal(expected, WingetService.IsSafePackageId(id, source));

    [Fact]
    public void WinGetUninstallIsSourceRestricted()
    {
        var command = WingetService.GetUninstallCommandForSource("winget", "Microsoft.PowerToys");
        Assert.NotNull(command);
        Assert.Contains("--exact --source winget", command.Value.Arguments);
    }

    [Fact]
    public async Task InvalidPinDoesNotStartProcess()
        => Assert.False(await WingetService.PinAsync("--all"));

    [Fact]
    public async Task UnknownProviderDoesNotStartProcess()
    {
        var result = await WingetService.UpgradeDetailedAsync("example", "unknown");
        Assert.False(result.Ok);
    }
}
