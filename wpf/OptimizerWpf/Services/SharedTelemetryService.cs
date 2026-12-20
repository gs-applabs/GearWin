using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// On-demand, memory-only telemetry. No independent timer and no GPU counters
// unless a visible Home or active gaming widget is consuming them.
internal static class SharedTelemetryService
{
    private static readonly object Gate = new();
    private static readonly object CounterGate = new();
    private static int _consumers;
    private static int _generation;
    private static bool _stopped;
    private static Dictionary<string, CounterSample>? _previous;
    private static long _previousAt;
    private static long _lastSampleAt;
    private static int? _lastGpu;
    private static Task<int?>? _inFlight;
    private static int _inFlightGeneration;
    private static int _previousGeneration;

    private sealed class Consumer : IDisposable
    {
        private int _released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return;
            lock (Gate)
            {
                if (--_consumers != 0) return;
                _generation++;
                _lastGpu = null;
                _lastSampleAt = 0;
            }
        }
    }

    internal static IDisposable? SubscribeGpu()
    {
        lock (Gate)
        {
            if (_stopped) return null;
            _consumers++;
            return new Consumer();
        }
    }

    // Counters sampled before sleep are not comparable with the next sample.
    internal static void Invalidate()
    {
        lock (Gate)
        {
            _generation++;
            _lastGpu = null;
            _lastSampleAt = 0;
        }
    }

    internal static bool IsFresh(long now, long then, long ttl) => now >= then && now - then < ttl;

    internal static Task<int?> ReadGpuAsync()
    {
        lock (Gate)
        {
            if (_stopped || _consumers == 0) return Task.FromResult<int?>(null);
            if (_inFlight is { IsCompleted: false })
                return _inFlightGeneration == _generation ? _inFlight : Task.FromResult<int?>(null);
            if (_lastSampleAt != 0 && IsFresh(Environment.TickCount64, _lastSampleAt, 1500))
                return Task.FromResult(_lastGpu);
            int generation = _generation;
            _inFlightGeneration = generation;
            return _inFlight = Task.Run(() => SampleGpu(generation));
        }
    }

    private static int? SampleGpu(int generation)
    {
        lock (CounterGate)
        {
            lock (Gate)
                if (_stopped || _consumers == 0 || generation != _generation) return null;
            // One bulk read per sample, no handle per process. The first read after a gap is only the baseline.
            var current = GpuAdapterService.ReadCategory("GPU Engine", "Utilization Percentage");
            var now = Environment.TickCount64;
            int? value = _previous != null && _previousGeneration == generation && IsFresh(now, _previousAt, 30000)
                ? GpuInfoService.UsageFromSamples(_previous, current) : null;
            _previous = current;
            _previousAt = now;
            _previousGeneration = generation;

            lock (Gate)
            {
                if (!_stopped && _consumers > 0 && generation == _generation)
                {
                    _lastGpu = value;
                    _lastSampleAt = Environment.TickCount64;
                    return value;
                }
            }
            return null;
        }
    }

    internal static void Stop()
    {
        lock (Gate) { _stopped = true; _generation++; }
    }
}
