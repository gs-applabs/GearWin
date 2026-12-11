using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class SafeUninstallTests
{
    private const string Product = "{12345678-1234-1234-1234-123456789ABC}";

    [Theory]
    [InlineData("MsiExec.exe /I{12345678-1234-1234-1234-123456789ABC}")]
    [InlineData("msiexec /x {12345678-1234-1234-1234-123456789abc}")]
    [InlineData("  MSIEXEC.EXE /X {12345678-1234-1234-1234-123456789ABC}  ")]
    public void OnlySimpleMatchingMsiIdentityIsAccepted(string command)
        => Assert.Equal(Product, SafeUninstallService.MatchMachineMsi(Product, command, true, true));

    [Theory]
    [InlineData("cmd.exe /c anything")]
    [InlineData("msiexec /x {12345678-1234-1234-1234-123456789ABD}")]
    [InlineData("msiexec /x {12345678-1234-1234-1234-123456789ABC} & other.exe")]
    [InlineData("msiexec /x {12345678-1234-1234-1234-123456789ABC} /forcerestart")]
    [InlineData("msiexec /x C:\\Users\\Public\\package.msi")]
    [InlineData("C:\\Users\\Public\\msiexec.exe /x {12345678-1234-1234-1234-123456789ABC}")]
    [InlineData("powershell.exe -Command test")]
    [InlineData("")]
    public void ArbitraryRegistryCommandNeverBecomesElevatedProcess(string command)
        => Assert.Null(SafeUninstallService.MatchMachineMsi(Product, command, true, true));

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void UserOrNonMsiRegistrationCannotUseDirectMsiPath(bool machine, bool msi)
        => Assert.Null(SafeUninstallService.MatchMachineMsi(Product, "msiexec /x " + Product, machine, msi));

    [Theory]
    [InlineData("Example App", "example app", true)]
    [InlineData("Example App", "Example App Documents", false)]
    [InlineData("Example App", "Old Example App", false)]
    [InlineData("App", "App", false)]
    [InlineData("", "Microsoft", false)]
    public void ResidualReviewRejectsPartialNames(string app, string folder, bool expected)
        => Assert.Equal(expected, BloatwareService.IsResidualNameMatch(app, folder));

    [Theory]
    [InlineData("Microsoft.WindowsCalculator_11.2405.1.0_x64__8wekyb3d8bbwe", true)]
    [InlineData("Microsoft.WindowsCalculator_11.2405.1.0_neutral__8wekyb3d8bbwe", true)]
    [InlineData("Example_1.2.3.4_arm64__abcdefghijklm", true)]
    [InlineData("Microsoft.*", false)]
    [InlineData("Example_1.2.3.4_x64__abcdefghijklm' ; exit", false)]
    [InlineData("Example_1.2.3_x64__abcdefghijklm", false)]
    [InlineData("Example_1.2.3.4_x64__short", false)]
    [InlineData("Example_1.2.3.4_x64__abcdefghijklm\n", false)]
    public void StorePackageRemovalRequiresAnExactIdentity(string package, bool expected)
        => Assert.Equal(expected, BloatwareService.IsValidUwpPackageIdentity(package));

    [Theory]
    [InlineData("Microsoft.BingNews_1.2.3.4_x64__8wekyb3d8bbwe", 0)]
    [InlineData("Microsoft.BingNews_1.2.3.4_x64__abcdefghijklm", 1)]
    [InlineData("Microsoft.WindowsStore_1.2.3.4_x64__8wekyb3d8bbwe", 2)]
    [InlineData("Microsoft.VCLibs.140.00_1.2.3.4_x64__8wekyb3d8bbwe", 2)]
    public void UwpReviewRequiresExactPublisherAndProtectsCore(string identity, int expected)
        => Assert.Equal(expected, (int)UwpRemovalReview.Classify(identity));

    [Fact]
    public void UwpPlanRejectsProtectedUnknownAndInvalidIdentities()
    {
        const string app = "Microsoft.BingNews_1.2.3.4_x64__8wekyb3d8bbwe";
        const string core = "Microsoft.WindowsStore_1.2.3.4_x64__8wekyb3d8bbwe";
        Assert.Equal(new[] { app }, UwpRemovalReview.Plan(new[] { app, app }, new[] { app, core }));
        Assert.Empty(UwpRemovalReview.Plan(new[] { app, core }, new[] { app, core }));
        Assert.Empty(UwpRemovalReview.Plan(new[] { app }, new[] { core }));
        Assert.Empty(UwpRemovalReview.Plan(new[] { "Microsoft.*" }, new[] { "Microsoft.*" }));
        var tooMany = System.Linq.Enumerable.Range(1, 31).Select(i => $"Example.App{i}_1.2.3.4_x64__abcdefghijklm").ToArray();
        Assert.Empty(UwpRemovalReview.Plan(tooMany, tooMany));
    }

    [Fact]
    public void UwpIndexedMetadataMatchesExactLookupIncludingAmbiguity()
    {
        var entries = new[] {
            new UwpDisplayMetadata.Entry("Microsoft.BingNews_8wekyb3d8bbwe!App", "News"),
            new UwpDisplayMetadata.Entry("Microsoft.BingNews_8wekyb3d8bbwe!Other", "Other"),
            new UwpDisplayMetadata.Entry("Microsoft.BingNews_abcdefghijklm!App", "Different publisher"),
            new UwpDisplayMetadata.Entry("Microsoft.BingWeather_8wekyb3d8bbwe!App", "Weather"),
            new UwpDisplayMetadata.Entry("Microsoft.BingWeather_8wekyb3d8bbwe!App", "Weather duplicate")
        };
        var index = UwpDisplayMetadata.IndexUnique(entries);
        foreach (var identity in new[] {
            "Microsoft.BingNews_1.2.3.4_x64__8wekyb3d8bbwe",
            "Microsoft.BingNews_1.2.3.4_x64__abcdefghijklm",
            "Microsoft.BingWeather_1.2.3.4_x64__8wekyb3d8bbwe",
            "Microsoft.BingMaps_1.2.3.4_x64__8wekyb3d8bbwe"
        })
        {
            index.TryGetValue(UwpRemovalReview.Family(identity)!, out var indexed);
            Assert.Equal(UwpDisplayMetadata.Match(identity, entries), indexed);
        }
    }

    [Fact]
    public void UwpShellMetadataRequiresUniqueExactFamily()
    {
        const string identity = "Microsoft.BingNews_1.2.3.4_x64__8wekyb3d8bbwe";
        var exact = new UwpDisplayMetadata.Entry("Microsoft.BingNews_8wekyb3d8bbwe!App", "Microsoft News");
        var wrongPublisher = new UwpDisplayMetadata.Entry("Microsoft.BingNews_abcdefghijklm!App", "Wrong");
        var unrelated = new UwpDisplayMetadata.Entry("Microsoft.BingWeather_8wekyb3d8bbwe!App", "Weather");
        Assert.Equal(exact, UwpDisplayMetadata.Match(identity, new[] { wrongPublisher, unrelated, exact }));
        Assert.Null(UwpDisplayMetadata.Match(identity, new[] { wrongPublisher, unrelated }));
        Assert.Null(UwpDisplayMetadata.Match(identity, new[] { exact, new UwpDisplayMetadata.Entry("Microsoft.BingNews_8wekyb3d8bbwe!Other", "Other") }));
        Assert.False(UwpRemovalReview.IsValidAppUserModelId("shell:AppsFolder\\Other"));
    }
}
