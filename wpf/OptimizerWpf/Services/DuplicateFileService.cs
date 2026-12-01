using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    public record DuplicateGroup(long SizeBytes, IReadOnlyList<string> Paths);
    internal sealed record DuplicateScanResult(IReadOnlyList<DuplicateGroup> Groups, int ObservedFiles,
        bool Incomplete, bool LimitReached);

    // One read-only scanner for both explicitly selected folders and cloud
    // storage views. Keep their distinct size limits and one Diagnostics lease.
    public static class DuplicateFileService
    {
        private const long MaxFileSizeBytes = 2L * 1024 * 1024 * 1024;
        private const int PrefixBytes = 64 * 1024;
        private const int MaxObservedFiles = 50000;
        private sealed record Candidate(string Path, long Size, DateTime WriteUtc);

        public static Task<IReadOnlyList<DuplicateGroup>> ScanAsync(string rootFolder,
            IProgress<int>? progress = null, CancellationToken ct = default) =>
            ScanRootsAsync(new[] { rootFolder }, MaxFileSizeBytes, progress, ct);

        internal static async Task<IReadOnlyList<DuplicateGroup>> ScanRootsAsync(IEnumerable<string> roots,
            long maxInclusive, IProgress<int>? progress = null, CancellationToken ct = default)
        {
            var result = await ScanDetailedAsync(roots, maxInclusive, progress, ct).ConfigureAwait(false);
            // Legacy callers cannot convey partial evidence. Never silently
            // present a truncated inventory as a complete one.
            if (result.Incomplete) throw new IOException("Duplicate inventory incomplete; use detailed scan.");
            return result.Groups;
        }

        internal static Task<DuplicateScanResult> ScanFolderDetailedAsync(string root,
            IProgress<int>? progress = null, CancellationToken ct = default) =>
            ScanDetailedAsync(new[] { root }, MaxFileSizeBytes, progress, ct);

        internal static Task<DuplicateScanResult> ScanDetailedAsync(IEnumerable<string> roots,
            long maxInclusive, IProgress<int>? progress = null, CancellationToken ct = default,
            int maxObserved = MaxObservedFiles) =>
            GearWinCore.RunAsync(CoreWork.Diagnostics,
                () => Task.Run(() => Scan(roots, maxInclusive, progress, ct,
                    Math.Clamp(maxObserved, 1, MaxObservedFiles)), ct), ct: ct);

        private static DuplicateScanResult Scan(IEnumerable<string> roots,
            long maxInclusive, IProgress<int>? progress, CancellationToken ct, int maxObserved)
        {
            var bySize = new Dictionary<long, List<Candidate>>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var scanned = 0;
            bool incomplete = false, limited = false;
            void MarkIncomplete() => incomplete = true;
            foreach (var root in roots)
            {
                ct.ThrowIfCancellationRequested();
                if (!MaintenancePaths.IsOrdinaryLocalPath(root, allowRemovable: true))
                { MarkIncomplete(); continue; }
                foreach (var file in SystemService.SafeEnumerateFiles(root, MarkIncomplete))
                {
                    ct.ThrowIfCancellationRequested();
                    if (seen.Contains(file)) continue;
                    if (seen.Count == maxObserved) { limited = true; MarkIncomplete(); break; }
                    seen.Add(file);
                    if (++scanned % 200 == 0) progress?.Report(scanned);
                    try
                    {
                        if (MaintenancePaths.IsProtectedMaintenancePath(file)) continue;
                        var info = new FileInfo(file);
                        if ((info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0 ||
                            info.Length <= 0 || info.Length > maxInclusive) continue;
                        if (!bySize.TryGetValue(info.Length, out var list))
                            bySize[info.Length] = list = new List<Candidate>();
                        list.Add(new Candidate(info.FullName, info.Length, info.LastWriteTimeUtc));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MarkIncomplete(); }
                }
                if (limited) break;
            }

            // Serial, streaming SHA-256: avoid saturating the disk or allocating
            // one hash buffer per CPU core. Prefix matches are only candidates.
            var result = new List<DuplicateGroup>();
            foreach (var (size, candidates) in bySize)
            {
                ct.ThrowIfCancellationRequested();
                if (candidates.Count < 2) continue;
                var partial = candidates.GroupBy(f => Hash(f, true, ct, MarkIncomplete))
                    .Where(x => x.Key != null && x.Count() > 1);
                foreach (var group in partial)
                {
                    foreach (var exact in group.GroupBy(f => Hash(f, false, ct, MarkIncomplete))
                        .Where(x => x.Key != null && x.Count() > 1))
                    {
                        var paths = exact.Where(f =>
                            {
                                if (IsUnchanged(f)) return true;
                                MarkIncomplete(); return false;
                            }).Select(f => f.Path)
                            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
                        if (paths.Length > 1) result.Add(new DuplicateGroup(size, paths));
                    }
                }
            }
            return new DuplicateScanResult(
                result.OrderByDescending(g => (double)g.SizeBytes * (g.Paths.Count - 1)).ToArray(),
                scanned, incomplete, limited);
        }

        private static bool IsUnchanged(Candidate file)
        {
            try
            {
                if (!MaintenancePaths.IsOrdinaryLocalPath(file.Path, allowRemovable: true)) return false;
                var info = new FileInfo(file.Path);
                return info.Length == file.Size && info.LastWriteTimeUtc == file.WriteUtc;
            }
            catch { return false; }
        }

        private static string? Hash(Candidate file, bool prefix, CancellationToken ct, Action incomplete)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (!IsUnchanged(file)) { incomplete(); return null; }
                using var stream = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read,
                    PrefixBytes, FileOptions.SequentialScan);
                if (stream.Length != file.Size ||
                    !FileShredderService.IsSingleLinkRegularFile(stream.SafeFileHandle))
                { incomplete(); return null; }
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[PrefixBytes];
                long remaining = prefix ? Math.Min(file.Size, PrefixBytes) : file.Size;
                while (remaining > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    int n = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                    if (n == 0) { incomplete(); return null; }
                    hash.AppendData(buffer, 0, n);
                    remaining -= n;
                }
                if (!IsUnchanged(file)) { incomplete(); return null; }
                return Convert.ToHexString(hash.GetHashAndReset());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { incomplete(); return null; }
        }

        // Explicit caller selection only. Never count a missing path as a
        // deletion and never permanently delete from a stale duplicate list.
        public static Task<int> DeleteAsync(IReadOnlyList<string> paths) =>
            GearWinCore.RunAsync(CoreWork.FileProtection, () => Task.Run(() =>
            {
                int deleted = 0;
                foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!FileShredderService.IsAllowedTarget(path) ||
                        MaintenancePaths.IsProtectedMaintenancePath(path)) continue;
                    if (SystemService.SendToRecycleBin(path) && !File.Exists(path)) deleted++;
                }
                return deleted;
            }));
    }
}
