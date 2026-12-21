using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace OptimizerWpf.Services;

internal sealed record BenchmarkThermalObservation(int Checks, int Known, int? HighestC)
{
    internal bool Valid => Checks > 0 && Known >= 0 && Known <= Checks &&
        (Known == 0 ? HighestC == null : HighestC.HasValue && SensorService.IsValidTemperature(HighestC.Value) &&
            HighestC.Value < StorageTemperatureService.CriticalTemperatureC);
}

// Only called during an explicitly requested workload, at safe I/O boundaries.
// Missing telemetry is unknown, not a temperature of zero or verified safety.
internal sealed class BenchmarkThermalGuard
{
    internal const long IntervalMs = 3000;
    private readonly Func<int?> _read;
    private readonly Func<long> _clock;
    private long? _last;
    private int _checks, _known;
    private int? _highest;
    private readonly int _limit;
    private readonly bool _requireKnown;
    private readonly string _stopKey;
    private readonly string _requiredKey;
    internal BenchmarkThermalGuard(Func<int?> read, Func<long>? clock = null,
        int limit = StorageTemperatureService.CriticalTemperatureC, bool requireKnown = false,
        string stopKey = "Benchmark_ThermalStop", string requiredKey = "CpuBench_SensorRequired")
    {
        _read = read;
        _clock = clock ?? (() => Environment.TickCount64);
        _limit = limit;
        _requireKnown = requireKnown;
        _stopKey = stopKey;
        _requiredKey = requiredKey;
    }

    internal BenchmarkThermalObservation Observation => new(_checks, _known, _highest);

    internal void Check(CancellationToken ct, Stopwatch? workload = null, bool force = false)
    {
        ct.ThrowIfCancellationRequested();
        long now = _clock();
        if (!force && _last is long last && now >= last && now - last < IntervalMs) return;
        bool running = workload?.IsRunning == true;
        if (running) workload!.Stop();
        try
        {
            int? reading = _read();
            _last = _clock();
            ct.ThrowIfCancellationRequested();
            _checks++;
            if (reading is not int value || !SensorService.IsValidTemperature(value))
            {
                if (_requireKnown) throw new IOException(LanguageService.T(_requiredKey));
                return;
            }
            _known++;
            _highest = Math.Max(_highest ?? value, value);
            if (value >= _limit)
                throw new IOException(string.Format(LanguageService.T(_stopKey), value, _limit));
        }
        finally { if (running) workload!.Start(); }
    }
}
