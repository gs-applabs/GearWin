using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace OptimizerWpf.Services;

// A report owns only the two observed measurements and their methodology.
// No absolute paths, raw volume identifiers or fabricated performance gains.
internal sealed record BenchmarkReport(
    BenchmarkReport.Measurement Current, BenchmarkReport.Measurement? Previous,
    BenchmarkComparison.Delta? Comparison, bool HistorySaved)
{
    internal sealed record Measurement(DateTimeOffset CapturedAtUtc, double WriteMiBps, double ReadMiBps, BenchmarkThermalObservation? Thermal);

    internal IReadOnlyList<Measurement> History { get; init; } = Array.Empty<Measurement>();

    internal static BenchmarkReport? Create(BenchmarkResult current, BenchmarkResult? previous, bool historySaved,
        IReadOnlyList<BenchmarkHistoryService.Row>? history = null)
    {
        if (!BenchmarkComparison.IsComparable(current)) return null;
        var delta = BenchmarkComparison.Compare(previous, current);
        static Measurement Map(BenchmarkResult result) =>
            new(result.CapturedAtUtc.ToUniversalTime(), result.WriteMbps, result.ReadMbps, result.Thermal);
        return new(Map(current), delta != null && previous != null ? Map(previous) : null, delta, historySaved)
        {
            History = history == null ? Array.Empty<Measurement>() : history.Select(row =>
                new Measurement(row.CapturedAtUtc, row.WriteMiBps, row.ReadMiBps, row.Thermal)).ToArray()
        };
    }

    internal void Save(string destination, CancellationToken ct) =>
        LocalJsonReport.Save(destination, new
        {
            schema = 2,
            exportedAtUtc = DateTimeOffset.UtcNow,
            workload = new
            {
                kind = "sequential write and read using the same owned temporary file",
                bytes = 256 * 1024 * 1024,
                chunkBytes = 4 * 1024 * 1024,
                writeThrough = true,
                flushToDisk = true,
                readCachePossible = true,
                methodVersion = 2,
                thermalStopC = StorageTemperatureService.CriticalTemperatureC,
                thermalPollIntervalMs = BenchmarkThermalGuard.IntervalMs,
                thermalProbeTimeExcluded = true,
                thermalCoverage = "Only sampled I/O boundaries; missing or invalid readings remain unknown. A single blocking I/O cannot be interrupted by this guard.",
                units = "MiB/s"
            },
            scope = "User-requested observed throughput; comparison only when volume identity and chronology matched. Cache and system load are uncontrolled. No raw device performance, FPS or causal improvement claim.",
            sameVolumeComparison = Comparison != null,
            current = Current,
            previous = Previous,
            comparison = Comparison,
            historySaved = HistorySaved,
            history = History
        }, ct);
}
