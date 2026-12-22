using System;
using System.Collections.Generic;
using System.Linq;

namespace OptimizerWpf.Services;

// Session-only observations from existing visible refresh owners. No timer,
// new provider call, disk persistence or inferred cause. Each metric retains
// its own timestamp; a disk percentage is occupied capacity, not I/O activity.
internal enum IncidentMetric { Cpu, Gpu, Ram, DiskCapacity }
internal sealed record MetricObservation(DateTimeOffset At, IncidentMetric Metric, int? Percent, string? Scope);
internal sealed record ProcessObservation(int Pid, string Name, double WorkingSetMb);
internal sealed record ProcessObservationBatch(DateTimeOffset At, IReadOnlyList<ProcessObservation> Processes);
internal sealed record MetricBaseline(IncidentMetric Metric, string? Scope, int Count, int Minimum, int Maximum, double Mean);
internal sealed record IncidentEvidence(IReadOnlyList<MetricObservation> Metrics, ProcessObservationBatch? Processes)
{
    internal IReadOnlyList<MetricBaseline> Baselines { get; init; } = Array.Empty<MetricBaseline>();
}

internal static class IncidentObservationHistory
{
    internal const int MetricCapacity = 120;
    internal const int ProcessCapacity = 20;
    internal const int TopProcesses = 5;
    internal static readonly TimeSpan ReplayWindow = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan BaselineWindow = TimeSpan.FromMinutes(5);
    private static readonly State Shared = new();

    internal static void Record(IncidentMetric metric, int? percent, string? scope = null) =>
        Shared.Record(DateTimeOffset.UtcNow, metric, percent, scope);

    internal static void RecordProcesses(IEnumerable<ProcessRow> rows) =>
        Shared.RecordProcesses(DateTimeOffset.UtcNow, rows);

    internal static Snapshot Capture() => Shared.Capture();

    internal sealed record Snapshot(IReadOnlyList<MetricObservation> Metrics, IReadOnlyList<ProcessObservationBatch> ProcessBatches)
    {
        internal IncidentEvidence Before(DateTimeOffset eventAt)
        {
            bool InWindow(DateTimeOffset at) => at <= eventAt && eventAt - at <= ReplayWindow;
            // A timestamp does not order simultaneous observations. Do not
            // pick a conflicting value or drive by enumeration order. Keep
            // the observed timestamp but represent ambiguity as unknown.
            var metrics = Metrics.Where(m => InWindow(m.At)).GroupBy(m => m.Metric)
                .Select(g =>
                {
                    var latest = g.Max(m => m.At);
                    var candidates = g.Where(m => m.At == latest).ToArray();
                    var scopes = candidates.Select(m => m.Scope).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    var values = candidates.Select(m => m.Percent).Distinct().ToArray();
                    return new MetricObservation(latest, g.Key,
                        scopes.Length == 1 && values.Length == 1 ? values[0] : null,
                        scopes.Length == 1 ? scopes[0] : null);
                }).OrderBy(m => m.Metric).ToArray();
            var processes = ProcessBatches.Where(p => InWindow(p.At)).OrderByDescending(p => p.At).FirstOrDefault();
            // Earlier retained observations are descriptive, not a normative
            // baseline. Never mix disk scopes, future data or unknown values.
            var baselines = new List<MetricBaseline>();
            foreach (var metric in metrics.Where(m => m.Percent.HasValue))
            {
                var samples = Metrics.Where(m => m.Metric == metric.Metric &&
                        string.Equals(m.Scope, metric.Scope, StringComparison.OrdinalIgnoreCase) &&
                        m.At < eventAt && eventAt - m.At > ReplayWindow && eventAt - m.At <= BaselineWindow)
                    .GroupBy(m => m.At).Select(g => g.Select(m => m.Percent).Distinct().ToArray())
                    .Where(values => values.Length == 1 && values[0].HasValue).Select(values => values[0]!.Value).ToArray();
                if (samples.Length >= 3)
                    baselines.Add(new(metric.Metric, metric.Scope, samples.Length, samples.Min(), samples.Max(), samples.Average()));
            }
            return new(metrics, processes) { Baselines = baselines.ToArray() };
        }
    }

    internal sealed class State
    {
        private readonly object Gate = new();
        private readonly Dictionary<IncidentMetric, Queue<MetricObservation>> _metrics = new();
        private readonly Queue<ProcessObservationBatch> _processes = new();

        internal void Record(DateTimeOffset at, IncidentMetric metric, int? percent, string? scope = null)
        {
            if (!Enum.IsDefined(metric)) return;
            if (metric == IncidentMetric.DiskCapacity && string.IsNullOrWhiteSpace(scope)) return;
            if (scope != null && scope.Length > 64) return;
            lock (Gate)
            {
                if (!_metrics.TryGetValue(metric, out var queue))
                    _metrics.Add(metric, queue = new Queue<MetricObservation>(MetricCapacity));
                if (queue.Count == MetricCapacity) queue.Dequeue();
                queue.Enqueue(new(at, metric, percent is >= 0 and <= 100 ? percent : null,
                    metric == IncidentMetric.DiskCapacity ? scope : null));
            }
        }

        internal void RecordProcesses(DateTimeOffset at, IEnumerable<ProcessRow> rows)
        {
            var top = rows.Where(p => p.Pid >= 0 && !string.IsNullOrWhiteSpace(p.Name)
                    && double.IsFinite(p.WorkingSetMb) && p.WorkingSetMb >= 0)
                .OrderByDescending(p => p.WorkingSetMb).ThenBy(p => p.Pid).Take(TopProcesses)
                .Select(p => new ProcessObservation(p.Pid, p.Name.Length <= 128 ? p.Name : p.Name[..128], p.WorkingSetMb)).ToArray();
            lock (Gate)
            {
                if (_processes.Count == ProcessCapacity) _processes.Dequeue();
                _processes.Enqueue(new(at, top));
            }
        }

        internal Snapshot Capture()
        {
            lock (Gate) return new(_metrics.Values.SelectMany(q => q).ToArray(), _processes.ToArray());
        }
    }
}
