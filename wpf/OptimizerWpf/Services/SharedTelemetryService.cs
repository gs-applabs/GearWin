using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// On-demand, memory-only telemetry. No independent timer and no GPU counters
// unless a visible Home or active gaming widget is consuming them. Bulk samples
// retain managed values only, not a native counter handle per process.
internal static class SharedTelemetryService
{
    private static readonly object Gate = new();
    private static readonly object CounterGate = new();
    private static int _consumers;
    private static int _generation;
    private static bool _stopped;
    private static Dictionary<string, CounterSample>? _previous;
    private static long _counterCreated;
    private static long _lastSampleAt;
    private static int? _lastGpu;
    private static Task<int?>? _inFlight;
    private static int _inFlightGeneration;
    private static int _counterGeneration;
    private static long _counterFailureAt;
    private static int _failureGeneration = -1;
    private const long CounterFailureBackoffMs = 5000;
    private static int _releasePending;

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
            // Native disposal must not block a dispatcher during navigation.
            ScheduleRelease();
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
            long now = Environment.TickCount64;
            if (ShouldDeferCounterRetry(now, _generation, Volatile.Read(ref _failureGeneration), Interlocked.Read(ref _counterFailureAt)))
                return Task.FromResult<int?>(null);
            if (_lastSampleAt != 0 && IsFresh(now, _lastSampleAt, 1500))
                return Task.FromResult(_lastGpu);
            int generation = _generation;
            _inFlightGeneration = generation;
            return _inFlight = Task.Run(() => SampleGpuSafely(generation));
        }
    }

    internal static bool CounterRetryDue(long now, long failedAt) =>
        failedAt == 0 || !IsFresh(now, failedAt, CounterFailureBackoffMs);

    internal static bool ShouldDeferCounterRetry(long now, int generation, int failedGeneration, long failedAt) =>
        generation == failedGeneration && !CounterRetryDue(now, failedAt);

    internal static bool NeedsCounterRenewal(bool hasCounters, int counterGeneration, int generation, long now, long created) =>
        !hasCounters || counterGeneration != generation || created == 0 || !IsFresh(now, created, 30000);

    private static void RecordCounterFailure(int generation, long at)
    {
        Interlocked.Exchange(ref _counterFailureAt, at);
        Volatile.Write(ref _failureGeneration, generation);
    }

    private static int? SampleGpuSafely(int generation)
    {
        try { return SampleGpu(generation); }
        catch (Exception ex)
        {
            // Unexpected native/provider failure must not fault every consumer
            // or immediately admit another expensive counter worker.
            Trace.TraceWarning("GPU sampling failed: " + ex.GetType().Name);
            lock (CounterGate)
            {
                DisposeCounters();
                RecordCounterFailure(generation, Environment.TickCount64);
                lock (Gate)
                    if (generation == _generation)
                    {
                        _lastGpu = null;
                        _lastSampleAt = Environment.TickCount64;
                    }
            }
            return null;
        }
    }

    private static int? SampleGpu(int generation)
    {
        lock (CounterGate)
        {
            lock (Gate)
                if (_stopped || _consumers == 0 || generation != _generation) return null;
            int? value = null;
            var now = Environment.TickCount64;
            // A disappearing engine can make every sample fail while games
            // launch/exit. Bound costly PDH reconstruction; a new demand or
            // topology generation may retry immediately.
            if (_counterGeneration != generation) RecordCounterFailure(generation, 0);
            if (!CounterRetryDue(now, _counterFailureAt))
            {
                lock (Gate)
                    if (!_stopped && _consumers > 0 && generation == _generation)
                    {
                        _lastGpu = null;
                        _lastSampleAt = now;
                    }
                return null;
            }
            // A single bulk category read supplies the current sample. Keep the
            // preceding sample only within the same demand/topology generation.
            if (NeedsCounterRenewal(_previous != null, _counterGeneration, generation, now, _counterCreated))
                DisposeCounters();
            _counterGeneration = generation;
            var current = GpuAdapterService.ReadCategory("GPU Engine", "Utilization Percentage");
            var sampledAt = Environment.TickCount64;
            if (current.Count == 0)
            {
                DisposeCounters();
                RecordCounterFailure(generation, sampledAt);
            }
            else
            {
                // A long or interrupted provider read must not bridge stale samples.
                if (!NeedsCounterRenewal(_previous != null, _counterGeneration, generation, sampledAt, _counterCreated))
                    value = GpuInfoService.UsageFromSamples(_previous!, current);
                _previous = current;
                _counterCreated = sampledAt;
                // New/retired instances may have no shared baseline. Keep the new
                // baseline and report unknown until another sample, not a false 0%.
                RecordCounterFailure(generation, 0);
            }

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

    private static void DisposeCounters()
    {
        _previous = null;
        _counterCreated = 0;
    }

    // Rapid navigation must not enqueue unbounded disposal workers behind a slow GPU driver.
    private static void ScheduleRelease()
    {
        if (Interlocked.CompareExchange(ref _releasePending, 1, 0) != 0) return;
        _ = Task.Run(() =>
        {
            try { ReleaseIfUnused(); }
            finally
            {
                Interlocked.Exchange(ref _releasePending, 0);
                // Recheck demand after clearing the flag, without scheduling redundant
                // work when counters were already released.
                bool retry;
                lock (CounterGate)
                {
                    lock (Gate) retry = (_stopped || _consumers == 0) && _counterCreated != 0;
                }
                if (retry) ScheduleRelease();
            }
        });
    }

    private static void ReleaseIfUnused()
    {
        lock (CounterGate)
        {
            lock (Gate) if (!_stopped && _consumers > 0) return;
            DisposeCounters();
        }
    }

    internal static void Stop()
    {
        lock (Gate) { _stopped = true; _generation++; _lastGpu = null; _lastSampleAt = 0; }
        // Never block exit on a potentially stalled vendor/PDH counter.
        ScheduleRelease();
    }
}
