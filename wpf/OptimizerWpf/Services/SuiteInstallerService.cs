using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    // Ο installer + το αναμενόμενο SHA-256 που θα ελεγχθεί πριν δοθεί το αρχείο στον χρήστη.
    public sealed record VerifiedInstaller(ReleaseAsset Asset, string ExpectedSha256);

    // Λήψη installer άλλης εφαρμογής της σουίτας. ΚΑΝΟΝΕΣ (ίδιοι με το SelfUpdateService): μόνο github.com/<owner>/<repo>/releases/download/,
    // το SHA-256 είναι ΥΠΟΧΡΕΩΤΙΚΟ (από το πεδίο `digest` του asset ή από το αρχείο .sha256 του release) και σε αναντιστοιχία το αρχείο διαγράφεται και
    // η λήψη αποτυγχάνει. Το αρχείο πάει στον φάκελο Λήψεις του χρήστη και ΠΟΤΕ δεν εκτελείται από την εφαρμογή.
    public static class SuiteInstallerService
    {
        internal const long MaxInstallerBytes = 600L * 1024 * 1024;
        internal static bool ValidInstallerSize(long size) => size > 0 && size <= MaxInstallerBytes;
        public static ReleaseAsset? PickInstaller(SuiteApp app, ReleaseData release)
        {
            Regex rx;
            try { rx = new Regex(app.InstallerAssetPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)); }
            catch (ArgumentException) { return null; }
            ReleaseAsset? candidate = null;
            foreach (var a in release.Assets)
            {
                try
                {
                    if (!rx.IsMatch(a.Name) || !a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        continue;
                    // Ambiguous or malformed matching installers must never select
                    // a different executable just because it occurs first.
                    if (candidate != null || !ValidInstallerSize(a.Size) || !MatchesVersionedName(app, release, a.Name) ||
                        !GitHubReleaseClient.IsExactAssetUrl(a.Url, SuiteCatalogService.Owner, app.Repo, release.Tag, a.Name))
                        return null;
                    candidate = a;
                }
                catch (RegexMatchTimeoutException) { return null; }
            }
            return candidate;
        }

        // These three existing catalogue contracts carry the version in the
        // filename; the other official apps deliberately use fixed filenames.
        private static bool MatchesVersionedName(SuiteApp app, ReleaseData release, string name)
        {
            string? prefix = app.Repo.ToLowerInvariant() switch
            {
                "gearwin" => "GearWin-Setup-",
                "kombos" => "KombosSetup-",
                "opsismediasuite" => "OpsisMediaSuite-Setup-",
                _ => null
            };
            if (prefix == null) return true;
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || name.Length <= prefix.Length + 4)
                return false;
            return Version.TryParse(name[prefix.Length..^4], out var assetVersion) &&
                Version.TryParse(release.Tag.TrimStart('v', 'V'), out var releaseVersion) &&
                assetVersion == releaseVersion;
        }

        public static bool IsPlainFileName(string name)
        {
            if (name.Length is < 1 or > 120 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                name.Contains("..") || name != Path.GetFileName(name) || name.EndsWith(' ') || name.EndsWith('.'))
                return false;
            // Windows resolves device aliases even with an extension.
            var stem = name.Split('.')[0].TrimEnd(' ');
            return !Regex.IsMatch(stem, @"\A(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[1-9¹²³])\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        // "abc...  file.exe" (sha256sum) ή απλά "abc..." -> 64 hex.
        public static string? ParseChecksumFile(string? text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 4096) return null;
            var matches = Regex.Matches(text, @"(?<![0-9A-Fa-f])[0-9A-Fa-f]{64}(?![0-9A-Fa-f])");
            return matches.Count == 1 ? matches[0].Value.ToLowerInvariant() : null;
        }

        // Only a single bare digest or a checksum explicitly naming this
        // installer is accepted. A different file's digest is not a fallback.
        internal static string? ParseInstallerChecksum(string? text, string expectedName)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 4096 || !IsPlainFileName(expectedName))
                return null;
            var value = text.Trim().TrimStart('\uFEFF').Trim();
            var hex = ParseChecksumFile(value);
            if (hex == null) return null;
            if (string.Equals(value, hex, StringComparison.OrdinalIgnoreCase)) return hex;
            var sum = Regex.Match(value, @"\A([0-9A-Fa-f]{64})[ \t]+\*?([^\r\n]+)\z");
            if (sum.Success && string.Equals(sum.Groups[2].Value, expectedName, StringComparison.Ordinal))
                return hex;
            var bsd = Regex.Match(value, @"\ASHA256 \(([^\r\n]+)\) = ([0-9A-Fa-f]{64})\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return bsd.Success && string.Equals(bsd.Groups[1].Value, expectedName, StringComparison.Ordinal)
                ? hex : null;
        }

        // Επιλέγει installer + αναμενόμενο hash. null αν δεν υπάρχει τρόπος επαλήθευσης (τότε η UI ανοίγει μόνο τη σελίδα του release).
        public static async Task<VerifiedInstaller?> ResolveAsync(SuiteApp app, ReleaseData release, HttpMessageHandler? handler = null, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var asset = PickInstaller(app, release);
            if (asset == null) return null;
            if (asset.Sha256 != null) return IsSha256(asset.Sha256) ? new VerifiedInstaller(asset, asset.Sha256) : null;
            var sumName = app.ChecksumAsset ?? asset.Name + ".sha256";
            var sums = release.Assets.Where(a => string.Equals(a.Name, sumName, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (sums.Length != 1) return null;
            var sum = sums[0];
            if (sum.Size <= 0 || sum.Size > 4096 ||
                !GitHubReleaseClient.IsExactAssetUrl(sum.Url, SuiteCatalogService.Owner, app.Repo, release.Tag, sum.Name))
                return null;
            var text = await SuiteCatalogService.FetchSmallTextAsync(sum.Url, handler, ct);
            ct.ThrowIfCancellationRequested();
            var hash = ParseInstallerChecksum(text, asset.Name);
            return hash == null ? null : new VerifiedInstaller(asset, hash);
        }

        // A confirmed download is bound to the exact asset, not just its
        // display version. A replaced release requires fresh confirmation.
        internal static bool SameConfirmedInstaller(VerifiedInstaller expected, VerifiedInstaller actual) =>
            string.Equals(expected.Asset.Name, actual.Asset.Name, StringComparison.Ordinal) &&
            string.Equals(expected.Asset.Url, actual.Asset.Url, StringComparison.Ordinal) &&
            expected.Asset.Size == actual.Asset.Size &&
            IsSha256(expected.ExpectedSha256) && IsSha256(actual.ExpectedSha256) &&
            string.Equals(expected.ExpectedSha256, actual.ExpectedSha256, StringComparison.OrdinalIgnoreCase);

        internal static async Task RevalidateConfirmedAsync(SuiteApp app, ReleaseData release,
            VerifiedInstaller confirmed, CancellationToken ct, HttpMessageHandler? handler = null)
        {
            var fetch = await GitHubReleaseClient.GetLatestAsync(SuiteCatalogService.Owner, app.Repo,
                handler: handler, ct: ct).ConfigureAwait(false);
            if (fetch.Status != ReleaseFetchStatus.Ok || fetch.Release == null ||
                !string.Equals(fetch.Release.Tag, release.Tag, StringComparison.Ordinal))
                throw new InvalidOperationException("Confirmed release is no longer available; check again.");
            var fresh = await ResolveAsync(app, fetch.Release, handler, ct).ConfigureAwait(false);
            if (fresh == null || !SameConfirmedInstaller(confirmed, fresh))
                throw new InvalidOperationException("Confirmed installer changed; check again.");
        }

        private static bool IsSha256(string? value) => value != null && value.Length == 64 && value.All(Uri.IsHexDigit);

        public static bool VerifySha256(string path, string expectedHex)
        {
            if (!IsSha256(expectedHex)) return false;
            using var fs = File.OpenRead(path);
            var actual = Convert.ToHexString(SHA256.HashData(fs));
            return string.Equals(actual, expectedHex, StringComparison.OrdinalIgnoreCase);
        }

        // Download and elevated process launch must agree on both metadata
        // fields and the actual bytes read through the locked handle.
        internal static void VerifyInstallerIdentity(Stream stream, long expectedBytes, string expectedHex)
        {
            PrepareInstallerReadback(stream, expectedBytes, expectedHex);
            CompleteInstallerReadback(stream, expectedBytes, expectedHex, SHA256.HashData(stream));
        }

        internal static async Task VerifyInstallerIdentityAsync(Stream stream, long expectedBytes, string expectedHex, CancellationToken ct)
        {
            PrepareInstallerReadback(stream, expectedBytes, expectedHex);
            var actual = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
            CompleteInstallerReadback(stream, expectedBytes, expectedHex, actual);
        }

        private static void PrepareInstallerReadback(Stream stream, long expectedBytes, string expectedHex)
        {
            if (!ValidInstallerSize(expectedBytes) || stream.Length != expectedBytes)
                throw new InvalidDataException("size-mismatch");
            if (!IsSha256(expectedHex)) throw new InvalidDataException("invalid-checksum");
            stream.Position = 0;
        }

        private static void CompleteInstallerReadback(Stream stream, long expectedBytes, string expectedHex, byte[] actual)
        {
            if (stream.Position != expectedBytes || stream.Length != expectedBytes)
                throw new InvalidDataException("size-mismatch");
            if (!string.Equals(Convert.ToHexString(actual), expectedHex, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("hash-mismatch");
        }

        public static string DownloadsFolder()
        {
            try
            {
                var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
                if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var p) == 0 && !string.IsNullOrEmpty(p)) return p;
            }
            catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, IntPtr hToken, [MarshalAs(UnmanagedType.LPWStr)] out string ppszPath);

        // Κατεβάζει σε .part, ελέγχει SHA-256, και μόνο τότε μετονομάζει στο τελικό όνομα. InvalidDataException("hash-mismatch") σε αναντιστοιχία.
        public static async Task<string> DownloadAsync(VerifiedInstaller item, string destinationDir, HttpMessageHandler? handler = null,
            IProgress<double>? progress = null, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (!IsPlainFileName(item.Asset.Name) || !item.Asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("bad-name");
            if (!Uri.TryCreate(item.Asset.Url, UriKind.Absolute, out var uri))
                throw new InvalidOperationException("untrusted-url");
            var segments = uri.AbsolutePath.Split('/');
            if (segments.Length != 7 || !SuiteCatalogService.IsKnownOwner(segments[1]) ||
                !GitHubReleaseClient.IsExactAssetUrl(item.Asset.Url, SuiteCatalogService.Owner,
                    segments[2], Uri.UnescapeDataString(segments[5]), item.Asset.Name))
                throw new InvalidOperationException("untrusted-url");
            if (!ValidInstallerSize(item.Asset.Size)) throw new InvalidOperationException("invalid-size");
            if (!IsSha256(item.ExpectedSha256) || (item.Asset.Sha256 != null &&
                !string.Equals(item.Asset.Sha256, item.ExpectedSha256, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("invalid-checksum");
            Directory.CreateDirectory(destinationDir);
            var finalPath = UniquePath(destinationDir, item.Asset.Name);
            var part = Path.Combine(destinationDir, ".gearwin-" + Guid.NewGuid().ToString("N") + ".part");
            bool ownsPart = false;
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(TimeSpan.FromMinutes(15));
                var token = deadline.Token;
                using var http = SuiteCatalogService.CreateDownloadClient(handler);
                using var resp = await SuiteCatalogService.GetTrustedResponseAsync(http, item.Asset.Url, true, token).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();
                // μετά από ανακατεύθυνση το τελικό URI πρέπει να είναι πάλι επιτρεπόμενο host
                var finalUri = resp.RequestMessage?.RequestUri?.ToString();
                if (finalUri != null && !SuiteCatalogService.IsAllowedUrl(finalUri, allowRedirectHosts: true)) throw new InvalidOperationException("untrusted-redirect");
                var total = item.Asset.Size;
                if (resp.Content.Headers.ContentLength is long declared && declared != total)
                    throw new InvalidDataException("size-mismatch");
                await using (var src = await resp.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
                await using (var dst = new FileStream(part, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous))
                {
                    ownsPart = true;
                    var buffer = new byte[81920];
                    long read = 0;
                    int n;
                    while ((n = await src.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                    {
                        if (n > total - read) throw new InvalidDataException("size-mismatch");
                        await dst.WriteAsync(buffer.AsMemory(0, n), token).ConfigureAwait(false);
                        read += n;
                        try { progress?.Report(Math.Min(0.99, read / (double)total)); } catch { }
                    }
                    if (read != total) throw new InvalidDataException("size-mismatch");
                    // Verify the actual staged file, not just bytes received from
                    // the network. The exclusive handle remains held for readback.
                    await dst.FlushAsync(token).ConfigureAwait(false);
                    dst.Flush(flushToDisk: true);
                    await VerifyInstallerIdentityAsync(dst, total, item.ExpectedSha256, token).ConfigureAwait(false);
                }
                token.ThrowIfCancellationRequested();
                File.Move(part, finalPath);
                ownsPart = false;
                // The verified final file already exists; an observer must not
                // turn a completed transfer into a reported failure.
                try { progress?.Report(1.0); } catch { }
                return finalPath;
            }
            catch
            {
                try { if (ownsPart && File.Exists(part)) File.Delete(part); } catch { }
                throw;
            }
        }

        private static string UniquePath(string dir, string name)
        {
            var path = Path.Combine(dir, name);
            if (!File.Exists(path)) return path;
            var stem = Path.GetFileNameWithoutExtension(name);
            var ext = Path.GetExtension(name);
            for (var i = 1; i < 100; i++)
            {
                var p = Path.Combine(dir, $"{stem} ({i}){ext}");
                if (!File.Exists(p)) return p;
            }
            return Path.Combine(dir, $"{stem}-{Guid.NewGuid():N}{ext}");
        }
    }
}
