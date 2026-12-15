using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace OptimizerWpf.Services;

// No elevated networking or writes. Download into an explicitly approved local
// cache, not a game directory. A verified ZIP is not an authenticated or safe mod.
internal static class ModPackageDownloader
{
    internal sealed record Transfer(long Received, long Total);

    internal static async Task CopyVerifiedAsync(Stream source, Stream destination, long bytes,
        string sha256, IProgress<Transfer>? progress = null, CancellationToken ct = default)
    {
        if (bytes <= 0 || bytes > ModPackagePreflight.MaxArchiveBytes ||
            sha256 == null || sha256.Length != 64 || !sha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid expected package evidence.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[65536];
        long received = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var n = await source.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
            if (n == 0) break;
            if (n > bytes - received) throw new InvalidDataException("Download exceeds expected length.");
            hash.AppendData(buffer, 0, n);
            await destination.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
            received += n;
            progress?.Report(new(received, bytes));
        }
        ct.ThrowIfCancellationRequested();
        if (received != bytes || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(sha256)))
            throw new InvalidDataException("Package length or SHA-256 mismatch.");
    }

    internal static async Task<string> DownloadAsync(ModDownloadPlan.Package package,
        IReadOnlySet<string> approvedHosts, string approvedCache, string gameRoot,
        IProgress<Transfer>? progress = null, CancellationToken ct = default)
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser())
            throw new UnauthorizedAccessException("Download requires a non-administrator Windows process.");
        ModDownloadPlan.ValidatePackage(package, approvedHosts);
        var uri = ModDownloadPlan.ValidateUrl(package.Url, approvedHosts);
        if (!MaintenancePaths.IsOrdinaryLocalPath(approvedCache) || !Directory.Exists(approvedCache) ||
            !MaintenancePaths.IsOrdinaryLocalPath(gameRoot) || !Directory.Exists(gameRoot))
            throw new IOException("Approved directories unavailable.");
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(approvedCache));
        var game = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameRoot));
        if (string.Equals(root, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(root)!), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(root, game, StringComparison.OrdinalIgnoreCase) ||
            MaintenancePaths.IsWithin(root, game) || MaintenancePaths.IsWithin(game, root))
            throw new IOException("Cache must be separate from the game.");
        using var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
            AutomaticDecompression = DecompressionMethods.None
        };
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        var token = timeout.Token;
        using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK ||
            response.Content.Headers.ContentEncoding.Count != 0 ||
            (response.Content.Headers.ContentLength is long length && length != package.Bytes))
            throw new InvalidDataException("Unexpected HTTP response.");
        var id = Guid.NewGuid().ToString("N");
        var part = Path.Combine(root, id + ".partial");
        var target = Path.Combine(root, id + ".zip");
        if (!MaintenancePaths.IsOrdinaryLocalPath(root) ||
            MaintenancePaths.ClassifyLocalPath(part) != MaintenancePaths.PathStatus.Missing)
            throw new IOException("Download staging unavailable.");
        using (var output = new FileStream(part, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, true))
        {
            using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            await CopyVerifiedAsync(input, output, package.Bytes, package.Sha256, progress, token).ConfigureAwait(false);
            await output.FlushAsync(token).ConfigureAwait(false);
            output.Flush(flushToDisk: true);
            output.Position = 0;
            ModInstallTransaction.ReadPayloads(output, ct: token);
        }
        token.ThrowIfCancellationRequested();
        if (!MaintenancePaths.IsOrdinaryLocalPath(root) || !MaintenancePaths.IsOrdinaryLocalPath(part) ||
            MaintenancePaths.ClassifyLocalPath(target) != MaintenancePaths.PathStatus.Missing)
            throw new IOException("Publication target changed.");
        // Failed partials remain explicitly non-installable, for manual review.
        File.Move(part, target, overwrite: false);
        return target;
    }
}
