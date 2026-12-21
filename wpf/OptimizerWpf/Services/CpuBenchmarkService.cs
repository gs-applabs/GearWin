using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// Fixed, single-worker in-memory hash workload. It does not claim whole-CPU,
// multicore, gaming or synthetic FPS performance.
internal static class CpuBenchmarkService
{
    internal const int BlockBytes = 4 * 1024 * 1024;
    internal const int Blocks = 128;
    internal const int ThermalLimit = AlertService.DefaultTempThresholdC;
    internal const string Protocol = "sha256-zero-4MiB-x128-single-worker-v1";
    internal sealed record Result(DateTimeOffset CapturedAtUtc, long TopologyGeneration, string Architecture,
        int LogicalProcessors, double Seconds, int ThermalChecks, int HighestC)
    {
        internal string? ProfileKey { get; init; }
        internal bool Archived { get; init; }
        public double MiBps => Blocks * (BlockBytes / 1048576d) / Seconds;
        internal bool Valid => CapturedAtUtc != default && LogicalProcessors > 0 &&
            double.IsFinite(Seconds) && Seconds > 0 && double.IsFinite(MiBps) &&
            ThermalChecks >= 2 && SensorService.IsValidTemperature(HighestC) && HighestC < ThermalLimit;
    }

    internal static Task<Result> RunAsync(IProgress<int>? progress, CancellationToken ct) =>
        GearWinCore.RunAsync(CoreWork.Benchmark, () => Task.Run(() =>
        {
            using var demand = SensorService.Subscribe();
            if (demand == null) throw new IOException(LanguageService.T("CpuBench_SensorRequired"));
            ct.ThrowIfCancellationRequested();
            string? before = CpuBenchmarkHistory.ProfileKey(MyDeviceService.GetCpu());
            var result = Measure(SensorService.GetCpuTemperatureCelsius, () => HomeDiskMetadataService.TopologyGeneration, progress, ct);
            ct.ThrowIfCancellationRequested();
            string? after = CpuBenchmarkHistory.ProfileKey(MyDeviceService.GetCpu());
            ct.ThrowIfCancellationRequested();
            return result with { ProfileKey = before != null && before == after ? before : null };
        }, ct), ct: ct);

    internal static Result Measure(Func<int?> sensor, Func<long> generation, IProgress<int>? progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        long topology = generation();
        var wall = Stopwatch.StartNew();
        var thermal = new BenchmarkThermalGuard(sensor, limit: ThermalLimit, requireKnown: true, stopKey: "CpuBench_ThermalStop");
        thermal.Check(ct, force: true);
        var buffer = new byte[BlockBytes];
        var expected = SHA256.HashData(buffer);
        Span<byte> digest = stackalloc byte[32];
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < Blocks; i++)
        {
            thermal.Check(ct, clock);
            if (wall.Elapsed > TimeSpan.FromSeconds(30) || topology != generation())
                throw new IOException(LanguageService.T("CpuBench_Interrupted"));
            SHA256.HashData(buffer, digest);
            if (!digest.SequenceEqual(expected)) throw new IOException(LanguageService.T("Adv_OpNotConfirmed"));
            if ((i + 1) % 8 == 0) progress?.Report(i + 1);
        }
        clock.Stop();
        thermal.Check(ct, force: true);
        if (topology != generation() || wall.Elapsed > TimeSpan.FromSeconds(30))
            throw new IOException(LanguageService.T("CpuBench_Interrupted"));
        var result = new Result(DateTimeOffset.UtcNow, topology, RuntimeInformation.ProcessArchitecture.ToString(),
            Environment.ProcessorCount, clock.Elapsed.TotalSeconds, thermal.Observation.Checks, thermal.Observation.HighestC!.Value);
        if (!result.Valid) throw new IOException(LanguageService.T("Adv_OpNotConfirmed"));
        return result;
    }

    // Same-view comparison uses the running topology generation. Archived
    // observations require matching reported CPU/runtime/OS profile instead.
    // Neither proves identical hardware serial, scheduling, load or power.
    internal static double? Compare(Result? previous, Result current)
    {
        if (previous == null || !previous.Valid || !current.Valid || previous.CapturedAtUtc >= current.CapturedAtUtc ||
            previous.Architecture != current.Architecture || previous.LogicalProcessors != current.LogicalProcessors) return null;
        if (previous.Archived || current.Archived)
        {
            if (!CpuBenchmarkHistory.ValidKey(current.ProfileKey) || previous.ProfileKey != current.ProfileKey) return null;
        }
        else if (previous.TopologyGeneration != current.TopologyGeneration ||
                 previous.ProfileKey != null && current.ProfileKey != null && previous.ProfileKey != current.ProfileKey)
            return null;
        double delta = (current.MiBps / previous.MiBps - 1) * 100;
        return double.IsFinite(delta) ? delta : null;
    }

    internal static void Export(string path, Result current, Result? previous, CancellationToken ct)
    {
        if (!current.Valid) throw new InvalidDataException("Invalid CPU benchmark.");
        double? change = Compare(previous, current);
        static object Map(Result r) => new { r.CapturedAtUtc, r.Architecture, r.LogicalProcessors, r.Seconds, r.MiBps, r.ThermalChecks, r.HighestC };
        LocalJsonReport.Save(path, new
        {
            schema = 1, exportedAtUtc = DateTimeOffset.UtcNow,
            protocol = Protocol, blockBytes = BlockBytes, blocks = Blocks, workers = 1,
            thermalLimitC = ThermalLimit,
            caveat = "Single-worker SHA-256 throughput only; actual implementation uses platform cryptography. CPU scheduling, load and power state are uncontrolled. Thermal checks occur at boundaries; not a whole-CPU, GPU or FPS score.",
            comparisonScope = change.HasValue ? previous!.Archived ? "matching reported local CPU/runtime/OS profile; not a unique device identity" : "same view and topology generation" : null,
            current = Map(current), previous = change.HasValue ? Map(previous!) : null, changePercent = change
        }, ct);
    }
}
