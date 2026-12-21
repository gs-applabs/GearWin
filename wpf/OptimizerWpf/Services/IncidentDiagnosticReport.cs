using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace OptimizerWpf.Services;

// The exported view is an immutable observation, not a rescan or a diagnosis.
// No event text, process names, PIDs, file paths or persistent identifiers.
internal sealed record IncidentDiagnosticReport(
    DateTimeOffset CapturedAtUtc, bool SystemAvailable, bool ApplicationAvailable, bool LimitReached,
    int TotalObserved, int VisibleCount, IReadOnlyList<IncidentDiagnosticReport.Observation> Problems)
{
    internal sealed record Metric(string Kind, DateTimeOffset AtUtc, int? Percent, string? Scope,
        int? EarlierCount, int? EarlierMin, int? EarlierMax, double? EarlierMean, double? DifferencePoints);
    internal sealed record Observation(DateTimeOffset EventAtUtc, string Kind, string EvidenceSource,
        DateTimeOffset? EarlierInstallAtUtc, string? EarlierInstallKind, IReadOnlyList<Metric> Metrics,
        DateTimeOffset? ProcessSampleAtUtc, int? RetainedProcessCount);

    internal static IncidentDiagnosticReport Create(TimelineSnapshot source, IReadOnlyList<TimelineEntry> visible,
        IncidentObservationHistory.Snapshot history, IncidentReplayArchive.Document? archive, DateTimeOffset captured)
    {
        if (visible.Count > 1000 || visible.Any(e => !source.Entries.Contains(e)))
            throw new ArgumentException("Report rows must belong to the observed timeline.");
        var rows = new List<Observation>();
        foreach (var e in visible.Where(e => e.IsProblem))
        {
            var at = new DateTimeOffset(e.Time).ToUniversalTime();
            var replay = IncidentReplayArchive.Replay(history, archive, at);
            var metrics = replay.Evidence.Metrics.Select(metric =>
            {
                var prior = replay.Evidence.Baselines.FirstOrDefault(b => b.Metric == metric.Metric &&
                    string.Equals(b.Scope, metric.Scope, StringComparison.OrdinalIgnoreCase));
                // Only an ordinary drive letter is published as capacity scope.
                // Never export arbitrary labels that could contain a path.
                string? scope = metric.Scope?.TrimEnd('\\');
                if (scope is not { Length: 2 } || !char.IsAsciiLetter(scope[0]) || scope[1] != ':') scope = null;
                return new Metric(metric.Metric.ToString(), metric.At.ToUniversalTime(), metric.Percent, scope,
                    prior?.Count, prior?.Minimum, prior?.Maximum, prior?.Mean,
                    prior != null && metric.Percent.HasValue ? metric.Percent.Value - prior.Mean : null);
            }).ToArray();
            var batch = replay.Evidence.Processes;
            var earlier = e.Suspect is { IsProblem: false } candidate && candidate.Time < e.Time &&
                e.Time - candidate.Time <= HealthTimelineService.CorrelationWindow ? candidate : null;
            rows.Add(new(at, e.Kind.ToString(), replay.Archived ? "archive" :
                metrics.Length > 0 || batch != null ? "current-session" : "missing",
                earlier == null ? null : new DateTimeOffset(earlier.Time).ToUniversalTime(),
                earlier?.Kind.ToString(), Array.AsReadOnly(metrics), batch?.At.ToUniversalTime(), batch?.Processes.Count));
        }
        return new(captured.ToUniversalTime(), source.SystemAvailable, source.ApplicationAvailable, source.LimitReached,
            source.Entries.Count, visible.Count, rows.AsReadOnly());
    }

    internal void Save(string path, CancellationToken ct) => LocalJsonReport.Save(path, new
    {
        schema = 1, exportedAtUtc = DateTimeOffset.UtcNow,
        methodology = "Visible problem rows from the observed Event Log snapshot; nearest retained resource observations up to 60 seconds before event, descriptive earlier range 1–5 minutes before event with at least three distinct known samples. Previous installation is a temporal association, not a cause. Disk percentage is occupied capacity, not I/O. Process sample count is bounded and not attribution. Missing values are unknown; no process names, PIDs or event descriptions.",
        capturedAtUtc = CapturedAtUtc,
        coverage = new { SystemAvailable, ApplicationAvailable, LimitReached, TotalObserved, VisibleCount },
        problems = Problems
    }, ct, maxBytes: 2 * 1024 * 1024);
}
