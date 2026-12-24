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

    // Spread of the retained runs on the same volume and method. It describes how much the
    // observations differ; it is not a tolerance, a rating or a cause.
    internal sealed record Spread(int Runs, double WriteMedianMiBps, double WriteRangePercent,
        double ReadMedianMiBps, double ReadRangePercent);
    internal const int MinimumRepeatRuns = 3;

    internal Spread? Repeatability
    {
        get
        {
            if (History.Count < MinimumRepeatRuns) return null;
            static (double Median, double Range) Of(IEnumerable<double> values)
            {
                var sorted = values.OrderBy(v => v).ToArray();
                int middle = sorted.Length / 2;
                double median = sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
                return (median, (sorted[^1] - sorted[0]) / median * 100);
            }
            var write = Of(History.Select(m => m.WriteMiBps));
            var read = Of(History.Select(m => m.ReadMiBps));
            return new(History.Count, write.Median, write.Range, read.Median, read.Range);
        }
    }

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
            history = History,
            repeatability = Repeatability
        }, ct);
}
