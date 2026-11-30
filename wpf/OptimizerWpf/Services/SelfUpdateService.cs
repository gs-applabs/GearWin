using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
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
            return v == null ? new Version(0, 0, 0) : new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }

        public static bool TryParseTag(string? tag, out Version version)
        {
            version = new Version(0, 0, 0);
            if (string.IsNullOrWhiteSpace(tag)) return false;
            var t = tag.Trim().TrimStart('v', 'V');
            if (!Version.TryParse(t, out var v) || v.Build < 0) return false;
            version = new Version(v.Major, v.Minor, v.Build);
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
                new Version(parsed.Major, parsed.Minor, parsed.Build) != version) return false;
            var uri = new Uri(url);
            string suffix = "/releases/download/" + Uri.EscapeDataString(tag) + "/" + Uri.EscapeDataString(name);
            return uri.AbsolutePath.EndsWith(suffix, StringComparison.Ordinal) &&
                string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);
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
            if (release == null || !TryParseTag(release.Tag, out var version)) return null;
            var candidates = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(release.Assets,
                asset => MatchesAsset(release.Tag, asset.Name, asset.Url) && asset.Size >= 0 &&
                    asset.Size <= 600L * 1024 * 1024));
            if (candidates.Length != 1) return null;
            var a = candidates[0];
            return new SelfUpdateInfo(version, release.Tag, release.Notes, release.PageUrl,
                a.Name, a.Url, a.Size, a.Sha256);
        }

        public static async Task<(SelfUpdateInfo? Info, string? Error)> CheckAsync(CancellationToken ct = default)
        {
            var result = await GitHubReleaseClient.GetLatestAsync(Owner, Repo, ct: ct);
            ct.ThrowIfCancellationRequested();
            if (result.Status != ReleaseFetchStatus.Ok || result.Release == null)
                return (null, "Release metadata unavailable");
            var info = ParseRelease(result.Release.Json);
            if (info == null) return (null, "No unique matching release installer");
            return IsPublishedUpdateNewer(info.Tag, CurrentReleaseVersion) ? (info, null) : (null, null);
        }

        public static string UpdateDir => Path.Combine(SecureStorage.RootDir, "Update");

        // Κατεβάζει στον προστατευμένο φάκελο και επιστρέφει τη διαδρομή ΜΟΝΟ αν το SHA-256 ταιριάζει. Εξαίρεση σε κάθε άλλη περίπτωση.
        public static async Task<string> DownloadAsync(SelfUpdateInfo info, IProgress<double>? progress = null, CancellationToken ct = default)
        {
            if (!CanDownload(info)) throw new InvalidOperationException("untrusted-update");
            using var lease = await GearWinCore.EnterAsync(CoreWork.SoftwareChange, ct: ct).ConfigureAwait(false);
            SecureStorage.SecureDirectory(UpdateDir);
            var dir = Path.Combine(UpdateDir, "release-" + Guid.NewGuid().ToString("N"));
            SecureStorage.SecureDirectory(dir);
            var asset = new ReleaseAsset(info.AssetName, info.AssetUrl, info.Size, info.Sha256);
            return await SuiteInstallerService.DownloadAsync(new VerifiedInstaller(asset, info.Sha256!), dir,
                progress: progress, ct: ct).ConfigureAwait(false);
        }

        internal static bool CanDownload(SelfUpdateInfo info) =>
            info.Sha256 != null && info.Sha256.Length == 64 &&
            System.Linq.Enumerable.All(info.Sha256, Uri.IsHexDigit) &&
            MatchesAsset(info.Tag, info.AssetName, info.AssetUrl) &&
            TryParseTag(info.Tag, out var version) && version == info.Version &&
            IsPublishedUpdateNewer(info.Tag, CurrentReleaseVersion) &&
            info.Size >= 0 && info.Size <= 600L * 1024 * 1024;

        // 6.9.7: ο installer ξεκινά ΑΠΕΥΘΕΙΑΣ (όχι κρυφό PowerShell με -ExecutionPolicy Bypass). Ο installer κλείνει μόνος του την εφαρμογή που τρέχει
        // (σιωπηλή εγκατάσταση: InitializeSetup + /CLOSEAPPLICATIONS) και, με /RELAUNCH=1, την ξανανοίγει όταν τελειώσει. Μετά το κάλεσμα η εφαρμογή πρέπει να τερματίσει.
        public static void LaunchInstallerAfterExit(string installerPath, SelfUpdateInfo info)
        {
            if (!CanDownload(info) ||
                !string.Equals(Path.GetFileName(installerPath), info.AssetName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("untrusted-installer");
            LaunchVerifiedInstaller(installerPath, info.Sha256!);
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

        private static void LaunchVerifiedInstaller(string installerPath, string expectedHash)
        {
            if (!MaintenancePaths.IsWithin(UpdateDir, installerPath) ||
                !SecureStorage.IsDirectoryAdminOnlyWritable(UpdateDir) ||
                !SecureStorage.IsProtectedExecutable(installerPath))
                throw new InvalidOperationException("untrusted-installer");
            var log = Path.Combine(UpdateDir, "last-update.log");
            if (File.Exists(log) && !SecureStorage.IsProtectedFile(log))
                throw new IOException("untrusted-update-log");
            using var file = new FileStream(installerPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var actual = Convert.ToHexString(SHA256.HashData(file));
            if (!string.Equals(actual, expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("hash-mismatch");
            var psi = new ProcessStartInfo(installerPath) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(installerPath)! };
            foreach (var arg in new[] { "/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/CLOSEAPPLICATIONS", "/RELAUNCH=1", "/LOG=" + log })
                psi.ArgumentList.Add(arg);
            using var process = Process.Start(psi) ?? throw new IOException("installer-not-started");
        }
    }
}
