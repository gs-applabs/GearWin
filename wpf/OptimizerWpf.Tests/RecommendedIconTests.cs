using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class RecommendedIconTests
{
    [Fact]
    public void EveryRecommendationHasAnUnambiguousPinnedAsset()
    {
        var apps = BloatwareService.RecommendedApps;
        Assert.Equal(29, apps.Count);
        var sources = apps.Select(a => LogoCacheService.SourceFor(a.WingetId)).ToArray();
        Assert.All(sources, s => Assert.NotNull(s));
        Assert.Equal(apps.Count, sources.Select(s => s!.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(apps.Count, sources.Select(s => s!.Url).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(sources, s =>
        {
            Assert.Matches(@"^https://raw\.githubusercontent\.com/[^/]+/[^/]+/[0-9a-f]{40}/.+\.png$", s!.Url);
            Assert.NotNull(s.Sha256);
            Assert.Matches(@"^[a-f0-9]{64}$", s.Sha256);
        });
    }

    [Theory]
    [InlineData("Chrome","Google.Chrome")]
    [InlineData("Firefox","Mozilla.Firefox")]
    [InlineData("Opera","Opera.Opera")]
    [InlineData("OperaGX","Opera.OperaGX")]
    [InlineData("Vivaldi","VivaldiTechnologies.Vivaldi")]
    [InlineData("Edge","Microsoft.Edge")]
    [InlineData("Brave","BraveSoftware.BraveBrowser")]
    public void BrowserAliasesMatchTheCorrectProduct(string alias, string id)
        => Assert.Equal(id, LogoCacheService.SourceFor(alias)?.Id);

    [Fact]
    public async Task RequiredBuildContainsAllDecodableProductIcons()
    {
        // Release CI explicitly requires these resources, while offline developer
        // builds without the preparation step still have neutral placeholders.
        var required = Environment.GetEnvironmentVariable("GEARWIN_REQUIRE_RECOMMENDED_ICONS") == "1";
        var ids = BloatwareService.RecommendedApps.Select(a => a.WingetId)
            .Concat(new[] { "Opera.OperaGX", "VivaldiTechnologies.Vivaldi" }).ToArray();
        Assert.Equal(31, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var id in ids)
        {
            var source = LogoCacheService.SourceFor(id);
            Assert.NotNull(source);
            Assert.NotNull(source!.Sha256);
            Assert.Matches(@"^[a-f0-9]{64}$", source.Sha256);
            var icon = await LogoCacheService.GetLogoAsync(id);
            if (!required && icon == null) continue;
            var bitmap = Assert.IsType<BitmapImage>(icon);
            Assert.True(bitmap.IsFrozen);
            Assert.InRange(bitmap.PixelWidth, 16, LogoCacheService.MaxLogoPixels);
            Assert.InRange(bitmap.PixelHeight, 16, LogoCacheService.MaxLogoPixels);
            Assert.Same(icon, await LogoCacheService.GetLogoAsync(id));
        }
    }

    [Theory]
    [InlineData(32,32,32,32)]
    [InlineData(512,512,192,192)]
    [InlineData(256,128,192,96)]
    [InlineData(128,256,96,192)]
    [InlineData(0,100,0,0)]
    [InlineData(4096,4096,0,0)]
    public void LogoDecodeKeepsAspectAndDoesNotInventSourceDetail(int width,int height,int expectedWidth,int expectedHeight)
        => Assert.Equal((expectedWidth,expectedHeight), LogoCacheService.DecodeDimensions(width,height));

    [Fact]
    public async Task UnknownPackageNeverUsesSomeoneElsesArtwork()
    {
        Assert.False(LogoCacheService.HasLogoSource("Unknown.Product"));
        Assert.Null(await LogoCacheService.GetLogoAsync("Unknown.Product"));
    }

    [Theory]
    [InlineData("Google Chrome", "Google Chrome", true)]
    [InlineData("Google Chrome Remote Desktop", "Google Chrome", false)]
    [InlineData("Opera GX", "Opera", false)]
    [InlineData("Mozilla Firefox ESR", "Mozilla Firefox", false)]
    [InlineData("Mozilla Firefox (x64 en-US)", "Mozilla Firefox", true)]
    [InlineData("VLC media player 3.0.21", "VLC", true)]
    public void InstalledTitleCannotSelectAnotherProduct(string display, string title, bool expected)
        => Assert.Equal(expected, AppIconService.MatchesInstalledTitle(display, title));

    [Theory]
    [InlineData(@"C:\Apps\Tool.exe,0", @"C:\Apps\Tool.exe")]
    [InlineData("\"C:\\Apps\\Tool.dll\", -1", @"C:\Apps\Tool.dll")]
    [InlineData(@"C:\Apps\Logo.ico", @"C:\Apps\Logo.ico")]
    [InlineData(@"\\server\Tool.exe", null)]
    [InlineData(@"\\?\C:\Apps\Tool.exe", null)]
    [InlineData(@"C:\Apps\Tool.exe:stream", null)]
    [InlineData("relative.exe", null)]
    [InlineData(null, null)]
    public void SharedIconPathParserKeepsLocalResourcesOnly(string? value, string? expected)
        => Assert.Equal(expected, AppIconService.ParseInstalledIconPath(value));

    [Theory]
    [InlineData("Google Chrome   Google.Chrome   1.0   winget", "Google.Chrome", true)]
    [InlineData("Chrome Remote Desktop Google.ChromeRemoteDesktopHost 1.0 winget", "Google.Chrome", false)]
    [InlineData("Δεν βρέθηκε εγκατεστημένο πακέτο", "Google.Chrome", false)]
    [InlineData("Visual C++ Microsoft.VCRedist.2015+.x64 14.51 winget", "Microsoft.VCRedist.2015+.x64", true)]
    public void InstalledPackageResultRequiresExactId(string output, string id, bool expected)
        => Assert.Equal(expected, BloatwareService.OutputContainsPackageId(output, id));

    [Theory]
    [InlineData("Google.Chrome", "list --id Google.Chrome --exact --accept-source-agreements --disable-interactivity")]
    [InlineData("Microsoft.VCRedist.2015+.x64", "list --id Microsoft.VCRedist.2015+.x64 --exact --accept-source-agreements --disable-interactivity")]
    [InlineData("Google.Chrome --source msstore", null)]
    [InlineData("Google.Chrome\n", null)]
    [InlineData("", null)]
    public void RecommendationProbeUsesOnlyExactValidatedReadOnlyArguments(string id, string? expected)
        => Assert.Equal(expected, WingetService.RecommendationProbeArguments(id));

    [Theory]
    [InlineData("Chrome Google.Chrome 1.0 winget", 0, true)]
    [InlineData("Chrome Google.ChromeRemoteDesktopHost 1.0 winget", 0, null)]
    [InlineData("", -1, null)]
    [InlineData("Chrome Google.Chrome 1.0 winget", -1, null)]
    [InlineData("", unchecked((int)0x8a150014u), false)]
    public void SharedProbeRetainsConfirmedPresentAbsentUnknownSemantics(string output, int exitCode, bool? expected)
        => Assert.Equal(expected, BloatwareService.InterpretProbe(output, exitCode, "Google.Chrome"));

    [Fact]
    public void RegistrationCanConfirmPresenceWithoutAnIconAndUnknownRemainsUnknown()
    {
        var apps = new[] { new RecommendedApp("Browsers", "Google Chrome", "Google.Chrome"),
            new RecommendedApp("Browsers", "Firefox", "Mozilla.Firefox") };
        var ids = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = RecommendedInventoryService.BuildStates(apps, ids, false, new[] { "Google Chrome" });
        Assert.Equal(true, result["Google.Chrome"]);
        Assert.Null(result["Mozilla.Firefox"]);
        Assert.Equal(false, RecommendedInventoryService.BuildStates(apps, ids, true, Array.Empty<string>())["Google.Chrome"]);
    }

    [Fact]
    public void DuplicateDisplayNameCannotAuthorizeMachineMsiRemoval()
    {
        const string product = "{00000000-0000-0000-0000-000000000001}";
        var machine = new SystemInstallProbe.InstalledRecord(Microsoft.Win32.RegistryHive.LocalMachine,
            product, "Example", "1.0", null, "Example", "msiexec /x " + product, null, false, true);
        Assert.Equal(product, Assert.Single(BloatwareService.ProjectInstalledApps(new[] { machine })).MachineProductCode);
        var user = machine with { Hive = Microsoft.Win32.RegistryHive.CurrentUser, Title = "example" };
        Assert.Null(Assert.Single(BloatwareService.ProjectInstalledApps(new[] { machine, user })).MachineProductCode);
    }

    [Fact]
    public async Task CancelledRecommendedConsumerDoesNotRequestInventory()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            RecommendedInventoryService.GetAsync(ct: new System.Threading.CancellationToken(true)));
    }

    [Fact]
    public void LogoCacheBudgetsPreserveActiveDecodesAndMostRecentCompletedImages()
    {
        Assert.Equal(4, LogoCacheService.CacheBudget(PerformanceTier.Low));
        Assert.Equal(24, LogoCacheService.CacheBudget(PerformanceTier.Balanced));
        var entries = new[] { ("old", 1L, true), ("active", 2L, false),
            ("newer", 3L, true), ("current", 4L, true) };
        Assert.Equal(new[] { "old" }, LogoCacheService.SelectEvictions(entries, 2, null));
        Assert.Equal(new[] { "newer" }, LogoCacheService.SelectEvictions(entries, 2, "old"));
        Assert.Empty(LogoCacheService.SelectEvictions(entries, 3, null));
    }
}
