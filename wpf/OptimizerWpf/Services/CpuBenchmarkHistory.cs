using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace OptimizerWpf.Services;

// Local bounded history, no serial numbers, UUID, raw model string or timer.
// The reported profile is a grouping criterion, not a unique device identity.
internal static class CpuBenchmarkHistory
{
    internal const int MaxRows = 256;
    internal const int MaxPerProfile = 32;
    private static readonly string StorePath = Path.Combine(OncePerVersionStore.AppDataDir(), "CpuBenchmarkHistory-v1.json");
    internal sealed record Row(string Key, DateTimeOffset CapturedAtUtc, string Architecture,
        int LogicalProcessors, double Seconds, int ThermalChecks, int HighestC)
    {
        internal CpuBenchmarkService.Result Measurement() => new(CapturedAtUtc, 0, Architecture,
            LogicalProcessors, Seconds, ThermalChecks, HighestC) { ProfileKey = Key, Archived = true };
    }
    internal sealed record Document(int Schema, List<Row> Rows);
    internal sealed record Receipt(CpuBenchmarkService.Result? Previous, bool Saved);

    internal static string? ProfileKey(CpuInfo cpu) => ProfileKey(cpu, RuntimeInformation.ProcessArchitecture.ToString(),
        Environment.ProcessorCount, RuntimeInformation.FrameworkDescription, Environment.OSVersion.Version.ToString());

    internal static string? ProfileKey(CpuInfo cpu, string architecture, int logicalProcessors, string runtime, string osVersion)
    {
        // The reused inventory exposes the first socket. Do not assign a
        // cross-session profile when its thread count differs from the process.
        if (string.IsNullOrWhiteSpace(cpu.Name) || string.IsNullOrWhiteSpace(cpu.Vendor) ||
            cpu.Name.Length > 256 || cpu.Vendor.Length > 128 || cpu.Cores <= 0 ||
            cpu.Threads < cpu.Cores || cpu.Threads != logicalProcessors ||
            string.IsNullOrWhiteSpace(architecture) || string.IsNullOrWhiteSpace(runtime) || string.IsNullOrWhiteSpace(osVersion))
            return null;
        var canonical = JsonSerializer.Serialize(new
        {
            protocol = CpuBenchmarkService.Protocol, model = cpu.Name.Trim().ToUpperInvariant(),
            vendor = cpu.Vendor.Trim().ToUpperInvariant(), cpu.Cores, cpu.Threads, architecture,
            logicalProcessors, runtime, osVersion
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    internal static bool ValidKey(string? key) => key is { Length: 64 } &&
        key.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');
    private static bool Valid(Row? row) => row != null && ValidKey(row.Key) &&
        row.CapturedAtUtc != default && row.CapturedAtUtc.Offset == TimeSpan.Zero &&
        row.Architecture is { Length: > 0 and <= 32 } && row.LogicalProcessors <= 4096 &&
        row.ThermalChecks <= 128 + 2 && row.Measurement().Valid;

    private static void Validate(Document data)
    {
        if (data.Schema != 1 || data.Rows == null || data.Rows.Count > MaxRows ||
            data.Rows.Any(r => !Valid(r)) ||
            data.Rows.GroupBy(r => r.Key, StringComparer.Ordinal).Any(g => g.Count() > MaxPerProfile ||
                g.Select(r => r.CapturedAtUtc).Distinct().Count() != g.Count()))
            throw new InvalidDataException("Invalid CPU benchmark history; original retained.");
    }

    internal static Receipt Record(CpuBenchmarkService.Result result, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!result.Valid || result.Archived || !ValidKey(result.ProfileKey)) return new(null, false);
        try
        {
            using var lease = DailyHistoryStorage.TryLease("CpuBenchmarkV1");
            if (lease == null) return new(null, false);
            return RecordUnderLease(StorePath, result, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("CPU benchmark history unavailable: " + ex.GetType().Name);
            return new(null, false);
        }
    }

    internal static Receipt RecordUnderLease(string path, CpuBenchmarkService.Result result, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!result.Valid || result.Archived || !ValidKey(result.ProfileKey)) return new(null, false);
        var row = new Row(result.ProfileKey!, result.CapturedAtUtc.ToUniversalTime(), result.Architecture,
            result.LogicalProcessors, result.Seconds, result.ThermalChecks, result.HighestC);
        if (!Valid(row)) return new(null, false);
        var data = DailyHistoryStorage.Read(path, () => new Document(1, new()));
        Validate(data);
        var last = data.Rows.Where(r => r.Key == row.Key).OrderByDescending(r => r.CapturedAtUtc).FirstOrDefault();
        if (last != null && last.CapturedAtUtc >= row.CapturedAtUtc) return new(null, false);
        var retained = data.Rows.Append(row).GroupBy(r => r.Key, StringComparer.Ordinal)
            .SelectMany(g => g.OrderBy(r => r.CapturedAtUtc).TakeLast(MaxPerProfile))
            .OrderBy(r => r.CapturedAtUtc).ThenBy(r => r.Key, StringComparer.Ordinal).TakeLast(MaxRows).ToList();
        if (!retained.Contains(row)) return new(null, false);
        ct.ThrowIfCancellationRequested();
        DailyHistoryStorage.Write(path, new Document(1, retained));
        return new(last?.Measurement(), true);
    }
}
