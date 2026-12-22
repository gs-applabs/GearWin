using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace OptimizerWpf.Services;

// Local path-scope observations, not a file-change journal. Never interpret a
// missing top-N folder as a deletion. No scan or background collection here.
internal static class DiskInventoryTrendService
{
    internal const int MaxRows = 128;
    internal const int MaxPerScope = 12;
    private static readonly string StorePath = Path.Combine(OncePerVersionStore.AppDataDir(), "DiskInventoryTrend-v1.json");
    internal sealed record Folder(string Key, long Bytes);
    internal sealed record Row(string Scope, DateTimeOffset CapturedAtUtc, long Bytes, long FileCount, List<Folder> Folders);
    internal sealed record Document(int Schema, List<Row> Rows);
    internal sealed record FolderDelta(string Name, long Bytes);
    internal sealed record Comparison(DateTimeOffset PreviousUtc, long Bytes, long FileCount, FolderDelta? LargestMatched);
    internal sealed record TrendPoint(DateTimeOffset CapturedAtUtc, long Bytes, long FileCount);
    internal sealed record Receipt(Comparison? Change, bool Saved)
    {
        internal IReadOnlyList<TrendPoint> Points { get; init; } = Array.Empty<TrendPoint>();
    }
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static bool ValidKey(string? key) => key is { Length: 64 } &&
        key.All(ch => ch is >= '0' and <= '9' or >= 'A' and <= 'F');

    // Keep exact root order (hard-link attribution can be order-dependent)
    // and exact exclusions. Reject unavailable or redirected roots. Bind
    // drive-letter paths to their observed volume identity.
    internal static string? ScopeKey(IReadOnlyList<string> roots, IReadOnlyList<string> excluded)
    {
        try
        {
            if (roots.Count == 0 || roots.Count > 128 || excluded.Count > 128) return null;
            var bindings = new List<string[]>();
            foreach (var root in roots)
            {
                if (!Path.IsPathFullyQualified(root) || !MaintenancePaths.IsOrdinaryLocalPath(root, allowRemovable: true))
                    return null;
                string path = Path.GetFullPath(root);
                string? drive = Path.GetPathRoot(path);
                if (drive == null || drive.Length != 3 || !char.IsAsciiLetter(drive[0]) || drive[1] != ':')
                    return null;
                string? volume = BenchmarkHistoryService.VolumeKey(BackupService.ReadVolumeGuid(drive.TrimEnd('\\')));
                if (volume == null) return null;
                bindings.Add(new[] { root, volume });
            }
            return ScopeFingerprint(bindings, excluded);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        { return null; }
    }

    internal static string ScopeFingerprint(IReadOnlyList<string[]> bindings, IReadOnlyList<string> excluded) =>
        Hash(JsonSerializer.Serialize(new { schema = 1, bindings, excluded }));

    private static bool Valid(Row? row) => row != null && ValidKey(row.Scope) &&
        row.CapturedAtUtc != default && row.CapturedAtUtc.Offset == TimeSpan.Zero &&
        row.Bytes >= 0 && row.FileCount >= 0 && row.Folders is { Count: <= 100 } &&
        row.Folders.All(f => f != null && ValidKey(f.Key) && f.Bytes >= 0 && f.Bytes <= row.Bytes) &&
        row.Folders.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count() == row.Folders.Count;

    private static void Validate(Document data)
    {
        if (data.Schema != 1 || data.Rows == null || data.Rows.Count > MaxRows ||
            data.Rows.Any(r => !Valid(r)) ||
            data.Rows.GroupBy(r => r.Scope, StringComparer.Ordinal).Any(g => g.Count() > MaxPerScope ||
                g.Select(r => r.CapturedAtUtc).Distinct().Count() != g.Count()))
            throw new InvalidDataException("Invalid disk trend history; original retained.");
    }

    private static string FolderKey(string path) => Hash(Path.GetFullPath(path).ToUpperInvariant());

    internal static Receipt Record(string? scope, DiskDrilldownSnapshot snapshot, DateTimeOffset captured, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!ValidKey(scope) || snapshot.SkippedFolders != 0) return new(null, false);
        try
        {
            using var lease = DailyHistoryStorage.TryLease("DiskInventoryTrendV1");
            if (lease == null) return new(null, false);
            return RecordUnderLease(StorePath, scope!, snapshot, captured, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("Disk inventory trend unavailable: " + ex.GetType().Name);
            return new(null, false);
        }
    }

    internal static Receipt RecordUnderLease(string path, string scope, DiskDrilldownSnapshot snapshot,
        DateTimeOffset captured, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!ValidKey(scope) || snapshot.SkippedFolders != 0 || snapshot.Folders.Count > 100 ||
            snapshot.Folders.Any(f => !Path.IsPathFullyQualified(f.FullPath))) return new(null, false);
        var row = new Row(scope, captured.ToUniversalTime(), snapshot.ObservedBytes, snapshot.FileCount,
            snapshot.Folders.Select(f => new Folder(FolderKey(f.FullPath), f.Bytes)).ToList());
        if (!Valid(row)) return new(null, false);
        var data = DailyHistoryStorage.Read(path, () => new Document(1, new()));
        Validate(data);
        var previous = data.Rows.Where(r => r.Scope == scope).OrderByDescending(r => r.CapturedAtUtc).FirstOrDefault();
        if (previous != null && previous.CapturedAtUtc >= row.CapturedAtUtc) return new(null, false);
        Comparison? change = null;
        if (previous != null)
        {
            var old = previous.Folders.ToDictionary(f => f.Key, StringComparer.Ordinal);
            var largest = snapshot.Folders.Select(f => old.TryGetValue(FolderKey(f.FullPath), out var prior)
                    ? new FolderDelta(f.Name, f.Bytes - prior.Bytes) : null)
                .Where(f => f != null && f.Bytes != 0).OrderByDescending(f => Math.Abs(f!.Bytes)).FirstOrDefault();
            change = new(previous.CapturedAtUtc, row.Bytes - previous.Bytes, row.FileCount - previous.FileCount, largest);
        }
        var retained = data.Rows.Append(row).GroupBy(r => r.Scope, StringComparer.Ordinal)
            .SelectMany(g => g.OrderBy(r => r.CapturedAtUtc).TakeLast(MaxPerScope))
            .OrderBy(r => r.CapturedAtUtc).ThenBy(r => r.Scope, StringComparer.Ordinal)
            .TakeLast(MaxRows).ToList();
        if (!retained.Contains(row)) return new(null, false);
        ct.ThrowIfCancellationRequested();
        DailyHistoryStorage.Write(path, new Document(1, retained));
        return new(change, true)
        {
            Points = Array.AsReadOnly(retained.Where(r => r.Scope == scope)
                .Select(r => new TrendPoint(r.CapturedAtUtc, r.Bytes, r.FileCount)).ToArray())
        };
    }
}
