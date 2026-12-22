using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace OptimizerWpf.Services;

// Finite per-refresh observations of ordinary DXGI Present_Start events.
// No process identity, address, raw trace or timestamps are persisted.
internal sealed class GamePresentWindow
{
    internal const int MaxSamples = 4096;
    private readonly object _gate = new();
    private readonly List<double> _times = new();
    private ulong _chain;
    private bool _invalid;

    internal sealed record Observation(int? Rate, int Intervals, double? P50, double? P95, double? Maximum);

    internal static bool TryUnsigned(object? value, out ulong number)
    {
        switch (value)
        {
            case ulong u64: number = u64; return true;
            case uint u32: number = u32; return true;
            case long i64 when i64 >= 0: number = (ulong)i64; return true;
            case int i32 when i32 >= 0: number = (uint)i32; return true;
            case UIntPtr ptr: number = ptr.ToUInt64(); return true;
            default: number = 0; return false;
        }
    }

    internal void Invalidate() { lock (_gate) _invalid = true; }

    internal void Record(ulong chain, uint flags, double timestampMs)
    {
        if ((flags & 1u) != 0) return; // DXGI_PRESENT_TEST is not a real present request
        lock (_gate)
        {
            if (_invalid) return;
            if (chain == 0 || !double.IsFinite(timestampMs) || timestampMs < 0 ||
                _times.Count >= MaxSamples || (_times.Count > 0 &&
                    (_chain != chain || timestampMs <= _times[^1])))
            { _invalid = true; return; }
            _chain = chain;
            _times.Add(timestampMs);
        }
    }

    internal bool TryTake(long elapsedMs, out Observation? observation)
    {
        observation = null;
        if (!Monitor.TryEnter(_gate)) return false;
        double[] times;
        bool invalid;
        try
        {
            times = _times.ToArray();
            invalid = _invalid;
            _times.Clear(); _chain = 0; _invalid = false;
        }
        finally { Monitor.Exit(_gate); }
        if (invalid || elapsedMs is < 500 or > 15000 || times.Length == 0) return true;
        double span = times[^1] - times[0];
        // ETW delivery can be batched. Refuse a clearly mismatched
        // timestamp span rather than presenting it as a stable cadence.
        if (span > elapsedMs + 250) return true;
        int? rate = GameOverlayService.Rate(times.Length, elapsedMs);
        if (times.Length < 11 || span < elapsedMs * 0.5)
        { observation = new(rate, 0, null, null, null); return true; }
        var intervals = times.Zip(times.Skip(1), (a, b) => b - a).OrderBy(n => n).ToArray();
        double Quantile(double q) => intervals[(int)Math.Ceiling(q * intervals.Length) - 1];
        observation = new(rate, intervals.Length, Quantile(0.5), Quantile(0.95), intervals[^1]);
        return true;
    }
}
