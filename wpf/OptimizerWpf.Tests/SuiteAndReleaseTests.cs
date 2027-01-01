using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests
{
    internal sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _f;
        public List<HttpRequestMessage> Requests { get; } = new();
        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> f) => _f = f;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            var r = _f(request);
            r.RequestMessage = request;
            return Task.FromResult(r);
        }
    }

    internal sealed class FakeProbe : IInstallProbe
    {
        public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Versions { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<UninstallEntry> Entries { get; } = new();
        public string Expand(string path) => path.Replace("%LocalAppData%", @"C:\U\AppData\Local").Replace("%ProgramFiles%", @"C:\Program Files").Replace("%AppData%", @"C:\U\AppData\Roaming");
        public bool FileExists(string path) => Files.Contains(path);
        public string? FileVersion(string path) => Versions.TryGetValue(path, out var v) ? v : null;
        public IEnumerable<UninstallEntry> UninstallEntries() => Entries;
    }

    public class RegistryTraversalTests
    {
        [Theory]
        [InlineData(true, false, 3)]
        [InlineData(true, true, 3)]
        [InlineData(false, false, 2)]
        [InlineData(false, true, 2)]
        public void RegistryLocationsPreserveConsumerPrecedenceWithoutDuplicateViews(bool is64Bit, bool userFirst, int count)
        {
            var locations = SystemInstallProbe.RegistryLocations(is64Bit, userFirst);
            Assert.Equal(count, locations.Length);
            Assert.Equal(count, locations.Distinct().Count());
            Assert.Equal(userFirst ? Microsoft.Win32.RegistryHive.CurrentUser : Microsoft.Win32.RegistryHive.LocalMachine, locations[0].Hive);
            Assert.Single(locations.Where(x => x.Hive == Microsoft.Win32.RegistryHive.CurrentUser));
            var machine = locations.Where(x => x.Hive == Microsoft.Win32.RegistryHive.LocalMachine).Select(x => x.View).ToArray();
            Assert.Equal(is64Bit ? new[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 }
                : new[] { Microsoft.Win32.RegistryView.Default }, machine);
        }
    }

    public class ReleaseVersionTests
    {
        [Theory]
        [InlineData("v6.10.0", "v6.9.9", true)]
        [InlineData("6.6.0", "6.5.5", true)]
        [InlineData("6.6.0", "6.6.0-beta.1", true)]
        [InlineData("6.6.0-beta.2", "6.6.0-beta.1", true)]
        [InlineData("6.6.0-beta.10", "6.6.0-beta.9", true)]
        [InlineData("1.2.3.4", "1.2.3", true)]
        [InlineData("6.6", "6.6.0", false)]
        [InlineData("v6.6.0+build5", "6.6.0", false)]
        [InlineData("6.5.5", "6.6.0", false)]
        public void Comparison(string a, string b, bool aIsNewer) =>
            Assert.Equal(aIsNewer, ReleaseVersion.IsNewer(a, b));

        [Theory]
        [InlineData("")] [InlineData("latest")] [InlineData("v")] [InlineData("1..2")] [InlineData("1.2.3.4.5")] [InlineData("1.2.x")] [InlineData("6.6.0-")]
        public void InvalidTagsAreNeverNewer(string tag)
        {
            Assert.False(ReleaseVersion.TryParse(tag, out _));
            Assert.False(ReleaseVersion.IsNewer(tag, "0.0.1"));
        }

        [Fact]
        public void EqualityAndMajorMinor()
        {
            Assert.Equal(ReleaseVersion.ParseOrNull("6.6"), ReleaseVersion.ParseOrNull("v6.6.0"));
            Assert.Equal(ReleaseVersion.ParseOrNull("6.6.9")!.MajorMinor, ReleaseVersion.ParseOrNull("6.6.0")!.MajorMinor);
            Assert.True(ReleaseVersion.ParseOrNull("6.6.0-rc.1")!.IsPrerelease);
        }
    }

    public class OncePerVersionStoreTests
    {
        private static string Temp() => Path.Combine(Path.GetTempPath(), "gwstore_" + Guid.NewGuid().ToString("N"), "s.json");

        [Fact]
        public void ShowsOncePerMajorMinorAndSurvivesRestart()
        {
            var p = Temp();
            var v660 = ReleaseVersion.ParseOrNull("6.6.0")!;
            var s1 = new OncePerVersionStore(p);
            Assert.True(s1.ShouldShow("guide", v660));
            s1.MarkSeen("guide", v660);
            Assert.False(s1.ShouldShow("guide", v660));
            var s2 = new OncePerVersionStore(p);   // "restart"
            Assert.False(s2.ShouldShow("guide", ReleaseVersion.ParseOrNull("6.6.3")!));   // patch: not new
            Assert.True(s2.ShouldShow("guide", ReleaseVersion.ParseOrNull("6.7.0")!));
            Assert.True(s2.ShouldShow("guide", ReleaseVersion.ParseOrNull("7.0.0")!));
        }

        [Fact]
        public void ExactModeTreatsPatchAsNew_AndNeverGoesBackwards()
        {
            var s = new OncePerVersionStore(Temp());
            s.MarkSeen("b", ReleaseVersion.ParseOrNull("6.6.1")!);
            Assert.True(s.ShouldShow("b", ReleaseVersion.ParseOrNull("6.6.2")!, majorMinorOnly: false));
            s.MarkSeen("b", ReleaseVersion.ParseOrNull("6.5.0")!);
            Assert.Equal("6.6.1", s.Get("b"));
        }

        [Fact]
        public void ExistingInstancesDoNotLoseOtherKeysOrRegressVersion()
        {
            var p = Temp();
            var a = new OncePerVersionStore(p);
            var b = new OncePerVersionStore(p);
            a.MarkSeen("guide", ReleaseVersion.ParseOrNull("7.1.0")!);
            b.SetRaw("etag", "fresh");
            b.MarkSeen("guide", ReleaseVersion.ParseOrNull("7.0.0")!);
            Assert.Equal("7.1.0", b.Get("guide"));
            Assert.Equal("fresh", a.Get("etag"));
            a.Forget("guide");
            b.SetRaw("tag", "v7.2.0");
            Assert.Null(a.Get("guide"));
            Assert.Equal("fresh", b.Get("etag"));
        }

        [Fact]
        public void BatchUpdateKeepsUnrelatedKeysAndDoesNotRewriteUnchangedValues()
        {
            var p = Temp();
            var a = new OncePerVersionStore(p);
            var b = new OncePerVersionStore(p);
            a.SetRaw("guide", "7.1.0");
            b.SetRawBatch(("etag", "abc"), ("tag", "v7.2.0"));
            var oldTime = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(p, oldTime);
            var recorded = File.GetLastWriteTimeUtc(p);
            a.SetRawBatch(("etag", "abc"), ("tag", "v7.2.0"));
            Assert.Equal(recorded, File.GetLastWriteTimeUtc(p));
            Assert.Equal("7.1.0", b.Get("guide"));
            Assert.Equal("v7.2.0", a.Get("tag"));
        }

        [Fact]
        public void OversizedExistingStoreIsNotReplaced()
        {
            var p = Temp();
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            var original = new string('x', 65537);
            File.WriteAllText(p, original);
            var s = new OncePerVersionStore(p);
            s.SetRaw("guide", "7.1.0");
            Assert.Equal(original, File.ReadAllText(p));
        }

        [Fact]
        public void OversizedNewValueDoesNotReplaceValidStore()
        {
            var p = Temp();
            var s = new OncePerVersionStore(p);
            s.SetRaw("guide", "7.1.0");
            s.SetRaw("etag", new string('x', 65537));
            Assert.Equal("7.1.0", s.Get("guide"));
            Assert.Null(s.Get("etag"));
        }

        [Fact]
        public void ParallelInstancesMergeIndependentWrites()
        {
            var p = Temp();
            System.Threading.Tasks.Parallel.For(0, 12, i => new OncePerVersionStore(p).SetRaw("key" + i, "value" + i));
            var state = new OncePerVersionStore(p).Snapshot();
            Assert.Equal(12, state.Count);
            for (int i = 0; i < 12; i++) Assert.Equal("value" + i, state["key" + i]);
        }

        [Fact]
        public void CorruptFileStartsEmpty_AndRawValuesRoundTrip()
        {
            var p = Temp();
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllText(p, "{ not json");
            var s = new OncePerVersionStore(p);
            Assert.Null(s.Get("x"));
            s.SetRaw("etag", "W/\"abc\"");
            Assert.Equal("W/\"abc\"", new OncePerVersionStore(p).Get("etag"));
            s.SetRaw("etag", null);
            Assert.Null(new OncePerVersionStore(p).Get("etag"));
        }
    }

    public class SuiteCatalogTests
    {
        private const string Good = """
        { "schema": 1, "updated": "2026-10-23", "owner": "gs-applabs", "future": 1, "apps": [
          { "id": "a", "name": "A", "repo": "Aapp", "installerAsset": "^A\\.exe$", "checksumAsset": "A.exe.sha256", "uninstallDisplayName": "A", "paths": ["%LocalAppData%\\A\\A.exe"],
            "unknown": 5, "tagline": {"en":"t","el":"τ"}, "capabilities": {"en":["x","y"]} } ] }
        """;

        [Fact]
        public void ParsesGoodCatalogueAndIgnoresUnknownFields()
        {
            var c = SuiteCatalogService.Parse(Good, out var err);
            Assert.Null(err);
            Assert.Equal("A", c!.Apps.Single().Name);
            Assert.Equal("τ", c.Apps[0].TaglineFor("el"));
            Assert.Equal("t", c.Apps[0].TaglineFor("de"));   // fallback en
            Assert.Equal(2, c.Apps[0].CapabilitiesFor("ja").Count);
        }

        [Fact]
        public void EmbeddedCatalogueIsValidAndComplete()
        {
            var c = SuiteCatalogService.LoadEmbedded();
            Assert.Equal(new[] { "opsis", "newscrawler", "chronikologio", "gearwin", "kombos", "mediasuite" }, c.Apps.Select(a => a.Id));
            Assert.Contains(c.Apps, a => a.Id == "gearwin");
            Assert.All(c.Apps, a => { Assert.NotEmpty(a.Paths); Assert.NotEmpty(a.CapabilitiesFor("en")); Assert.NotEmpty(a.CapabilitiesFor("el")); });
        }

        [Fact]
        public void EmbeddedSuiteMatchesPublishedInstallerContracts()
        {
            var c = SuiteCatalogService.LoadEmbedded();
            var expected = new Dictionary<string, string>
            {
                ["opsis"] = "OpsisSetup.exe",
                ["newscrawler"] = "OpsisNewsCrawler-Setup.exe",
                ["chronikologio"] = "ChronikologioSetup.exe",
                ["gearwin"] = "GearWin-Setup-7.0.0.exe",
                ["kombos"] = "KombosSetup-4.9.9.exe",
                ["mediasuite"] = "OpsisMediaSuite-Setup-2.4.2.exe"
            };
            foreach (var app in c.Apps)
            {
                var asset = expected[app.Id];
                Assert.Matches(app.InstallerAssetPattern, asset);
                if (app.ChecksumAsset != null) Assert.Equal(asset + ".sha256", app.ChecksumAsset);
                Assert.DoesNotMatch(app.InstallerAssetPattern, asset + ".sha256");
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("{ broken")]
        [InlineData("[]")]
        [InlineData("{\"schema\":2,\"apps\":[]}")]
        [InlineData("{\"schema\":1,\"apps\":[]}")]
        [InlineData("{\"schema\":1,\"owner\":\"evil\",\"apps\":[{\"id\":\"a\",\"name\":\"A\",\"repo\":\"r\",\"installerAsset\":\"x\"}]}")]
        public void RejectsMalformedOrForeign(string json)
        {
            Assert.Null(SuiteCatalogService.Parse(json, out var err));
            Assert.NotNull(err);
        }

        [Fact]
        public void RejectsAmbiguousOrNonCanonicalCatalogueIdentity()
        {
            Assert.Null(SuiteCatalogService.Parse(Good.Replace("\"schema\": 1", "\"schema\": 1, \"schema\": 1"), out _));
            Assert.Null(SuiteCatalogService.Parse(Good.Replace("\"id\": \"a\"", "\"id\": \"a\", \"id\": \"b\""), out _));
            Assert.Null(SuiteCatalogService.Parse(Good.Replace("\"owner\": \"gs-applabs\"", "\"owner\": 1"), out _));
            Assert.Null(SuiteCatalogService.Parse(Good.Replace("2026-10-23", "not-a-date"), out _));
            Assert.Null(SuiteCatalogService.Parse(Good.Replace("\"Aapp\"", "\"Aapp\\n\""), out _));
        }

        [Fact]
        public async Task DelayedCatalogueCannotReplaceNewerCache()
        {
            var dir = Path.Combine(Path.GetTempPath(), "gwcat_race_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var path = Path.Combine(dir, "suite-apps.cache.json");
                var newer = Good.Replace("2026-10-23", "2099-01-02");
                var older = Good.Replace("2026-10-23", "2099-01-01");
                var handler = new FakeHandler(_ =>
                {
                    File.WriteAllText(path, newer);
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(older) };
                });
                var result = await SuiteCatalogService.LoadAsync(dir, handler);
                Assert.Equal("2099-01-02", result.Catalog.Updated);
                Assert.Equal(newer, File.ReadAllText(path));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void RejectsOversize()
        {
            var big = Good.Replace("\"t\"", "\"" + new string('x', SuiteCatalogService.MaxBytes + 10) + "\"");
            Assert.Null(SuiteCatalogService.Parse(big, out var err));
            Assert.Equal("too-large", err);
        }

        [Theory]
        [InlineData("../evil")] [InlineData("a/b")] [InlineData("a b")] [InlineData("..")] [InlineData("")]
        public void SkipsAppsWithBadRepo(string repo)
        {
            var json = Good.Replace("\"Aapp\"", System.Text.Json.JsonSerializer.Serialize(repo));
            Assert.Null(SuiteCatalogService.Parse(json, out var err));
            Assert.Equal("no-valid-apps", err);
        }

        [Fact]
        public void SkipsAppWithBadRegexAndKeepsOthers()
        {
            var json = """{ "schema":1, "apps":[ {"id":"bad","name":"B","repo":"r","installerAsset":"([unclosed"}, {"id":"ok","name":"O","repo":"r2","installerAsset":"^o$"} ] }""";
            var c = SuiteCatalogService.Parse(json, out _);
            Assert.Equal("ok", c!.Apps.Single().Id);
        }

        [Theory]
        [InlineData("https://raw.githubusercontent.com/gs-applabs/Opsis/main/suite/apps.json", true)]
        [InlineData("https://api.github.com/repos/o/r/releases/latest", true)]
        [InlineData("https://github.com/o/r/releases", true)]
        [InlineData("http://github.com/o/r", false)]
        [InlineData("https://evil.com/github.com", false)]
        [InlineData("https://github.com.evil.com/x", false)]
        [InlineData("https://user:pw@github.com/x", false)]
        [InlineData("https://github.com:8443/x", false)]
        [InlineData("file:///c:/x", false)]
        [InlineData("javascript:alert(1)", false)]
        [InlineData("", false)]
        public void UrlAllowList(string url, bool ok) => Assert.Equal(ok, SuiteCatalogService.IsAllowedUrl(url));

        [Fact]
        public async Task FetchRefusesBadHostAndOversizeAndHttpErrors()
        {
            var h = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new string('x', SuiteCatalogService.MaxBytes + 1)) });
            Assert.Null(await SuiteCatalogService.FetchAsync("https://evil.example/apps.json", h, TimeSpan.FromSeconds(2)));
            Assert.Empty(h.Requests);   // no request is even made to a bad host
            Assert.Null(await SuiteCatalogService.FetchAsync(SuiteCatalogService.CatalogUrl, h, TimeSpan.FromSeconds(2)));
            var h404 = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
            Assert.Null(await SuiteCatalogService.FetchAsync(SuiteCatalogService.CatalogUrl, h404, TimeSpan.FromSeconds(2)));
        }

        [Fact]
        public async Task CorruptFreshCacheDoesNotSuppressNetworkRefresh()
        {
            var dir = Path.Combine(Path.GetTempPath(), "gwcat_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "suite-apps.cache.json"), "{bad");
                var live = Good.Replace("2026-10-23", "2099-01-01");
                var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(live) });
                var result = await SuiteCatalogService.LoadAsync(dir, handler);
                Assert.True(result.Live);
                Assert.Equal("live", result.Source);
                Assert.Single(handler.Requests);
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public async Task CancelledCatalogueAndReleaseRequestsDoNotMasqueradeAsOffline()
        {
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            var handler = new FakeHandler(_ => throw new InvalidOperationException("request should not start"));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SuiteCatalogService.LoadAsync(handler: handler, ct: cancel.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GitHubReleaseClient.GetLatestAsync("gs-applabs", "GearWin", handler: handler, ct: cancel.Token));
            Assert.Empty(handler.Requests);
        }

        [Fact]
        public async Task LoadPrefersNewerLiveFileCachesIt_AndFallsBackSilently()
        {
            var dir = Path.Combine(Path.GetTempPath(), "gwcat_" + Guid.NewGuid().ToString("N"));
            var live = Good.Replace("2026-10-23", "2099-01-01");
            var h = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(live) });
            var (cat, isLive, source) = await SuiteCatalogService.LoadAsync(dir, h);
            Assert.True(isLive);
            Assert.Equal("https://raw.githubusercontent.com/gs-applabs/Opsis/main/suite/apps.json", h.Requests.Single().RequestUri!.AbsoluteUri);
            Assert.Equal("live", source);
            Assert.Equal("A", cat.Apps.Single().Name);
            // second call within 24 h: no new request, uses cache
            var h2 = new FakeHandler(_ => throw new InvalidOperationException("must not be called"));
            var (cat2, isLive2, src2) = await SuiteCatalogService.LoadAsync(dir, h2);
            Assert.False(isLive2);
            Assert.Equal("cache", src2);
            Assert.Equal("A", cat2.Apps.Single().Name);
            // failing network and empty cache: embedded
            var (cat3, _, src3) = await SuiteCatalogService.LoadAsync(Path.Combine(dir, "other"), new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)));
            Assert.Equal("embedded", src3);
            Assert.Equal(6, cat3.Apps.Count);
            // an older live file never replaces the embedded one
            var old = Good.Replace("2026-10-23", "2020-01-01");
            var (cat4, _, src4) = await SuiteCatalogService.LoadAsync(Path.Combine(dir, "third"), new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(old) }));
            Assert.Equal("embedded", src4);
            Assert.Equal(6, cat4.Apps.Count);
        }
    }

    public class InstalledAppDetectorTests
    {
        private static SuiteApp App(string id, string display, params string[] paths) =>
            new(id, id, id, "^x$", null, display, paths, new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>());

        [Fact]
        public void DetectsByKnownPathWithFileVersion()
        {
            var p = new FakeProbe();
            p.Files.Add(@"C:\U\AppData\Local\Programs\Kombos\Kombos.exe");
            p.Versions[@"C:\U\AppData\Local\Programs\Kombos\Kombos.exe"] = "1.4.2 (abc)".Split(' ')[0];
            var info = InstalledAppDetector.Detect(App("kombos", "Kombos", @"%LocalAppData%\Programs\Kombos\Kombos.exe"), p);
            Assert.True(info.Installed);
            Assert.Equal(ReleaseVersion.ParseOrNull("1.4.2"), info.Version);
            Assert.EndsWith("Kombos.exe", info.ExePath);
        }

        [Fact]
        public void FallsBackToUninstallEntryAndUsesExactNameOnly()
        {
            var p = new FakeProbe();
            p.Entries.Add(new UninstallEntry("Opsis News Crawler", "0.14.3", null));
            Assert.False(InstalledAppDetector.Detect(App("opsis", "Opsis", @"%ProgramFiles%\Opsis\Opsis.exe"), p).Installed);   // no prefix match
            var crawler = InstalledAppDetector.Detect(App("nc", "Opsis News Crawler"), p);
            Assert.True(crawler.Installed);
            Assert.Equal(ReleaseVersion.ParseOrNull("0.14.3"), crawler.Version);
        }

        [Fact]
        public void OpsisIsDetectedByOpsisExeOnly()
        {
            var opsis = App("opsis", "Opsis - Desktop Customization", @"%ProgramFiles%\Opsis - Desktop Customization\Opsis.exe");
            // a stale/foreign uninstall entry with the exact name but no Opsis.exe next to it is NOT an installation
            var stale = new FakeProbe();
            stale.Entries.Add(new UninstallEntry("Opsis - Desktop Customization", "2.6.0", @"C:\Gone\Opsis"));
            Assert.False(InstalledAppDetector.Detect(opsis, stale).Installed);
            // the plugin/other Opsis products never count
            var other = new FakeProbe();
            other.Entries.Add(new UninstallEntry("Opsis News Crawler", "0.14.3", null));
            Assert.False(InstalledAppDetector.Detect(opsis, other).Installed);
            // Opsis.exe at the registered install location counts, and its path is returned
            var ok = new FakeProbe();
            ok.Entries.Add(new UninstallEntry("Opsis - Desktop Customization", "2.6.0", @"C:\Program Files\Opsis - Desktop Customization"));
            ok.Files.Add(@"C:\Program Files\Opsis - Desktop Customization\Opsis.exe");
            var info = InstalledAppDetector.Detect(opsis, ok);
            Assert.True(info.Installed);
            Assert.EndsWith("Opsis.exe", info.ExePath);
        }

        [Fact]
        public void LegacyWaveframeDoesNotCountAsMediaSuite()
        {
            var app = App("mediasuite", "Opsis Media Suite", @"%ProgramFiles%\Opsis Media Suite\Opsis Media Suite.exe",
                @"%ProgramFiles%\Waveframe\Waveframe.exe");
            var p = new FakeProbe();
            p.Files.Add(@"C:\Program Files\Waveframe\Waveframe.exe");
            p.Entries.Add(new UninstallEntry("Opsis Media Suite", "2.4.2", @"C:\Program Files\Waveframe"));
            Assert.False(InstalledAppDetector.Detect(app, p).Installed);
            p.Files.Add(@"C:\Program Files\Opsis Media Suite\Opsis Media Suite.exe");
            p.Versions[@"C:\Program Files\Opsis Media Suite\Opsis Media Suite.exe"] = "2.4.2";
            var found = InstalledAppDetector.Detect(app, p);
            Assert.True(found.Installed);
            Assert.EndsWith("Opsis Media Suite.exe", found.ExePath);
            Assert.Equal(ReleaseVersion.ParseOrNull("2.4.2"), found.Version);
        }

        [Fact]
        public void PluginPresenceDoesNotOfferDllLaunch()
        {
            var p = new FakeProbe();
            p.Files.Add(@"C:\U\AppData\Roaming\Opsis\plugins\Crawler.dll");
            var found = InstalledAppDetector.Detect(App("newscrawler", "Opsis News Crawler",
                @"%AppData%\Opsis\plugins\Crawler.dll"), p);
            Assert.True(found.Installed);
            Assert.Null(found.ExePath);
        }

        [Fact]
        public void RegisteredCustomLocationPrefersActualExecutableVersion()
        {
            var p = new FakeProbe();
            p.Entries.Add(new UninstallEntry("Opsis Media Suite", "2.0.0", @"D:\Media"));
            p.Files.Add(@"D:\Media\Opsis Media Suite.exe");
            p.Versions[@"D:\Media\Opsis Media Suite.exe"] = "2.4.2";
            var info = InstalledAppDetector.Detect(App("mediasuite", "Opsis Media Suite",
                @"%ProgramFiles%\Opsis Media Suite\Opsis Media Suite.exe"), p);
            Assert.True(info.Installed);
            Assert.Equal(ReleaseVersion.ParseOrNull("2.4.2"), info.Version);
        }

        [Fact]
        public void NothingInstalled() => Assert.False(InstalledAppDetector.Detect(App("x", "X", @"%ProgramFiles%\X\X.exe"), new FakeProbe()).Installed);

        [Fact]
        public void UnexpandedVariablesAreIgnored()
        {
            var p = new FakeProbe();
            p.Files.Add(@"%UnknownVar%\X.exe");
            Assert.False(InstalledAppDetector.Detect(App("x", "X", @"%UnknownVar%\X.exe"), p).Installed);
        }

        [Fact]
        public void StateMapping()
        {
            var v1 = ReleaseVersion.ParseOrNull("1.0.0"); var v2 = ReleaseVersion.ParseOrNull("1.1.0");
            Assert.Equal(SuiteInstallState.ThisApp, InstalledAppDetector.StateFor(true, new InstalledInfo(false, null, null), v2));
            Assert.Equal(SuiteInstallState.NotInstalled, InstalledAppDetector.StateFor(false, new InstalledInfo(false, null, null), v2));
            Assert.Equal(SuiteInstallState.Installed, InstalledAppDetector.StateFor(false, new InstalledInfo(true, v2, "x"), v2));
            Assert.Equal(SuiteInstallState.Installed, InstalledAppDetector.StateFor(false, new InstalledInfo(true, null, "x"), v2));
            Assert.Equal(SuiteInstallState.UpdateAvailable, InstalledAppDetector.StateFor(false, new InstalledInfo(true, v1, "x"), v2));
        }
    }

    public class ReleaseAndInstallerTests
    {

        [Fact]
        public void ConfirmedSuiteInstallerRejectsChangedBytesNameOrUrl()
        {
            var asset = new ReleaseAsset("Setup.exe", "https://github.com/gs-applabs/Kombos/releases/download/v1.0.0/Setup.exe", 100, new string('a', 64));
            var confirmed = new VerifiedInstaller(asset, new string('a', 64));
            Assert.True(SuiteInstallerService.SameConfirmedInstaller(confirmed, confirmed));
            Assert.False(SuiteInstallerService.SameConfirmedInstaller(confirmed, confirmed with { Asset = asset with { Size = 101 } }));
            Assert.False(SuiteInstallerService.SameConfirmedInstaller(confirmed, confirmed with { Asset = asset with { Name = "Other.exe" } }));
            Assert.False(SuiteInstallerService.SameConfirmedInstaller(confirmed, confirmed with { Asset = asset with { Url = asset.Url + "?changed" } }));
            Assert.False(SuiteInstallerService.SameConfirmedInstaller(confirmed, confirmed with { ExpectedSha256 = new string('b', 64) }));
        }


        [Theory]
        [InlineData("null")]
        [InlineData("42")]
        [InlineData("\"unexpected\"")]
        public void MalformedAssetEntryDoesNotCrashReleaseParsing(string entry)
        {
            var json = "{\"tag_name\":\"v9.9.9\",\"assets\":[" + entry + "]}";
            var release = GitHubReleaseClient.Parse(json, "gs-applabs", "GearWin");
            Assert.NotNull(release);
            Assert.Empty(release!.Assets);
        }

        [Theory]
        [InlineData("\"false\"")]
        [InlineData("null")]
        [InlineData("1")]
        public void MalformedDraftFlagDoesNotPublishRelease(string flag)
        {
            var json = "{\"tag_name\":\"v9.9.9\",\"draft\":" + flag + "}";
            Assert.Null(GitHubReleaseClient.Parse(json, "gs-applabs", "GearWin"));
        }

        [Fact]
        public void MalformedAssetSizeDoesNotThrow()
        {
            var json = "{\"tag_name\":\"v9.9.9\",\"assets\":[{\"name\":\"GearWin-Setup-9.9.9.exe\",\"browser_download_url\":\"https://github.com/gs-applabs/GearWin/releases/download/v9.9.9/GearWin-Setup-9.9.9.exe\",\"size\":\"unknown\"}]}";
            var release = GitHubReleaseClient.Parse(json, "gs-applabs", "GearWin");
            Assert.NotNull(release);
            Assert.Equal(0L, Assert.Single(release!.Assets).Size);
        }

        private const string Owner = "gs-applabs";

        private static string ReleaseJson(string tag, string sha = "", bool prerelease = false, string assetUrl = "", string assetName = "GearWin-Setup-9.9.9.exe")
        {
            var url = assetUrl.Length > 0 ? assetUrl : $"https://github.com/{Owner}/GearWin/releases/download/{tag}/{assetName}";
            var digest = sha.Length > 0 ? $"\"digest\":\"sha256:{sha}\"," : "";
            return $$"""{"tag_name":"{{tag}}","prerelease":{{prerelease.ToString().ToLowerInvariant()}},"draft":false,"html_url":"https://github.com/{{Owner}}/GearWin/releases/tag/{{tag}}","body":"notes","assets":[{"name":"{{assetName}}",{{digest}}"size":5,"browser_download_url":"{{url}}"}]}""";
        }

        [Fact]
        public void ParseIgnoresPrereleasesDraftsAndForeignAssetUrls()
        {
            Assert.Null(GitHubReleaseClient.Parse(ReleaseJson("v9.9.9", prerelease: true), Owner, "GearWin"));
            var r = GitHubReleaseClient.Parse(ReleaseJson("v9.9.9", assetUrl: "https://evil.com/x.exe"), Owner, "GearWin")!;
            Assert.Empty(r.Assets);
            var ok = GitHubReleaseClient.Parse(ReleaseJson("v9.9.9", new string('a', 64)), Owner, "GearWin")!;
            Assert.Equal(new string('a', 64), ok.Assets.Single().Sha256);
            Assert.Null(GitHubReleaseClient.Parse("{\"tag_name\":\"nightly\"}", Owner, "GearWin"));
            Assert.Null(GitHubReleaseClient.Parse("not json", Owner, "GearWin"));
        }

        [Fact]
        public void AmbiguousReleaseMetadataCannotAuthorizeAnInstaller()
        {
            var json = ReleaseJson("v9.9.9", new string('a', 64));
            Assert.Null(GitHubReleaseClient.Parse(json.Insert(json.IndexOf('{') + 1, "\"tag_name\":\"v8.8.8\","), Owner, "GearWin"));
            var root = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
            var assets = root["assets"]!.AsArray();
            assets.Add(assets[0]!.DeepClone());
            Assert.Null(GitHubReleaseClient.Parse(root.ToJsonString(), Owner, "GearWin"));
        }

        [Theory]
        [InlineData("not json")]
        [InlineData("{\"tag_name\":\"nightly\"}")]
        [InlineData("{\"tag_name\":\"v9.9.9\",\"tag_name\":\"v1.0.0\"}")]
        public async Task InvalidSuccessfulMetadataDoesNotAdoptValidator(string body)
        {
            var handler = new FakeHandler(_ =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
                response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"untrusted\"");
                return response;
            });
            var result = await GitHubReleaseClient.GetLatestAsync(Owner, "GearWin", "\"known\"", handler);
            Assert.Equal(ReleaseFetchStatus.Failed, result.Status);
            Assert.Null(result.Release);
            Assert.Equal("\"known\"", result.ETag);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("*")]
        public async Task UnsolicitedNotModifiedIsNotReleaseEvidence(string? etag)
        {
            var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotModified));
            var result = await GitHubReleaseClient.GetLatestAsync(Owner, "GearWin", etag, handler);
            Assert.Equal(ReleaseFetchStatus.Failed, result.Status);
            Assert.Null(result.Release);
            Assert.Null(result.ETag);
        }

        [Fact]
        public async Task RedirectedUnconditional304CannotValidatePreviousMetadata()
        {
            int calls = 0;
            var handler = new FakeHandler(req =>
            {
                if (++calls == 1)
                {
                    Assert.True(req.Headers.Contains("If-None-Match"));
                    var redirect = new HttpResponseMessage(HttpStatusCode.Redirect);
                    redirect.Headers.Location = new Uri("https://api.github.com/repos/gs-applabs/GearWin/releases/latest");
                    return redirect;
                }
                Assert.False(req.Headers.Contains("If-None-Match"));
                return new HttpResponseMessage(HttpStatusCode.NotModified);
            });
            var result = await GitHubReleaseClient.GetLatestAsync(Owner, "GearWin", "\"known\"", handler);
            Assert.Equal(2, calls);
            Assert.Equal(ReleaseFetchStatus.Failed, result.Status);
            Assert.Null(result.Release);
        }

        [Fact]
        public async Task MissingStableReleaseRetiresConditionalStateButKeepsNotificationPreference()
        {
            var store = new OncePerVersionStore(Path.Combine(Path.GetTempPath(), "gwrc_" + Guid.NewGuid().ToString("N"), "s.json"));
            var current = ReleaseVersion.ParseOrNull("6.6.0")!;
            var first = new FakeHandler(_ =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ReleaseJson("v9.9.9", new string('c', 64))) };
                response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"known\"");
                return response;
            });
            Assert.Equal(ReleaseFetchStatus.Ok, (await ReleaseCheckService.CheckAsync(store, current, first)).Status);
            store.SetRaw("gearwin.balloon", "9.9.9");
            var gone = await ReleaseCheckService.CheckAsync(store, current, new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
            Assert.Equal(ReleaseFetchStatus.NoStableRelease, gone.Status);
            Assert.False(gone.CanInstallInApp);
            Assert.Null(store.Get("gearwin.etag"));
            Assert.Null(store.Get("gearwin.latest"));
            Assert.Equal("9.9.9", store.Get("gearwin.balloon"));
            var stale = await ReleaseCheckService.CheckAsync(store, current, new FakeHandler(req =>
            {
                Assert.False(req.Headers.Contains("If-None-Match"));
                return new HttpResponseMessage(HttpStatusCode.NotModified);
            }));
            Assert.Equal(ReleaseFetchStatus.Failed, stale.Status);
        }

        [Fact]
        public async Task InvalidUtf8CannotBecomeReleaseMetadata()
        {
            var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[] { 0x7b, 0x22, 0xff, 0x22, 0x3a, 0x30, 0x7d })
            });
            var result = await GitHubReleaseClient.GetLatestAsync(Owner, "GearWin", handler: handler);
            Assert.Equal(ReleaseFetchStatus.Failed, result.Status);
            Assert.Null(result.Release);
        }

        [Fact]
        public async Task EtagIsSentAndNotModifiedIsHandled()
        {
            var h = new FakeHandler(req =>
            {
                if (req.Headers.TryGetValues("If-None-Match", out var v) && v.Contains("\"e1\"")) return new HttpResponseMessage(HttpStatusCode.NotModified);
                var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ReleaseJson("v9.9.9", new string('b', 64))) };
                resp.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"e1\"");
                return resp;
            });
            var first = await GitHubReleaseClient.GetLatestAsync(Owner, "GearWin", null, h);
            Assert.Equal(ReleaseFetchStatus.Ok, first.Status);
            Assert.Equal("\"e1\"", first.ETag);
            var second = await GitHubReleaseClient.GetLatestAsync(Owner, "GearWin", first.ETag, h);
            Assert.Equal(ReleaseFetchStatus.NotModified, second.Status);
            var fail = await GitHubReleaseClient.GetLatestAsync(Owner, "GearWin", null, new FakeHandler(_ => throw new HttpRequestException("offline")));
            Assert.Equal(ReleaseFetchStatus.Failed, fail.Status);
        }

        [Theory]
        [InlineData("9.9.9", "6.6.0", null, true)]
        [InlineData("9.9.9", "6.6.0", "9.9.9", false)]      // already told about this version
        [InlineData("9.9.9", "6.6.0", "9.0.0", true)]       // told about an older one -> tell again
        [InlineData("6.6.0", "6.6.0", null, false)]
        [InlineData("6.5.5", "6.6.0", null, false)]
        public void OncePerVersionRule(string latest, string current, string? notified, bool expected) =>
            Assert.Equal(expected, ReleaseCheckService.ShouldNotify(ReleaseVersion.ParseOrNull(current)!, ReleaseVersion.ParseOrNull(latest)!, notified));

        [Theory]
        [InlineData(false, "99.1.1")]
        [InlineData(true, "99.1.2")]
        public void ReleasePresentationUsesOnlySelectedChannelAndPersistsAfterAdmission(bool native, string tag)
        {
            var version = ReleaseVersion.ParseOrNull(tag)!;
            var store = new OncePerVersionStore(Path.Combine(Path.GetTempPath(), "gwrc_" + Guid.NewGuid().ToString("N"), "s.json"));
            int custom = 0, windows = 0;
            bool Custom() { custom++; Assert.Null(store.Get("gearwin.balloon")); return true; }
            bool Native() { windows++; Assert.Null(store.Get("gearwin.balloon")); return true; }
            Assert.True(ReleaseCheckService.TryPresentRelease(store, version, () => ReleaseCheckService.TryPresentNotification(native, Custom, Native)));
            Assert.Equal(native ? 0 : 1, custom);
            Assert.Equal(native ? 1 : 0, windows);
            Assert.Equal(version.ToString(), store.Get("gearwin.balloon"));
            Assert.True(ReleaseCheckService.TryPresentRelease(store, version, () => throw new Exception("Duplicate")));
        }

        [Fact]
        public void RefusedReleaseDoesNotMarkSeenOrFallback()
        {
            var version = ReleaseVersion.ParseOrNull("99.1.3")!;
            var store = new OncePerVersionStore(Path.Combine(Path.GetTempPath(), "gwrc_" + Guid.NewGuid().ToString("N"), "s.json"));
            Assert.False(new AppSettings().SelfUpdateUseWindowsNotification);
            Assert.False(ReleaseCheckService.TryPresentRelease(store, version, () => ReleaseCheckService.TryPresentNotification(false,
                () => false, () => throw new Exception("Unexpected fallback"))));
            Assert.Null(store.Get("gearwin.balloon"));
            Assert.True(ReleaseCheckService.TryPresentRelease(store, version, () => ReleaseCheckService.TryPresentNotification(true,
                () => throw new Exception("Wrong channel"), () => true)));
            Assert.Equal(version.ToString(), store.Get("gearwin.balloon"));
        }

        [Fact]
        public void SkippedReleaseCannotPresentOnEitherChannel()
        {
            var version = ReleaseVersion.ParseOrNull("99.1.4")!;
            var store = new OncePerVersionStore(Path.Combine(Path.GetTempPath(), "gwrc_" + Guid.NewGuid().ToString("N"), "s.json"));
            store.MarkSeen("gearwin.skipped", version);
            Assert.True(ReleaseCheckService.TryPresentRelease(store, version, () => throw new Exception("Skipped")));
            Assert.Null(store.Get("gearwin.balloon"));
        }

        [Fact]
        public void ParallelNotificationSettingMigratesWithoutDuplicatePreference()
        {
            var defaults = System.Text.Json.JsonSerializer.Serialize(new AppSettings());
            var legacy = defaults.Replace("\"SelfUpdateUseWindowsNotification\":false", "\"UseWindowsReleaseBalloon\":true");
            Assert.NotEqual(defaults, legacy);
            Assert.True(AppSettingsService.ParseSettings(legacy).SelfUpdateUseWindowsNotification);
            var both = defaults.Insert(1, "\"UseWindowsReleaseBalloon\":true,");
            Assert.False(AppSettingsService.ParseSettings(both).SelfUpdateUseWindowsNotification);
            Assert.DoesNotContain("UseWindowsReleaseBalloon", System.Text.Json.JsonSerializer.Serialize(AppSettingsService.ParseSettings(legacy)));
        }

        [Fact]
        public void SkippedVersionIsNeverAnnounced()
        {
            var cur = ReleaseVersion.ParseOrNull("6.7.0")!;
            Assert.False(ReleaseCheckService.ShouldNotify(cur, ReleaseVersion.ParseOrNull("6.8.0")!, null, "6.8.0"));
            Assert.False(ReleaseCheckService.ShouldNotify(cur, ReleaseVersion.ParseOrNull("6.7.5")!, null, "6.8.0"));
            Assert.True(ReleaseCheckService.ShouldNotify(cur, ReleaseVersion.ParseOrNull("6.9.0")!, null, "6.8.0"));
        }

        [Fact]
        public void ConditionalReleaseResponseCannotReuseChangedCache()
        {
            var requested = new System.Collections.Generic.Dictionary<string, string> { ["gearwin.etag"] = "\"old\"", ["gearwin.latest"] = "v7.1.0", ["gearwin.cani"] = "1" };
            var current = new System.Collections.Generic.Dictionary<string, string>(requested);
            current["gearwin.balloon"] = "7.0.0";
            Assert.True(ReleaseCheckService.CacheMatchesRequest(requested, current));
            current["gearwin.cani"] = "0";
            Assert.False(ReleaseCheckService.CacheMatchesRequest(requested, current));
            current["gearwin.cani"] = "1";
            current["gearwin.latest"] = "v7.2.0";
            Assert.False(ReleaseCheckService.CacheMatchesRequest(requested, current));
        }

        [Fact]
        public async Task DelayedReleaseResponseCannotReplaceNewerStoreState()
        {
            var store = new OncePerVersionStore(Path.Combine(Path.GetTempPath(), "gwrc_" + Guid.NewGuid().ToString("N"), "s.json"));
            var h = new FakeHandler(_ =>
            {
                store.SetRawBatch(("gearwin.latest", "v10.0.0"), ("gearwin.etag", "\"new\""));
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ReleaseJson("v9.9.9", new string('c', 64))) };
            });
            var outcome = await ReleaseCheckService.CheckAsync(store, ReleaseVersion.ParseOrNull("6.6.0")!, h);
            Assert.Equal(ReleaseFetchStatus.Failed, outcome.Status);
            Assert.False(outcome.ShouldNotify);
            Assert.Equal("v10.0.0", store.Get("gearwin.latest"));
            Assert.Equal("\"new\"", store.Get("gearwin.etag"));
        }

        [Fact]
        public async Task CheckAsyncRemembersEtagAndUsesStoredTagOn304()
        {
            var store = new OncePerVersionStore(Path.Combine(Path.GetTempPath(), "gwrc_" + Guid.NewGuid().ToString("N"), "s.json"));
            var h = new FakeHandler(req =>
            {
                if (req.Headers.Contains("If-None-Match")) return new HttpResponseMessage(HttpStatusCode.NotModified);
                var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ReleaseJson("v9.9.9", new string('c', 64))) };
                resp.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"zz\"");
                return resp;
            });
            var cur = ReleaseVersion.ParseOrNull("6.6.0")!;
            var a = await ReleaseCheckService.CheckAsync(store, cur, h);
            Assert.True(a.ShouldNotify);
            Assert.True(a.CanInstallInApp);
            var b = await ReleaseCheckService.CheckAsync(store, cur, h);   // 304
            Assert.Equal(ReleaseFetchStatus.NotModified, b.Status);
            Assert.Equal("v9.9.9", b.Tag);
            Assert.True(b.ShouldNotify);   // not marked as notified until the balloon is really shown
            store.MarkSeen("gearwin.balloon", b.Latest!);
            Assert.False((await ReleaseCheckService.CheckAsync(store, cur, h)).ShouldNotify);
        }

        [Fact]
        public async Task OrphanedEtagAndUntrustedCachedReleasePageAreNotAccepted()
        {
            var store = new OncePerVersionStore(Path.Combine(Path.GetTempPath(), "gwrc_" + Guid.NewGuid().ToString("N"), "s.json"));
            store.SetRaw("gearwin.etag", "\"orphan\"");
            var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotModified));
            var current = ReleaseVersion.ParseOrNull("6.6.0")!;
            var invalid = await ReleaseCheckService.CheckAsync(store, current, handler);
            Assert.Equal(ReleaseFetchStatus.Failed, invalid.Status);
            Assert.False(handler.Requests.Single().Headers.Contains("If-None-Match"));
            store.SetRawBatch(("gearwin.latest", "v9.9.9"), ("gearwin.page", "https://github.com/other/repo/releases/tag/v9.9.9"), ("gearwin.cani", "1"));
            var cached = await ReleaseCheckService.CheckAsync(store, current, handler);
            Assert.Equal("https://github.com/gs-applabs/GearWin/releases/tag/v9.9.9", cached.PageUrl);
            Assert.True(cached.ShouldNotify);
        }

        [Fact]
        public async Task PartialConditionalMetadataForcesFullRefresh()
        {
            var store = new OncePerVersionStore(Path.Combine(Path.GetTempPath(), "gwrc_" + Guid.NewGuid().ToString("N"), "s.json"));
            store.SetRawBatch(("gearwin.latest", "v9.9.9"), ("gearwin.etag", "\"partial\""));
            var handler = new FakeHandler(req =>
            {
                Assert.False(req.Headers.Contains("If-None-Match"));
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ReleaseJson("v9.9.9", new string('a', 64))) };
            });
            var outcome = await ReleaseCheckService.CheckAsync(store, ReleaseVersion.ParseOrNull("6.6.0")!, handler);
            Assert.Equal(ReleaseFetchStatus.Ok, outcome.Status);
            Assert.True(outcome.CanInstallInApp);
        }

        [Fact]
        public async Task ReleaseWithoutDigestCannotBeInstalledInApp()
        {
            var store = new OncePerVersionStore(Path.Combine(Path.GetTempPath(), "gwrc_" + Guid.NewGuid().ToString("N"), "s.json"));
            var h = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ReleaseJson("v9.9.9")) });
            var o = await ReleaseCheckService.CheckAsync(store, ReleaseVersion.ParseOrNull("6.6.0")!, h);
            Assert.True(o.ShouldNotify);
            Assert.False(o.CanInstallInApp);   // click opens the release page instead of the updater
        }

        [Fact]
        public void Sha256VerifyMatchAndMismatch()
        {
            var f = Path.GetTempFileName();
            File.WriteAllBytes(f, Encoding.ASCII.GetBytes("hello"));
            var good = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes("hello"))).ToLowerInvariant();
            Assert.True(SuiteInstallerService.VerifySha256(f, good));
            Assert.True(SuiteInstallerService.VerifySha256(f, good.ToUpperInvariant()));
            Assert.False(SuiteInstallerService.VerifySha256(f, new string('0', 64)));
            Assert.False(SuiteInstallerService.VerifySha256(f, "abc"));
            File.Delete(f);
        }

        [Fact]
        public void ChecksumFileParsing()
        {
            var h = new string('a', 64);
            Assert.Equal(h, SuiteInstallerService.ParseChecksumFile(h + "  Setup.exe\n"));
            Assert.Equal(h, SuiteInstallerService.ParseChecksumFile("SHA256 (Setup.exe) = " + h.ToUpperInvariant()));
            Assert.Null(SuiteInstallerService.ParseChecksumFile("deadbeef"));
            Assert.Null(SuiteInstallerService.ParseChecksumFile(new string('a', 65)));
            Assert.Null(SuiteInstallerService.ParseChecksumFile(null));
        }

        private static (SuiteApp App, ReleaseData Rel, byte[] Bytes) Fixture(string? sha = null)
        {
            var bytes = Encoding.ASCII.GetBytes("installer-bytes");
            var real = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            var app = new SuiteApp("kombos", "Kombos", "Kombos", @"^KombosSetup-.*\.exe$", null, "Kombos", Array.Empty<string>(),
                new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>());
            var json = ReleaseJson("v1.0.0", sha ?? real, assetUrl: $"https://github.com/{Owner}/Kombos/releases/download/v1.0.0/KombosSetup-1.0.0.exe", assetName: "KombosSetup-1.0.0.exe");
            json = json.Replace("\"size\":5", "\"size\":" + bytes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return (app, GitHubReleaseClient.Parse(json, Owner, "Kombos")!, bytes);
        }

        [Fact]
        public async Task DownloadWithMatchingHashSucceedsAndMismatchDeletesFile()
        {
            var dir = Path.Combine(Path.GetTempPath(), "gwdl_" + Guid.NewGuid().ToString("N"));
            var (app, rel, bytes) = Fixture();
            var h = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
            var item = await SuiteInstallerService.ResolveAsync(app, rel, h);
            Assert.NotNull(item);
            var path = await SuiteInstallerService.DownloadAsync(item!, dir, h);
            Assert.True(File.Exists(path));
            Assert.Empty(Directory.GetFiles(dir, "*.part"));

            var (app2, rel2, _) = Fixture(sha: new string('f', 64));
            var item2 = await SuiteInstallerService.ResolveAsync(app2, rel2, h);
            var dir2 = Path.Combine(Path.GetTempPath(), "gwdl_" + Guid.NewGuid().ToString("N"));
            await Assert.ThrowsAsync<InvalidDataException>(() => SuiteInstallerService.DownloadAsync(item2!, dir2, h));
            Assert.Empty(Directory.GetFiles(dir2));   // neither the final file nor .part survives
        }

        [Fact]
        public async Task NoHashMeansNoDownload_AndChecksumAssetIsUsed()
        {
            var bytes = Encoding.ASCII.GetBytes("abc");
            var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            var app = new SuiteApp("p", "P", "P", @"^P-Setup\.exe$", "P-Setup.exe.sha256", "P", Array.Empty<string>(), new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>());
            string Rel(bool withSum) => $$"""{"tag_name":"v1.0.0","assets":[{"name":"P-Setup.exe","size":3,"browser_download_url":"https://github.com/{{Owner}}/P/releases/download/v1.0.0/P-Setup.exe"}{{(withSum ? $",{{\"name\":\"P-Setup.exe.sha256\",\"size\":70,\"browser_download_url\":\"https://github.com/{Owner}/P/releases/download/v1.0.0/P-Setup.exe.sha256\"}}" : "")}}]}""";
            var h = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(hash + "  P-Setup.exe") });
            Assert.Null(await SuiteInstallerService.ResolveAsync(app, GitHubReleaseClient.Parse(Rel(false), Owner, "P")!, h));
            var item = await SuiteInstallerService.ResolveAsync(app, GitHubReleaseClient.Parse(Rel(true), Owner, "P")!, h);
            Assert.Equal(hash, item!.ExpectedSha256);
        }

        [Fact]
        public async Task DownloadRefusesUntrustedUrlAndBadFileName()
        {
            var item = new VerifiedInstaller(new ReleaseAsset("x.exe", "https://evil.com/x.exe", 1, null), new string('a', 64));
            await Assert.ThrowsAsync<InvalidOperationException>(() => SuiteInstallerService.DownloadAsync(item, Path.GetTempPath(), new FakeHandler(_ => new HttpResponseMessage())));
            var bad = new VerifiedInstaller(new ReleaseAsset("..\\x.exe", "https://github.com/o/r/releases/download/v1/x.exe", 1, null), new string('a', 64));
            await Assert.ThrowsAsync<InvalidOperationException>(() => SuiteInstallerService.DownloadAsync(bad, Path.GetTempPath(), new FakeHandler(_ => new HttpResponseMessage())));
        }

        [Fact]
        public async Task SuiteTextRejectsRedirectBeforeConnectingAndBoundsUnknownLengthBody()
        {
            int calls = 0;
            var redirect = new FakeHandler(_ =>
            {
                calls++;
                var resp = new HttpResponseMessage(HttpStatusCode.Redirect);
                resp.Headers.Location = new Uri("https://evil.example/redirect");
                return resp;
            });
            Assert.Null(await SuiteCatalogService.FetchSmallTextAsync("https://github.com/gs-applabs/GearWin/releases/download/v1/test.sha256", redirect));
            Assert.Equal(1, calls);
            var oversized = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new MemoryStream(new byte[4097]))
            });
            Assert.Null(await SuiteCatalogService.FetchSmallTextAsync("https://github.com/gs-applabs/GearWin/releases/download/v1/test.sha256", oversized));
            Assert.Null(SuiteInstallerService.ParseChecksumFile(new string('a', 64) + "\n" + new string('b', 64)));
        }

        [Fact]
        public async Task SuiteDownloadPreservesExistingPartFile()
        {
            var dir = Path.Combine(Path.GetTempPath(), "gw_part_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var (app, rel, bytes) = Fixture();
                var old = Path.Combine(dir, rel.Assets.Single().Name + ".part");
                File.WriteAllText(old, "existing");
                var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
                var item = await SuiteInstallerService.ResolveAsync(app, rel, handler);
                Assert.NotNull(item);
                Assert.True(File.Exists(await SuiteInstallerService.DownloadAsync(item!, dir, handler)));
                Assert.Equal("existing", File.ReadAllText(old));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Theory]
        [InlineData("https://github.com/gs-applabs/Kombos/releases/download/v2.0.0/KombosSetup-1.0.0.exe")]
        [InlineData("https://github.com/gs-applabs/Kombos/releases/download/v1.0.0/Other.exe")]
        [InlineData("https://github.com/gs-applabs/Kombos/releases/download/v1.0.0/KombosSetup-1.0.0.exe?download=1")]
        public void ReleaseAssetMustMatchExactTagAndName(string url)
        {
            var json = ReleaseJson("v1.0.0", new string('a',64), assetUrl: url, assetName: "KombosSetup-1.0.0.exe");
            Assert.Empty(GitHubReleaseClient.Parse(json, Owner, "Kombos")!.Assets);
        }

        [Fact]
        public void MultipleMatchingInstallersFailClosed()
        {
            var (app, release, _) = Fixture();
            var first = release.Assets.Single();
            var second = first with { Name = "KombosSetup-2.0.0.exe",
                Url = first.Url.Replace("KombosSetup-1.0.0.exe", "KombosSetup-2.0.0.exe") };
            Assert.Null(SuiteInstallerService.PickInstaller(app, release with { Assets = new[] { first, second } }));
            Assert.Null(SuiteInstallerService.PickInstaller(app, release with { Assets = new[] { second } }));
            Assert.Null(SuiteInstallerService.PickInstaller(app, release with { Assets = new[] { first, first } }));
            Assert.Null(SuiteInstallerService.PickInstaller(app, release with { Assets = new[] { first with { Size = 0 } } }));
        }

        [Theory]
        [InlineData("  Setup.exe", true)]
        [InlineData(" *Setup.exe", true)]
        [InlineData("", true)]
        [InlineData("  Other.exe", false)]
        [InlineData("  Setup.exe\ncomment", false)]
        public void SidecarDigestMustNameTheInstaller(string suffix, bool accepted)
        {
            var hash = new string('a', 64);
            Assert.Equal(accepted ? hash : null, SuiteInstallerService.ParseInstallerChecksum(hash + suffix, "Setup.exe"));
            Assert.Equal(hash, SuiteInstallerService.ParseInstallerChecksum("SHA256 (Setup.exe) = " + hash, "Setup.exe"));
        }

        private sealed class UnknownLengthStream : MemoryStream
        {
            public UnknownLengthStream(byte[] bytes) : base(bytes) { }
            public override bool CanSeek => false;
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(1)]
        public async Task EvenMatchingHashCannotPublishWrongLength(int delta)
        {
            var (app, release, bytes) = Fixture();
            var asset = release.Assets.Single() with { Size = bytes.Length + delta };
            var item = new VerifiedInstaller(asset, asset.Sha256!);
            var dir = Path.Combine(Path.GetTempPath(), "gw-size-" + Guid.NewGuid().ToString("N"));
            try
            {
                // Both known Content-Length and streamed bodies are rejected.
                foreach (bool streaming in new[] { false, true })
                {
                    var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = streaming ? new StreamContent(new UnknownLengthStream(bytes)) : new ByteArrayContent(bytes)
                    });
                    await Assert.ThrowsAsync<InvalidDataException>(() => SuiteInstallerService.DownloadAsync(item, dir, handler));
                    Assert.Empty(Directory.GetFiles(dir));
                }
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        [Theory]
        [InlineData("GearWin-Setup-7.5.0.exe", true)]
        [InlineData("ViVeTool.exe", true)]
        [InlineData("CON.exe", false)]
        [InlineData("COM1.exe", false)]
        [InlineData("LPT².dll", false)]
        [InlineData("NUL .exe", false)]
        [InlineData("file.exe.", false)]
        [InlineData("file.exe ", false)]
        public void WindowsDeviceAliasesAndNormalizedNamesAreNotInstallable(string name, bool expected) =>
            Assert.Equal(expected, SuiteInstallerService.IsPlainFileName(name));

        [Fact]
        public async Task CancelledAndOfflineTransferDoNotPublishExecutable()
        {
            var (_, release, _) = Fixture();
            var asset = release.Assets.Single();
            var item = new VerifiedInstaller(asset, asset.Sha256!);
            var dir = Path.Combine(Path.GetTempPath(), "gw-offline-" + Guid.NewGuid().ToString("N"));
            try
            {
                using var cts = new CancellationTokenSource();
                cts.Cancel();
                var handler = new FakeHandler(_ => throw new HttpRequestException("offline"));
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SuiteInstallerService.DownloadAsync(item, dir, handler, ct: cts.Token));
                Assert.Empty(handler.Requests);
                await Assert.ThrowsAsync<HttpRequestException>(() => SuiteInstallerService.DownloadAsync(item, dir, handler));
                Assert.Empty(Directory.GetFiles(dir));
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        // Frozen public metadata only, not a network or install acceptance test.
        [Theory]
        [InlineData("opsis", "v3.0.1.3645", "OpsisSetup.exe", 133054326L, "4058f3b1c2b7b051f465ee964a90a3c8012bcbb906b03b14b8538cf12080375b")]
        [InlineData("newscrawler", "v0.31.0", "OpsisNewsCrawler-Setup.exe", 13527888L, "4718cb73af484d9728e9dfe63a2d240fa1745858cad998c85fdcf660d3cf71e3")]
        [InlineData("chronikologio", "v1.2.1", "ChronikologioSetup.exe", 416112442L, "5eb58e0e668388b20cf31b7776dd55410583c207df3126b86c0001ebdc52f178")]
        [InlineData("gearwin", "v7.1.0.2", "GearWin-Setup-7.1.0.2.exe", 101403953L, "56119d1091e9d5fc43cf5615dda2c717fc23ed7ce16972e8ac0988b9e4cb007a")]
        [InlineData("gearwin", "v7.1.0.3", "GearWin-Setup-7.1.0.3.exe", 101424041L, "f09ff8f76340619db5b0c51ea38639c1c0f9932106bc4ad79af9cd7dfc272a1b")]
        [InlineData("chronikologio", "v2.0.0", "ChronikologioSetup.exe", 226745720L, "21df61f7e16f0e27e1576b36d2da36116171c944a8ee4d3f2dc0ae7a56ab90c6")]
        [InlineData("kombos", "v4.9.9", "KombosSetup-4.9.9.exe", 3304703L, "2fac2d8132c5115a6475d5ce2fde598142a57cf6f2380113505ec75b1009f39c")]
        [InlineData("mediasuite", "v2.4.2", "OpsisMediaSuite-Setup-2.4.2.exe", 83905997L, "2e82a1b3bcf5bdc2e80c88bff29b691fda03a6d2f288ba1cde3bc419cbe5ad6c")]
        public async Task PublishedSuiteAssetContractsResolveThroughExistingCatalogue(
            string id, string tag, string name, long size, string digest)
        {
            var app = SuiteCatalogService.LoadEmbedded().Apps.Single(a => a.Id == id);
            var assetUrl = $"https://github.com/{Owner}/{app.Repo}/releases/download/{tag}/{name}";
            var json = ReleaseJson(tag, digest, assetUrl: assetUrl, assetName: name)
                .Replace("\"size\":5", "\"size\":" + size.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var release = GitHubReleaseClient.Parse(json, Owner, app.Repo)!;
            var noNetwork = new FakeHandler(_ => throw new InvalidOperationException("Digest requires no sidecar request"));
            var item = await SuiteInstallerService.ResolveAsync(app, release, noNetwork);
            Assert.NotNull(item);
            Assert.Equal(name, item!.Asset.Name);
            Assert.Equal(size, item.Asset.Size);
            Assert.Equal(digest, item.ExpectedSha256);
            Assert.Empty(noNetwork.Requests);
        }
    }
}
