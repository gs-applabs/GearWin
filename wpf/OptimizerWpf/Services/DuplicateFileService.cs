using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    public record DuplicateGroup(long SizeBytes, IReadOnlyList<string> Paths)
    {
        internal string? Digest { get; init; }
        internal IReadOnlyDictionary<string, FileShredderService.FileIdentity>? Evidence { get; init; }
    }
    internal sealed record DuplicateScanResult(IReadOnlyList<DuplicateGroup> Groups, int ObservedFiles,
        bool Incomplete, bool LimitReached);

    // One read-only scanner for both explicitly selected folders and cloud
    // storage views. Keep their distinct size limits and one Diagnostics lease.
    public static class DuplicateFileService
    {
        private const long MaxFileSizeBytes = 2L * 1024 * 1024 * 1024;
        private const int PrefixBytes = 64 * 1024;
        private const int MaxObservedFiles = 50000;
        private sealed record Candidate(string Path, long Size, DateTime WriteUtc)
        {
            public FileShredderService.FileIdentity? Identity { get; set; }
        }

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
                        var verified = exact.Where(f =>
                            {
                                if (IsUnchanged(f)) return true;
                                MarkIncomplete(); return false;
                            }).Where(f => f.Identity.HasValue)
                            .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToArray();
                        if (verified.Length > 1)
                            result.Add(new DuplicateGroup(size, verified.Select(f => f.Path).ToArray())
                            {
                                Digest = exact.Key,
                                Evidence = verified.ToDictionary(f => f.Path, f => f.Identity!.Value, StringComparer.OrdinalIgnoreCase)
                            });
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
                    !FileShredderService.IsSingleLinkRegularFile(stream.SafeFileHandle) ||
                    !FileShredderService.GetFileInformationByHandle(stream.SafeFileHandle, out var initial))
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
                if (!IsUnchanged(file) ||
                    !FileShredderService.GetFileInformationByHandle(stream.SafeFileHandle, out var after) ||
                    !FileShredderService.SameSnapshot(initial, after) ||
                    !FileShredderService.IsSingleLinkRegularFile(stream.SafeFileHandle))
                { incomplete(); return null; }
                if (!prefix) file.Identity = after;
                return Convert.ToHexString(hash.GetHashAndReset());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { incomplete(); return null; }
        }

        internal const string ReviewExtension = ".gearwin-review";

        internal static string ReviewDestination(string original) =>
            Path.GetFullPath(original) + "." + Guid.NewGuid().ToString("N") + ReviewExtension;

        internal static bool IsReviewDestination(string original, string destination)
        {
            try
            {
                if (!Path.IsPathFullyQualified(original) || !Path.IsPathFullyQualified(destination)) return false;
                string prefix = Path.GetFullPath(original) + ".";
                string full = Path.GetFullPath(destination);
                return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                    full.EndsWith(ReviewExtension, StringComparison.OrdinalIgnoreCase) &&
                    full.Length == prefix.Length + 32 + ReviewExtension.Length &&
                    Guid.TryParseExact(full.Substring(prefix.Length, 32), "N", out _) &&
                    string.Equals(Path.GetDirectoryName(original), Path.GetDirectoryName(full), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        internal enum ReviewOutcome { Rejected, Renamed, RenameUnconfirmed }

        internal static Task<ReviewOutcome> MoveForReviewAsync(DuplicateGroup group, string keep, string target,
            string destination, CancellationToken ct = default)
        {
            if (string.Equals(keep, target, StringComparison.OrdinalIgnoreCase) ||
                group.Digest is not { Length: 64 } || group.Evidence == null ||
                !group.Evidence.TryGetValue(keep, out var keepExpected) ||
                !group.Evidence.TryGetValue(target, out var targetExpected) ||
                FileShredderService.SameIdentity(keepExpected, targetExpected) ||
                !IsReviewDestination(target, destination))
                return Task.FromResult(ReviewOutcome.Rejected);

            return GearWinCore.RunAsync(CoreWork.FileProtection, () => Task.Run(() =>
            {
                bool renamed = false;
                try
                {
                    ct.ThrowIfCancellationRequested();
                    if (!FileShredderService.IsAllowedTarget(keep) || !FileShredderService.IsAllowedTarget(target) ||
                        MaintenancePaths.ClassifyLocalPath(destination) != MaintenancePaths.PathStatus.Missing)
                        return ReviewOutcome.Rejected;
                    using var keepHandle = FileShredderService.OpenDuplicateReviewHandle(keep, false);
                    using var targetHandle = FileShredderService.OpenDuplicateReviewHandle(target, true);
                    if (keepHandle.IsInvalid || targetHandle.IsInvalid ||
                        !Valid(keepHandle, keep, keepExpected) || !Valid(targetHandle, target, targetExpected))
                        return ReviewOutcome.Rejected;
                    using var first = new FileStream(keepHandle, FileAccess.Read);
                    using var second = new FileStream(targetHandle, FileAccess.Read);
                    if (first.Length != group.SizeBytes || second.Length != group.SizeBytes ||
                        Digest(first, ct) != group.Digest || Digest(second, ct) != group.Digest ||
                        !Valid(keepHandle, keep, keepExpected) || !Valid(targetHandle, target, targetExpected))
                        return ReviewOutcome.Rejected;
                    ct.ThrowIfCancellationRequested();
                    // Keep the surviving file read-locked until the same-handle
                    // rename finishes. All alternate streams and file metadata
                    // remain with the renamed file; no bytes are overwritten.
                    renamed = FileShredderService.RenameDuplicateForReview(targetHandle, target, destination);
                    if (!renamed) return ReviewOutcome.Rejected;
                    return FileShredderService.ResolvedPathEquals(targetHandle, destination) &&
                        FileShredderService.GetFileInformationByHandle(targetHandle, out var moved) &&
                        FileShredderService.SameIdentity(moved, targetExpected) &&
                        Valid(keepHandle, keep, keepExpected)
                        ? ReviewOutcome.Renamed : ReviewOutcome.RenameUnconfirmed;
                }
                catch (OperationCanceledException) when (!renamed) { throw; }
                catch { return renamed ? ReviewOutcome.RenameUnconfirmed : ReviewOutcome.Rejected; }
            }, ct), ct: ct);
        }

        // Second, separate step: the copy renamed for review goes to the Recycle Bin only while
        // the kept file is still the same bytes and stays read-locked.
        internal static Task<bool> RecycleReviewedAsync(DuplicateGroup group, string keep, string original,
            string reviewed, CancellationToken ct = default, Func<string, bool>? send = null)
        {
            if (string.Equals(keep, original, StringComparison.OrdinalIgnoreCase) ||
                group.Digest is not { Length: 64 } || group.Evidence == null ||
                !group.Evidence.TryGetValue(keep, out var keepExpected) ||
                !group.Evidence.TryGetValue(original, out var reviewedExpected) ||
                !IsReviewDestination(original, reviewed))
                return Task.FromResult(false);
            send ??= RecycleBinSender.Send;
            return GearWinCore.RunAsync(CoreWork.FileProtection, () => Task.Run(() =>
            {
                try
                {
                    ct.ThrowIfCancellationRequested();
                    if (!FileShredderService.IsAllowedTarget(keep) || !FileShredderService.IsAllowedReviewedCopy(original, reviewed))
                        return false;
                    bool Unchanged(Microsoft.Win32.SafeHandles.SafeFileHandle handle) =>
                        FileShredderService.GetFileInformationByHandle(handle, out var now) &&
                        FileShredderService.SafeIdentity(now) && FileShredderService.SameSnapshot(now, reviewedExpected) &&
                        FileShredderService.ResolvedPathEquals(handle, reviewed);
                    using var keepHandle = FileShredderService.OpenDuplicateReviewHandle(keep, false);
                    if (keepHandle.IsInvalid || !Valid(keepHandle, keep, keepExpected)) return false;
                    using var kept = new FileStream(keepHandle, FileAccess.Read);
                    if (kept.Length != group.SizeBytes || Digest(kept, ct) != group.Digest) return false;
                    using (var handle = FileShredderService.OpenDuplicateReviewHandle(reviewed, false))
                    {
                        if (handle.IsInvalid || !Unchanged(handle)) return false;
                        using var copy = new FileStream(handle, FileAccess.Read);
                        if (copy.Length != group.SizeBytes || Digest(copy, ct) != group.Digest) return false;
                    }
                    ct.ThrowIfCancellationRequested();
                    return send(reviewed) && Valid(keepHandle, keep, keepExpected);
                }
                catch (OperationCanceledException) { throw; }
                catch { return false; }
            }, ct), ct: ct);
        }

        private static bool Valid(Microsoft.Win32.SafeHandles.SafeFileHandle handle, string path,
            FileShredderService.FileIdentity expected) =>
            FileShredderService.GetFileInformationByHandle(handle, out var now) &&
            FileShredderService.SafeIdentity(now) && FileShredderService.SameSnapshot(now, expected) &&
            FileShredderService.MatchesResolvedPath(handle, path);

        private static string Digest(Stream stream, CancellationToken ct)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[PrefixBytes];
            int n;
            while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                hash.AppendData(buffer, 0, n);
            }
            return Convert.ToHexString(hash.GetHashAndReset());
        }

        // Old path-only API has no keeper or scan identity, so fail closed.
        [Obsolete("Use explicit duplicate-group review with a verified keeper.")]
        public static Task<int> DeleteAsync(IReadOnlyList<string> paths) =>
            Task.FromException<int>(new InvalidOperationException("Duplicate group evidence and a keeper are required."));
    }
}
