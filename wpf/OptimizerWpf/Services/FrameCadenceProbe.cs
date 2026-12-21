using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace OptimizerWpf.Services;

// Actual WPF Rendering callback arrival intervals, not GPU timestamps,
// swap-chain presents, display refresh rate or game FPS.
internal static class FrameCadenceProbe
{
    internal const int WindowMs = 5000;
    internal const int MaxSamples = 4096;
    internal sealed record Context(int RenderTier, string RenderMode, double WindowWidthDip, double WindowHeightDip,
        double DpiX, double DpiY)
    {
        internal bool Valid => RenderTier is >= 0 and <= 2 && !string.IsNullOrWhiteSpace(RenderMode) &&
            double.IsFinite(WindowWidthDip) && WindowWidthDip > 0 && double.IsFinite(WindowHeightDip) && WindowHeightDip > 0 &&
            double.IsFinite(DpiX) && DpiX > 0 && double.IsFinite(DpiY) && DpiY > 0;
    }

    internal sealed record Result(DateTimeOffset CapturedAtUtc, Context Context, int Intervals,
        double ObservedMs, double WallMs, double MedianMs, double P95Ms, double MaxMs)
    {
        internal bool Valid => CapturedAtUtc != default && Context.Valid && Intervals is >= 10 and < MaxSamples &&
            ObservedMs is >= 4000 and <= WindowMs && WallMs is >= WindowMs - 50 and <= WindowMs + 1000 && ObservedMs <= WallMs &&
            double.IsFinite(MedianMs) && MedianMs > 0 && double.IsFinite(P95Ms) && P95Ms >= MedianMs &&
            double.IsFinite(MaxMs) && MaxMs >= P95Ms && MaxMs <= ObservedMs;
    }

    internal sealed class Sampler
    {
        private readonly List<double> _arrival = new();
        private long? _lastRender;
        private bool _invalid;

        internal void Record(long renderTicks, double elapsedMs)
        {
            if (_invalid) return;
            if (renderTicks == _lastRender) return; // same WPF frame may raise more than one callback
            if (renderTicks < 0 || !double.IsFinite(elapsedMs) || elapsedMs < 0 || elapsedMs > WindowMs ||
                _lastRender.HasValue && renderTicks < _lastRender.Value ||
                _arrival.Count > 0 && elapsedMs <= _arrival[^1] || _arrival.Count >= MaxSamples)
            { _invalid = true; return; }
            _lastRender = renderTicks;
            _arrival.Add(elapsedMs);
        }

        internal Result? Finish(DateTimeOffset at, Context context, double wallMs)
        {
            if (_invalid || _arrival.Count < 11) return null;
            var intervals = _arrival.Zip(_arrival.Skip(1), (a, b) => b - a).OrderBy(n => n).ToArray();
            double Quantile(double q) => intervals[(int)Math.Ceiling(q * intervals.Length) - 1];
            var result = new Result(at.ToUniversalTime(), context, intervals.Length,
                _arrival[^1] - _arrival[0], wallMs, Quantile(0.5), Quantile(0.95), intervals[^1]);
            return result.Valid ? result : null;
        }
    }

    // Only same-view, matching context comparison of observed callback p95.
    internal static double? Compare(Result? previous, Result current)
    {
        if (previous == null || !previous.Valid || !current.Valid || previous.Context != current.Context ||
            previous.CapturedAtUtc >= current.CapturedAtUtc) return null;
        double delta = (current.P95Ms / previous.P95Ms - 1) * 100;
        return double.IsFinite(delta) ? delta : null;
    }

    internal static void Export(string path, Result current, Result? previous, CancellationToken ct)
    {
        if (!current.Valid) throw new System.IO.InvalidDataException("Invalid WPF cadence observation.");
        double? change = Compare(previous, current);
        LocalJsonReport.Save(path, new
        {
            schema = 1, exportedAtUtc = DateTimeOffset.UtcNow,
            protocol = "wpf-rendering-distinct-callback-arrival-v1", requestedWindowMs = WindowMs,
            sampleLimit = MaxSamples, percentile = "nearest rank",
            caveat = "UI-thread callback arrival intervals, no controlled rendering workload. WPF tier is capability metadata, not an adapter identity or confirmed GPU execution. Not game FPS, swap-chain timing, display presentation or GPU throughput.",
            current, previous = change.HasValue ? previous : null, p95ChangePercent = change
        }, ct);
    }
}
