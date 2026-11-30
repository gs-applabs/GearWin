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
        public static ReleaseAsset? PickInstaller(SuiteApp app, ReleaseData release)
        {
            Regex rx;
            try { rx = new Regex(app.InstallerAssetPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)); }
            catch (ArgumentException) { return null; }
            foreach (var a in release.Assets)
            {
                try { if (rx.IsMatch(a.Name) && a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && IsPlainFileName(a.Name)) return a; }
                catch (RegexMatchTimeoutException) { return null; }
            }
            return null;
        }

        public static bool IsPlainFileName(string name) =>
            name.Length is > 0 and <= 120 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !name.Contains("..") && name == Path.GetFileName(name);

        // "abc...  file.exe" (sha256sum) ή απλά "abc..." -> 64 hex.
        public static string? ParseChecksumFile(string? text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 4096) return null;
            var matches = Regex.Matches(text, @"(?<![0-9A-Fa-f])[0-9A-Fa-f]{64}(?![0-9A-Fa-f])");
            return matches.Count == 1 ? matches[0].Value.ToLowerInvariant() : null;
        }

        // Επιλέγει installer + αναμενόμενο hash. null αν δεν υπάρχει τρόπος επαλήθευσης (τότε η UI ανοίγει μόνο τη σελίδα του release).
        public static async Task<VerifiedInstaller?> ResolveAsync(SuiteApp app, ReleaseData release, HttpMessageHandler? handler = null, CancellationToken ct = default)
        {
            var asset = PickInstaller(app, release);
            if (asset == null || !GitHubReleaseClient.IsRepoDownloadUrl(asset.Url, SuiteCatalogService.Owner, app.Repo)) return null;
            if (asset.Sha256 != null) return IsSha256(asset.Sha256) ? new VerifiedInstaller(asset, asset.Sha256) : null;
            var sumName = app.ChecksumAsset ?? asset.Name + ".sha256";
            var sum = release.Assets.FirstOrDefault(a => string.Equals(a.Name, sumName, StringComparison.OrdinalIgnoreCase) && a.Size <= 4096);
            if (sum == null || !GitHubReleaseClient.IsRepoDownloadUrl(sum.Url, SuiteCatalogService.Owner, app.Repo)) return null;
            var text = await SuiteCatalogService.FetchSmallTextAsync(sum.Url, handler, ct);
            var hash = ParseChecksumFile(text);
            return hash == null ? null : new VerifiedInstaller(asset, hash);
        }

        private static bool IsSha256(string? value) => value != null && value.Length == 64 && value.All(Uri.IsHexDigit);

        public static bool VerifySha256(string path, string expectedHex)
        {
            if (!IsSha256(expectedHex)) return false;
            using var fs = File.OpenRead(path);
            var actual = Convert.ToHexString(SHA256.HashData(fs));
            return string.Equals(actual, expectedHex, StringComparison.OrdinalIgnoreCase);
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
            if (!SuiteCatalogService.IsAllowedUrl(item.Asset.Url) || !item.Asset.Url.StartsWith("https://github.com/", StringComparison.Ordinal))
                throw new InvalidOperationException("untrusted-url");
            if (!IsPlainFileName(item.Asset.Name)) throw new InvalidOperationException("bad-name");
            Directory.CreateDirectory(destinationDir);
            var finalPath = UniquePath(destinationDir, item.Asset.Name);
            if (!IsSha256(item.ExpectedSha256)) throw new InvalidOperationException("invalid-checksum");
            var part = Path.Combine(destinationDir, ".gearwin-" + Guid.NewGuid().ToString("N") + ".part");
            bool ownsPart = false;
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(TimeSpan.FromMinutes(15));
                var token = deadline.Token;
                using var http = SuiteCatalogService.CreateDownloadClient(handler);
                using var resp = await SuiteCatalogService.GetTrustedResponseAsync(http, item.Asset.Url, true, token);
                resp.EnsureSuccessStatusCode();
                // μετά από ανακατεύθυνση το τελικό URI πρέπει να είναι πάλι επιτρεπόμενο host
                var finalUri = resp.RequestMessage?.RequestUri?.ToString();
                if (finalUri != null && !SuiteCatalogService.IsAllowedUrl(finalUri, allowRedirectHosts: true)) throw new InvalidOperationException("untrusted-redirect");
                var total = resp.Content.Headers.ContentLength ?? item.Asset.Size;
                if (total > 600L * 1024 * 1024) throw new InvalidOperationException("too-large");
                using var sha = SHA256.Create();
                await using (var src = await resp.Content.ReadAsStreamAsync(token))
                await using (var dst = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ownsPart = true;
                    var buffer = new byte[81920];
                    long read = 0;
                    int n;
                    while ((n = await src.ReadAsync(buffer, token)) > 0)
                    {
                        if (n > 600L * 1024 * 1024 - read) throw new InvalidOperationException("too-large");
                        await dst.WriteAsync(buffer.AsMemory(0, n), token);
                        sha.TransformBlock(buffer, 0, n, null, 0);
                        read += n;
                        if (total > 0) progress?.Report(Math.Min(1.0, read / (double)total));
                    }
                    sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                }
                var actual = Convert.ToHexString(sha.Hash!);
                if (!string.Equals(actual, item.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("hash-mismatch");
                token.ThrowIfCancellationRequested();
                File.Move(part, finalPath);
                ownsPart = false;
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
