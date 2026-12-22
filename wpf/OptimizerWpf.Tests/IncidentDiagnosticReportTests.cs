using System;
using System.IO;
using System.Linq;
using System.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class IncidentDiagnosticReportTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("gw-incident-report-").FullName;
    private static readonly DateTimeOffset T = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    public void Dispose() => Directory.Delete(_root, true);
    private static TimelineEntry Event(TimelineKind kind, int offset = 0) => new(T.AddSeconds(offset).UtcDateTime, kind, "private-event-text");

    [Fact]
    public void ExportPreservesVisibleEvidenceAndUnknownCoverageWithoutSensitiveNames()
    {
        var problem = Event(TimelineKind.Bsod) with { Suspect = Event(TimelineKind.Install, -100) };
        var other = Event(TimelineKind.AppCrash, -1000);
        var source = new TimelineSnapshot(new[] { problem, other }, true, false) { LimitReached = true };
        var state = new IncidentObservationHistory.State();
        state.Record(T.AddMinutes(-4), IncidentMetric.Cpu, 10);
        state.Record(T.AddMinutes(-3), IncidentMetric.Cpu, 20);
        state.Record(T.AddMinutes(-2), IncidentMetric.Cpu, 30);
        state.Record(T.AddSeconds(-5), IncidentMetric.Cpu, 60);
        state.Record(T.AddSeconds(-4), IncidentMetric.Gpu, null);
        var history = state.Capture();
        var report = IncidentDiagnosticReport.Create(source, new[] { problem }, history, null, T);
        var observed = Assert.Single(report.Problems);
        Assert.Equal("current-session", observed.EvidenceSource);
        Assert.Equal(40d, observed.Metrics.Single(m => m.Kind == "Cpu").DifferencePoints);
        Assert.Null(observed.Metrics.Single(m => m.Kind == "Gpu").Percent);
        Assert.Equal("Install", observed.EarlierInstallKind);
        Assert.False(report.ApplicationAvailable);
        Assert.True(report.LimitReached);
        var path = Path.Combine(_root, "report.json");
        report.Save(path, default);
        var text = File.ReadAllText(path);
        Assert.DoesNotContain("private-event-text", text);
        Assert.Contains("not a cause", text);
        Assert.Contains("current-session", text);
        Assert.Throws<IOException>(() => report.Save(path, default));
        Assert.Equal(text, File.ReadAllText(path));
    }

    [Fact]
    public void MissingHistoryAndFilteredRowsNeverInventMeasurements()
    {
        var problem = Event(TimelineKind.AppCrash);
        var source = new TimelineSnapshot(new[] { problem }, false, true);
        var history = new IncidentObservationHistory.State().Capture();
        var report = IncidentDiagnosticReport.Create(source, new[] { problem }, history, null, T);
        var row = Assert.Single(report.Problems);
        Assert.Equal("missing", row.EvidenceSource);
        Assert.Empty(row.Metrics);
        Assert.Null(row.ProcessSampleAtUtc);
        Assert.Throws<ArgumentException>(() => IncidentDiagnosticReport.Create(source,
            new[] { Event(TimelineKind.Bsod) }, history, null, T));
        Assert.Empty(IncidentDiagnosticReport.Create(source, Array.Empty<TimelineEntry>(), history, null, T).Problems);
    }

    [Fact]
    public void ConflictingRetainedSamplesExportUnknown()
    {
        var problem = Event(TimelineKind.Bsod);
        var state = new IncidentObservationHistory.State();
        state.Record(T.AddSeconds(-2), IncidentMetric.Cpu, 30);
        state.Record(T.AddSeconds(-2), IncidentMetric.Cpu, 90);
        var report = IncidentDiagnosticReport.Create(new(new[] { problem }, true, true),
            new[] { problem }, state.Capture(), null, T);
        var row = Assert.Single(report.Problems);
        Assert.Equal("current-session", row.EvidenceSource);
        var metric = Assert.Single(row.Metrics);
        Assert.Null(metric.Percent);
        Assert.Null(metric.DifferencePoints);
    }

    [Fact]
    public void CancelledExportCreatesNoReport()
    {
        var problem = Event(TimelineKind.Unexpected);
        var report = IncidentDiagnosticReport.Create(new(new[] { problem }, true, true),
            new[] { problem }, new IncidentObservationHistory.State().Capture(), null, T);
        Assert.Throws<OperationCanceledException>(() => report.Save(Path.Combine(_root, "report.json"), new CancellationToken(true)));
        Assert.Empty(Directory.GetFiles(_root));
    }
}
