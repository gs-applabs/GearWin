using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace OptimizerWpf.Services;

// Local history of completed user-requested benchmarks only. Reuse existing
// bounded history I/O and cross-process lease; no timer or second benchmark.
internal static class BenchmarkHistoryService
{
    internal const int MaxRows = 512;
    internal const int MaxPerVolume = 32;
    private static readonly string StorePath = Path.Combine(OncePerVersionStore.AppDataDir(), "BenchmarkHistory-v2.json");
    internal sealed record Row(string VolumeKey, DateTimeOffset CapturedAtUtc, double WriteMiBps, double ReadMiBps, BenchmarkThermalObservation? Thermal = null);
    internal sealed record Document(int Schema, List<Row> Rows);
    internal sealed record Receipt(BenchmarkResult? Previous, bool Saved)
    {
        // Saved measurements of the measured volume, oldest first. Empty when nothing was saved.
        public IReadOnlyList<Row> VolumeHistory { get; init; } = Array.Empty<Row>();
    }

    // Hash canonical volume identity so raw volume GUIDs and drive paths are
    // not written to the history. The schema fixes the 256 MiB workload.
    internal static string? VolumeKey(string? identity)
    {
        const string prefix = @"\\?\Volume{";
        if (identity == null || !identity.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            !identity.EndsWith("}", StringComparison.Ordinal) ||
            !Guid.TryParseExact(identity.Substring(prefix.Length, identity.Length - prefix.Length - 1), "D", out var guid) ||
            guid == Guid.Empty) return null;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(guid.ToString("D"))));
    }

    private static bool Valid(Row? row) => row != null && row.VolumeKey is { Length: 64 } &&
        row.VolumeKey.All(ch => ch is >= '0' and <= '9' or >= 'A' and <= 'F') &&
        row.CapturedAtUtc != default && row.CapturedAtUtc.Offset == TimeSpan.Zero &&
        double.IsFinite(row.WriteMiBps) && row.WriteMiBps > 0 &&
        double.IsFinite(row.ReadMiBps) && row.ReadMiBps > 0 && (row.Thermal == null || row.Thermal.Valid);

    private static void Validate(Document data)
    {
        if (data.Schema != 1 || data.Rows == null || data.Rows.Count > MaxRows ||
            data.Rows.Any(row => !Valid(row)) ||
            data.Rows.GroupBy(row => row.VolumeKey, StringComparer.Ordinal).Any(group =>
                group.Count() > MaxPerVolume || group.Select(row => row.CapturedAtUtc).Distinct().Count() != group.Count()))
            throw new InvalidDataException("Invalid benchmark history; original retained.");
    }

    internal static Receipt Record(BenchmarkResult result, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!BenchmarkComparison.IsComparable(result) || VolumeKey(result.VolumeIdentity) == null)
            return new(null, false);
        try
        {
            using var lease = DailyHistoryStorage.TryLease("BenchmarkV2");
            if (lease == null) return new(null, false);
            return RecordUnderLease(StorePath, result, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("Benchmark history unavailable: " + ex.GetType().Name);
            return new(null, false);
        }
    }

    // Caller owns the history lease. Test fixtures can use isolated files.
    internal static Receipt RecordUnderLease(string path, BenchmarkResult result, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!BenchmarkComparison.IsComparable(result) || VolumeKey(result.VolumeIdentity) is not string key)
            return new(null, false);
        var data = DailyHistoryStorage.Read(path, () => new Document(1, new()));
        Validate(data);
        var timestamp = result.CapturedAtUtc.ToUniversalTime();
        var last = data.Rows.Where(row => row.VolumeKey == key).OrderByDescending(row => row.CapturedAtUtc).FirstOrDefault();
        if (last != null && last.CapturedAtUtc >= timestamp) return new(null, false);
        var row = new Row(key, timestamp, result.WriteMbps, result.ReadMbps, result.Thermal);
        if (!Valid(row)) return new(null, false);
        var retained = data.Rows.Append(row).GroupBy(r => r.VolumeKey, StringComparer.Ordinal)
            .SelectMany(group => group.OrderBy(r => r.CapturedAtUtc).TakeLast(MaxPerVolume))
            .OrderBy(r => r.CapturedAtUtc).ThenBy(r => r.VolumeKey, StringComparer.Ordinal)
            .TakeLast(MaxRows).ToList();
        if (!retained.Contains(row)) return new(null, false);
        ct.ThrowIfCancellationRequested();
        DailyHistoryStorage.Write(path, new Document(1, retained));
        var previous = last == null ? null : new BenchmarkResult(last.WriteMiBps, last.ReadMiBps, null)
        {
            VolumeIdentity = result.VolumeIdentity,
            CapturedAtUtc = last.CapturedAtUtc,
            Thermal = last.Thermal
        };
        return new(previous, true) { VolumeHistory = retained.Where(r => r.VolumeKey == key).ToArray() };
    }
}
