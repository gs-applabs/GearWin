using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    public sealed record SelfUpdateInfo(Version Version, string Tag, string Notes, string ReleaseUrl, string AssetName, string AssetUrl, long Size, string? Sha256);

    // Ενημέρωση της ίδιας της εφαρμογής από τα GitHub Releases (ρητό αίτημα χρήστη: κουμπί ενημέρωσης από το GitHub, στις Ρυθμίσεις).
    // ΑΣΦΑΛΕΙΑ (η εφαρμογή τρέχει ως Administrator και θα εκτελέσει το αρχείο που κατεβάζει):
    //  - μόνο HTTPS και μόνο URL της μορφής https://github.com/<owner>/<repo>/releases/download/... (άλλος host/path απορρίπτεται)·
    //  - το installer πρέπει να έχει SHA-256 digest στο GitHub API και το κατεβασμένο αρχείο πρέπει να ταιριάζει ΑΚΡΙΒΩΣ - αλλιώς
    //    διαγράφεται και δεν εκτελείται ποτέ (χωρίς digest ανοίγει μόνο η σελίδα της έκδοσης στον browser)·
    //  - το αρχείο κατεβαίνει στο %ProgramData%\GearWin\Update (ACL μόνο-admin εγγραφής, βλ. SecureStorage) ώστε να μην μπορεί να
    //    αντικατασταθεί από μη-elevated κώδικα ανάμεσα στον έλεγχο και την εκτέλεση·
    //  - πάντα με ρητή επιβεβαίωση του χρήστη (βλ. AppearanceSettingsWindow).
    public static class SelfUpdateService
    {
        public const string Owner = SuiteCatalogService.Owner;
        public const string Repo = "GearWin";
        private static readonly Regex InstallerName = new(@"\AGearWin-Setup-\d+\.\d+\.\d+(\.\d+)?\.exe\z", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static Version Current { get; } = ReadCurrent();

        // AssemblyVersion intentionally has no prerelease suffix. Use the same
        // semantic comparison as release notifications and suite version checks.
        public static ReleaseVersion CurrentReleaseVersion { get; } =
            ReleaseVersion.ParseOrNull(typeof(SelfUpdateService).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion)
            ?? ReleaseVersion.FromVersion(Current);

        internal static bool IsPublishedUpdateNewer(string? tag, ReleaseVersion current) =>
            TryParseTag(tag, out _) && ReleaseVersion.TryParse(tag, out var candidate) && candidate > current;

        private static Version ReadCurrent()
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v ?? new Version(0, 0, 0);
        }

        public static bool TryParseTag(string? tag, out Version version)
        {
            version = new Version(0, 0, 0);
            if (string.IsNullOrWhiteSpace(tag)) return false;
            var t = tag.Trim().TrimStart('v', 'V');
            if (!Version.TryParse(t, out var v) || v.Build < 0) return false;
            version = v;
            return true;
        }

        public static bool IsNewer(Version candidate, Version current) => candidate > current;

        public static bool IsTrustedDownloadUrl(string? url) =>
            GitHubReleaseClient.IsRepoDownloadUrl(url, Owner, Repo);

        internal static bool MatchesAsset(string tag, string name, string url)
        {
            if (!TryParseTag(tag, out var version) || !InstallerName.IsMatch(name) ||
                !IsTrustedDownloadUrl(url)) return false;
            var assetVersion = name["GearWin-Setup-".Length..^4];
            if (!Version.TryParse(assetVersion, out var parsed) ||
                parsed != version) return false;
            return GitHubReleaseClient.IsExactAssetUrl(url, Owner, Repo, tag, name);
        }

        public static string? ParseDigest(string? digest)
        {
            if (string.IsNullOrWhiteSpace(digest) || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) return null;
            var hex = digest[7..].Trim().ToLowerInvariant();
            return Regex.IsMatch(hex, "^[0-9a-f]{64}$") ? hex : null;
        }

        // Καθαρή συνάρτηση (δοκιμάζεται χωρίς δίκτυο): JSON του releases/latest -> πληροφορίες ή null αν δεν υπάρχει έγκυρο installer.
        public static SelfUpdateInfo? ParseRelease(string json)
        {
            var release = GitHubReleaseClient.Parse(json, Owner, Repo);
            return release == null ? null : SelectRelease(release);
        }

        internal static SelfUpdateInfo? SelectRelease(ReleaseData release)
        {
            if (!TryParseTag(release.Tag, out var version)) return null;
            var candidates = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(release.Assets,
                asset => MatchesAsset(release.Tag, asset.Name, asset.Url)));
            if (candidates.Length != 1 || !SuiteInstallerService.ValidInstallerSize(candidates[0].Size)) return null;
            var a = candidates[0];
            return new SelfUpdateInfo(version, release.Tag, release.Notes, release.PageUrl,
                a.Name, a.Url, a.Size, a.Sha256);
        }

        public static async Task<(SelfUpdateInfo? Info, string? Error)> CheckAsync(CancellationToken ct = default)
        {
            var (info, key) = await CheckWithStatusAsync(ct);
            return (info, key == null ? null : LanguageService.T(key));
        }

        internal static async Task<(SelfUpdateInfo? Info, string? ErrorKey)> CheckWithStatusAsync(CancellationToken ct = default)
        {
            var result = await GitHubReleaseClient.GetLatestAsync(Owner, Repo, ct: ct);
            ct.ThrowIfCancellationRequested();
            if (result.Status != ReleaseFetchStatus.Ok || result.Release == null)
                return (null, "Upd_MetaUnavailable");
            var info = SelectRelease(result.Release);
            if (info == null) return (null, "Upd_NoInstaller");
            return IsPublishedUpdateNewer(info.Tag, CurrentReleaseVersion) ? (info, null) : (null, null);
        }

        public static string UpdateDir => Path.Combine(SecureStorage.RootDir, "Update");

        // Κατεβάζει στον προστατευμένο φάκελο και επιστρέφει τη διαδρομή ΜΟΝΟ αν το SHA-256 ταιριάζει. Εξαίρεση σε κάθε άλλη περίπτωση.
        public static async Task<string> DownloadAsync(SelfUpdateInfo info, IProgress<double>? progress = null, CancellationToken ct = default)
        {
            if (!CanDownload(info)) throw new InvalidOperationException("untrusted-update");
            using var lease = await GearWinCore.EnterAsync(CoreWork.SoftwareChange, ct: ct).ConfigureAwait(false);
            // Revalidate after queue admission, not merely when the settings
            // page was opened. Revoked/replaced assets are not downloaded.
            await RevalidateConfirmedAsync(info, ct).ConfigureAwait(false);
            SecureStorage.SecureDirectory(UpdateDir);
            var dir = Path.Combine(UpdateDir, "release-" + Guid.NewGuid().ToString("N"));
            SecureStorage.SecureDirectory(dir);
            var asset = new ReleaseAsset(info.AssetName, info.AssetUrl, info.Size, info.Sha256);
            try
            {
                return await SuiteInstallerService.DownloadAsync(new VerifiedInstaller(asset, info.Sha256!), dir,
                    progress: progress, ct: ct).ConfigureAwait(false);
            }
            catch
            {
                // Remove only this attempt's empty protected staging directory.
                // Never recursively delete an unknown or successfully staged file.
                try { Directory.Delete(dir, recursive: false); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }
        }

        internal static async Task RevalidateConfirmedAsync(SelfUpdateInfo confirmed, CancellationToken ct,
            HttpMessageHandler? handler = null)
        {
            var fetch = await GitHubReleaseClient.GetLatestAsync(Owner, Repo, handler: handler, ct: ct).ConfigureAwait(false);
            var fresh = fetch.Status == ReleaseFetchStatus.Ok && fetch.Release != null ? SelectRelease(fetch.Release) : null;
            if (fresh == null || !CanDownload(fresh) || !SameConfirmedUpdate(confirmed, fresh))
                throw new InvalidOperationException("Confirmed update changed or is no longer available; check again.");
        }

        // A release can be revoked while a large installer is downloading.
        // Reuse the same official release check after verified staging, before
        // asking the application to stop. Launch still checks the locked file.
        internal static async Task RevalidateBeforeLaunchAsync(SelfUpdateInfo confirmed, CancellationToken ct,
            HttpMessageHandler? handler = null)
        {
            ct.ThrowIfCancellationRequested();
            if (!CanDownload(confirmed)) throw new InvalidOperationException("untrusted-update");
            await RevalidateConfirmedAsync(confirmed, ct, handler).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
        }

        internal static bool SameConfirmedUpdate(SelfUpdateInfo expected, SelfUpdateInfo actual) =>
            expected.Version == actual.Version && string.Equals(expected.Tag, actual.Tag, StringComparison.Ordinal) &&
            expected.Sha256 != null && actual.Sha256 != null &&
            SuiteInstallerService.SameConfirmedInstaller(
                new VerifiedInstaller(new ReleaseAsset(expected.AssetName, expected.AssetUrl, expected.Size, expected.Sha256), expected.Sha256),
                new VerifiedInstaller(new ReleaseAsset(actual.AssetName, actual.AssetUrl, actual.Size, actual.Sha256), actual.Sha256));

        internal static bool CanDownload(SelfUpdateInfo info) =>
            info.Sha256 != null && info.Sha256.Length == 64 &&
            System.Linq.Enumerable.All(info.Sha256, Uri.IsHexDigit) &&
            MatchesAsset(info.Tag, info.AssetName, info.AssetUrl) &&
            TryParseTag(info.Tag, out var version) && version == info.Version &&
            IsPublishedUpdateNewer(info.Tag, CurrentReleaseVersion) &&
            SuiteInstallerService.ValidInstallerSize(info.Size);

        // 6.9.7: ο installer ξεκινά ΑΠΕΥΘΕΙΑΣ (όχι κρυφό PowerShell με -ExecutionPolicy Bypass). Ο installer κλείνει μόνος του την εφαρμογή που τρέχει
        // (σιωπηλή εγκατάσταση: InitializeSetup + /CLOSEAPPLICATIONS) και, με /RELAUNCH=1, την ξανανοίγει όταν τελειώσει. Μετά το κάλεσμα η εφαρμογή πρέπει να τερματίσει.
        public static void LaunchInstallerAfterExit(string installerPath, SelfUpdateInfo info)
        {
            if (!CanDownload(info) ||
                !string.Equals(Path.GetFileName(installerPath), info.AssetName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("untrusted-installer");
            LaunchVerifiedInstaller(installerPath, info.Sha256!, info.Size);
        }

        // Test harness uses a locally built fixture, not a published release.
        // Keep the identical ACL/hash/process-launch boundary; the only bypass
        // is the published version comparison, for disposable CI machines.
        internal static void LaunchCiFixture(string installerPath, string expectedHash)
        {
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
                !AdminService.IsElevated || !InstallerName.IsMatch(Path.GetFileName(installerPath)) ||
                expectedHash.Length != 64 || !System.Linq.Enumerable.All(expectedHash, Uri.IsHexDigit))
                throw new InvalidOperationException("invalid-ci-fixture");
            LaunchVerifiedInstaller(installerPath, expectedHash);
        }

        private static void LaunchVerifiedInstaller(string installerPath, string expectedHash, long? expectedBytes = null)
        {
            if (!MaintenancePaths.IsWithin(UpdateDir, installerPath) ||
                !SecureStorage.IsDirectoryAdminOnlyWritable(UpdateDir) ||
                !SecureStorage.IsProtectedExecutable(installerPath))
                throw new InvalidOperationException("untrusted-installer");
            var log = Path.Combine(UpdateDir, "last-update.log");
            if (File.Exists(log) && !SecureStorage.IsProtectedFile(log))
                throw new IOException("untrusted-update-log");
            using var file = new FileStream(installerPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            SuiteInstallerService.VerifyInstallerIdentity(file, expectedBytes ?? file.Length, expectedHash);
            var psi = new ProcessStartInfo(installerPath) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(installerPath)! };
            foreach (var arg in new[] { "/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/CLOSEAPPLICATIONS", "/RELAUNCH=1", "/LOG=" + log })
                psi.ArgumentList.Add(arg);
            using var process = Process.Start(psi) ?? throw new IOException("installer-not-started");
        }
    }
}
