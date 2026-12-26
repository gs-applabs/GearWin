using System;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests
{
    public class SelfUpdateTests
    {
        private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

        private static string Release(string tag = "v6.5.0", string asset = "GearWin-Setup-6.5.0.exe",
            string? url = null, string digest = "sha256:" + Hash, bool prerelease = false)
        {
            var downloadUrl = url ?? "https://github.com/gs-applabs/GearWin/releases/download/" + tag + "/" + asset;
            return "{\"tag_name\":\"" + tag + "\",\"draft\":false,\"prerelease\":" + prerelease.ToString().ToLowerInvariant()
                + ",\"body\":\"notes\",\"html_url\":\"https://github.com/gs-applabs/GearWin/releases/tag/" + tag + "\","
                + "\"assets\":[{\"name\":\"" + asset + "\",\"size\":1234,\"digest\":\"" + digest + "\",\"browser_download_url\":\"" + downloadUrl + "\"}]}";
        }

        [Theory]
        [InlineData(false, true)]
        [InlineData(true, true)]
        [InlineData(false, false)]
        [InlineData(true, false)]
        public void ReleaseNotificationUsesExactlyOneSelectedChannel(bool useWindows, bool accepted)
        {
            int custom = 0, windows = 0;
            bool result = ReleaseCheckService.TryPresentNotification(useWindows,
                () => { custom++; return accepted; },
                () => { windows++; return accepted; });
            Assert.Equal(accepted, result);
            Assert.Equal(useWindows ? 0 : 1, custom);
            Assert.Equal(useWindows ? 1 : 0, windows);
        }

        [Fact]
        public void ReleaseNotificationDefaultsToCustomWindowAndPersistsWindowsChoice()
        {
            var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{}")!;
            Assert.False(settings.SelfUpdateUseWindowsNotification);
            settings.SelfUpdateUseWindowsNotification = true;
            Assert.True(System.Text.Json.JsonSerializer.Deserialize<AppSettings>(
                System.Text.Json.JsonSerializer.Serialize(settings))!.SelfUpdateUseWindowsNotification);
            Assert.All(LanguageService.AllTranslations.Values,
                dictionary => Assert.False(string.IsNullOrWhiteSpace(dictionary["Appr_UpdateNotifications"])));
        }

        [Fact]
        public void ParsesAValidRelease()
        {
            var info = SelfUpdateService.ParseRelease(Release())!;
            Assert.Equal(new Version(6, 5, 0), info.Version);
            Assert.Equal("GearWin-Setup-6.5.0.exe", info.AssetName);
            Assert.Equal(Hash, info.Sha256);
        }

        [Theory]
        [InlineData("https://evil.example.com/GearWin-Setup-6.5.0.exe")]
        [InlineData("http://github.com/gs-applabs/GearWin/releases/download/v6.5.0/GearWin-Setup-6.5.0.exe")]
        [InlineData("https://github.com/someone-else/GearWin/releases/download/v6.5.0/GearWin-Setup-6.5.0.exe")]
        [InlineData("https://user@github.com/gs-applabs/GearWin/releases/download/v6.5.0/GearWin-Setup-6.5.0.exe")]
        public void RejectsUntrustedDownloadUrls(string url) => Assert.Null(SelfUpdateService.ParseRelease(Release(url: url)));

        [Theory]
        [InlineData("GearWin-Setup-6.5.0.zip")]
        [InlineData("malware.exe")]
        [InlineData("GearWin-Setup-latest.exe")]
        public void RejectsUnexpectedAssetNames(string name) => Assert.Null(SelfUpdateService.ParseRelease(Release(asset: name)));

        [Fact]
        public void IgnoresPrereleasesAndMissingOrMalformedDigest()
        {
            Assert.Null(SelfUpdateService.ParseRelease(Release(prerelease: true)));
            Assert.Null(SelfUpdateService.ParseRelease(Release(digest: "sha256:zz"))!.Sha256);
            Assert.Null(SelfUpdateService.ParseRelease(Release(digest: ""))!.Sha256);
        }

        [Theory]
        [InlineData("v6.4.1", "6.4.0", true)]
        [InlineData("v6.4.0", "6.4.0", false)]
        [InlineData("6.10.0", "6.9.9", true)]
        [InlineData("v6.3.9", "6.4.0", false)]
        public void ComparesVersionsNumerically(string tag, string current, bool newer)
        {
            Assert.True(SelfUpdateService.TryParseTag(tag, out var v));
            Assert.Equal(newer, SelfUpdateService.IsNewer(v, Version.Parse(current)));
        }

        [Theory]
        [InlineData("nightly")]
        [InlineData("v6")]
        [InlineData("")]
        public void RejectsNonVersionTags(string tag) => Assert.False(SelfUpdateService.TryParseTag(tag, out _));

        [Theory]
        [InlineData("GearWin-Setup-6.5.1.exe", "https://github.com/gs-applabs/GearWin/releases/download/v6.5.0/GearWin-Setup-6.5.1.exe")]
        [InlineData("GearWin-Setup-6.5.0.exe", "https://github.com/gs-applabs/GearWin/releases/download/v6.5.1/GearWin-Setup-6.5.0.exe")]
        [InlineData("GearWin-Setup-6.5.0.exe", "https://github.com/gs-applabs/GearWin/releases/download/v6.5.0/other.exe")]
        [InlineData("GearWin-Setup-6.5.0.exe", "https://github.com/gs-applabs/GearWin/releases/download/v6.5.0/GearWin-Setup-6.5.0.exe?foo=bar")]
        public void RejectsMismatchedReleaseIdentity(string name, string url) =>
            Assert.Null(SelfUpdateService.ParseRelease(Release(asset: name, url: url)));

        [Theory]
        [InlineData("v99.1.2.3", "GearWin-Setup-99.1.2.3.exe", true)]
        [InlineData("v99.1.2.3", "GearWin-Setup-99.1.2.4.exe", false)]
        [InlineData("v99.1.2.3", "GearWin-Setup-99.1.2.exe", false)]
        [InlineData("v99.1.2", "GearWin-Setup-99.1.2.3.exe", false)]
        public void FourComponentReleaseCannotSelectDifferentInstallerBuild(string tag, string asset, bool accepted)
        {
            var result = SelfUpdateService.ParseRelease(Release(tag: tag, asset: asset));
            Assert.Equal(accepted, result != null);
            if (accepted) Assert.Equal(new Version(99, 1, 2, 3), result!.Version);
        }

        [Fact]
        public void LaunchBoundaryRequiresExactLengthAndDigestOnTheSameHandle()
        {
            var bytes = new byte[] { 1, 2, 3, 4 };
            var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
            using var stream = new System.IO.MemoryStream(bytes);
            SuiteInstallerService.VerifyInstallerIdentity(stream, bytes.Length, digest);
            Assert.Equal((long)bytes.Length, stream.Position);
            Assert.Throws<System.IO.InvalidDataException>(() =>
                SuiteInstallerService.VerifyInstallerIdentity(stream, bytes.Length + 1, digest));
            Assert.Throws<System.IO.InvalidDataException>(() =>
                SuiteInstallerService.VerifyInstallerIdentity(stream, bytes.Length, new string('0', 64)));
            Assert.Throws<System.IO.InvalidDataException>(() =>
                SuiteInstallerService.VerifyInstallerIdentity(stream, bytes.Length, "invalid"));
        }

        [Fact]
        public void ConfirmedSelfUpdateBindsExactAssetIdentity()
        {
            var info = SelfUpdateService.ParseRelease(Release(tag: "v99.0.0", asset: "GearWin-Setup-99.0.0.exe"))!;
            Assert.True(SelfUpdateService.SameConfirmedUpdate(info, info with { Notes = "new notes" }));
            Assert.False(SelfUpdateService.SameConfirmedUpdate(info, info with { Size = info.Size + 1 }));
            Assert.False(SelfUpdateService.SameConfirmedUpdate(info, info with { Sha256 = new string('a', 64) }));
            Assert.False(SelfUpdateService.SameConfirmedUpdate(info, info with { AssetUrl = info.AssetUrl + "?changed" }));
            Assert.False(SelfUpdateService.SameConfirmedUpdate(info, info with { Tag = "v99.0.1" }));
        }

        [Fact]
        public async System.Threading.Tasks.Task RevokedSelfUpdateCannotProceedAfterConfirmation()
        {
            var info = SelfUpdateService.ParseRelease(Release(tag: "v99.0.0", asset: "GearWin-Setup-99.0.0.exe"))!;
            var handler = new FakeHandler(_ => new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                SelfUpdateService.RevalidateConfirmedAsync(info, System.Threading.CancellationToken.None, handler));
        }

        [Fact]
        public async System.Threading.Tasks.Task FinalAdmissionRejectsRevokedOrReplacedAsset()
        {
            var json = Release(tag: "v99.0.0", asset: "GearWin-Setup-99.0.0.exe");
            var info = SelfUpdateService.ParseRelease(json)!;
            var ct = System.Threading.CancellationToken.None;
            var revoked = new FakeHandler(_ => new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
            await Assert.ThrowsAsync<InvalidOperationException>(() => SelfUpdateService.RevalidateBeforeLaunchAsync(info, ct, revoked));
            var changed = new FakeHandler(_ => new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new System.Net.Http.StringContent(json.Replace(Hash, new string('a', 64)))
            });
            await Assert.ThrowsAsync<InvalidOperationException>(() => SelfUpdateService.RevalidateBeforeLaunchAsync(info, ct, changed));
        }

        [Fact]
        public async System.Threading.Tasks.Task FinalAdmissionHonorsCancellationBeforeNetwork()
        {
            var info = SelfUpdateService.ParseRelease(Release(tag: "v99.0.0", asset: "GearWin-Setup-99.0.0.exe"))!;
            var handler = new FakeHandler(_ => throw new InvalidOperationException("Unexpected network access"));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SelfUpdateService.RevalidateBeforeLaunchAsync(info, new System.Threading.CancellationToken(true), handler));
        }

        [Fact]
        public void DownloadRequiresNewerReleaseAndValidDigest()
        {
            var valid = SelfUpdateService.ParseRelease(Release(tag: "v99.0.0", asset: "GearWin-Setup-99.0.0.exe"))!;
            Assert.True(SelfUpdateService.CanDownload(valid));
            Assert.False(SelfUpdateService.CanDownload(valid with { Sha256 = new string('z', 64) }));
            Assert.False(SelfUpdateService.CanDownload(valid with { AssetName = "../other.exe" }));
            Assert.False(SelfUpdateService.CanDownload(valid with { Size = long.MaxValue }));
            Assert.False(SelfUpdateService.CanDownload(valid with { Size = 0 }));
            Assert.False(SelfUpdateService.CanDownload(valid with { Size = -1 }));
            Assert.False(SelfUpdateService.CanDownload(SelfUpdateService.ParseRelease(Release())!));
        }
    }
}
