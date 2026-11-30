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

    [Theory]
    [InlineData("Pester", true)]
    [InlineData("Microsoft.Graph", true)]
    [InlineData("PSReadLine", true)]
    [InlineData("a/b", false)]
    [InlineData("@scope", false)]
    [InlineData("a*", false)]
    [InlineData("-Name", false)]
    [InlineData("a' ; exit", false)]
    public void ModuleIdentityUsesLiteralNamePolicy(string id, bool expected)
        => Assert.Equal(expected, WingetService.IsSafePackageId(id, "psmodule"));

    [Fact]
    public void ModuleUpdateScriptRequiresExplicitScopeAndVerification()
    {
        string script = WingetService.BuildPsModuleUpdateScript("Pester", "5.1.0");
        Assert.Contains("$name = 'Pester'", script);
        Assert.Contains("$target = [version]'5.1.0'", script);
        Assert.Contains("-Scope CurrentUser", script);
        Assert.Contains("-RequiredVersion", script);
        Assert.Contains("GEARWIN_MODULE_VERIFIED", script);
        Assert.DoesNotContain("Set-PSRepository", script);
        Assert.DoesNotContain("-Force", script);
        Assert.Throws<System.ArgumentException>(() => WingetService.BuildPsModuleUpdateScript("a*", "5.1.0"));
        string encoded = WingetService.EncodedPowerShellArguments(script).Split(' ')[^1];
        Assert.Equal(script, System.Text.Encoding.Unicode.GetString(System.Convert.FromBase64String(encoded)));
    }

    [Fact]
    public void ModuleInventoryRejectsUnsafeNamesAndNonIncreasingVersions()
    {
        const string input = """
            [{"Name":"Pester","Version":"5.0","Available":"5.1"},
             {"Name":"a/b","Version":"1.0","Available":"2.0"},
             {"Name":"Same","Version":"2.0","Available":"2.0"},
             {"Name":"Old","Version":"2.0","Available":"1.0"},
             {"Name":"Bad","Version":"preview","Available":"2.0"}, null, {}]
            """;
        var row = Assert.Single(WingetService.ParsePsModuleUpdates(input));
        Assert.Equal("Pester", row.Id);
        Assert.Equal("psmodule", row.Source);
        Assert.Empty(WingetService.ParsePsModuleUpdates("{}"));
        Assert.Empty(WingetService.ParsePsModuleUpdates("["));
    }

    [Theory]
    [InlineData("npm")]
    [InlineData("pnpm")]
    [InlineData("psmodule")]
    public async Task MissingProjectOrSelectedVersionDoesNotStartMutation(string source)
    {
        var result = await WingetService.UpgradeDetailedAsync("example", source);
        Assert.False(result.Ok);
        Assert.NotNull(result.Reason);
    }

    [Theory]
    [InlineData("1.2.3", true)]
    [InlineData("?", false)]
    [InlineData("1.2.3-preview", false)]
    [InlineData("1.2;exit", false)]
    public void SelectedModuleTargetMustBeAStableVersion(string value, bool expected)
        => Assert.Equal(expected, WingetService.TryModuleTarget(value, out _));

    [Theory]
    [InlineData(false, -1, false, false)]
    [InlineData(true, 0, true, false)]
    [InlineData(true, 1, true, false)]
    [InlineData(true, -1, false, true)]
    [InlineData(true, 9009, false, true)]
    public void ProviderExitEvidenceDoesNotConflateFailureWithAbsence(bool started, int code,
        bool accepted, bool incompleteExpected)
    {
        bool incomplete = false;
        Assert.Equal(accepted, WingetService.ProviderScanSucceeded(started, code, () => incomplete = true, 0, 1));
        Assert.Equal(incompleteExpected, incomplete);
    }

    [Theory]
    [InlineData("cargo", "example", "1.0", "?", false)]
    [InlineData("dotnet", "example", "1.0", "?", false)]
    [InlineData("pip", "example", "1.0", "1.0", false)]
    [InlineData("pip", "example", "", "2.0", false)]
    [InlineData("pip", "--all", "1.0", "2.0", false)]
    [InlineData("pip", "example", "1.0", "2.0", true)]
    public void ProviderRowRequiresExplicitVersionEvidence(string source, string id, string current,
        string available, bool expected) =>
        Assert.Equal(expected, WingetService.IsVerifiedProviderRow(new(id, id, current, available, source)));

    [Fact]
    public void MalformedModuleInventoryIsNotAnAuthoritativeEmptyResult()
    {
        bool incomplete = false;
        Assert.Empty(WingetService.ParsePsModuleUpdates("[", () => incomplete = true));
        Assert.True(incomplete);
        incomplete = false;
        Assert.Empty(WingetService.ParsePsModuleUpdates("[]", () => incomplete = true));
        Assert.False(incomplete);
    }

    [Theory]
    [InlineData("1.2.3", true)]
    [InlineData("1.2.3.4", true)]
    [InlineData("1.2.3-beta", false)]
    [InlineData("1.02.3", false)]
    [InlineData("?", false)]
    [InlineData("1.2", false)]
    public void PublicToolLookupUsesStableNumericVersions(string value, bool expected) =>
        Assert.Equal(expected, WingetService.IsStableToolVersion(value, out _));

    [Fact]
    public void ToolSearchRequiresExactlyOneMatchingPackage()
    {
        Assert.Equal("2.0.0", WingetService.ExactToolSearchVersion(
            "example-extra = \"9.0.0\"\nexample = \"2.0.0\" # Description", "example", "cargo"));
        Assert.Null(WingetService.ExactToolSearchVersion("example-extra = \"9.0.0\"", "example", "cargo"));
        Assert.Null(WingetService.ExactToolSearchVersion("example = \"2.0.0\"\nexample = \"3.0.0\"", "example", "cargo"));
        Assert.Equal("2.0.0", WingetService.ExactToolSearchVersion(
            "Package ID Latest Version Authors\nExample.Tool 2.0.0 Author", "example.tool", "dotnet"));
        Assert.Null(WingetService.ExactToolSearchVersion("example.tool 3.0.0-preview Author", "example.tool", "dotnet"));
    }

    [Fact]
    public void PrivateOriginsDoNotAuthorizePublicLookups()
    {
        const string cargo = """
            {"installs":{"example 1.0.0 (registry+https://github.com/rust-lang/crates.io-index)":{},
            "private 1.0.0 (registry+https://private.example/index)":{}}}
            """;
        Assert.True(WingetService.CargoHasPublicOrigin(cargo, "example", "1.0.0"));
        Assert.False(WingetService.CargoHasPublicOrigin(cargo, "example", "2.0.0"));
        Assert.False(WingetService.CargoHasPublicOrigin(cargo, "private", "1.0.0"));
        Assert.False(WingetService.CargoHasPublicOrigin("[]", "example", "1.0.0"));
        Assert.True(WingetService.DotnetHasPublicOrigin("""{"source":"https://api.nuget.org/v3/index.json"}"""));
        Assert.False(WingetService.DotnetHasPublicOrigin("""{"source":"https://private.example/v3/index.json"}"""));
        Assert.False(WingetService.DotnetHasPublicOrigin("{}"));
    }

    [Theory]
    [InlineData("cargo")]
    [InlineData("dotnet")]
    public async Task PublicToolDiscoveryDoesNotAuthorizeUnverifiedMutation(string source)
    {
        var result = await WingetService.UpgradeDetailedAsync(new WingetUpdate("example", "example", "1.0.0", "2.0.0", source), System.Threading.CancellationToken.None);
        Assert.False(result.Ok);
        Assert.NotNull(result.Reason);
    }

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
