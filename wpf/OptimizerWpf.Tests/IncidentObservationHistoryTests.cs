using System;
using System.Linq;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public sealed class IncidentObservationHistoryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ReplayNeverUsesFutureOrStaleSamplesAndPreservesUnknown()
    {
        var state = new IncidentObservationHistory.State();
        state.Record(T0.AddSeconds(-61), IncidentMetric.Ram, 90);
        state.Record(T0.AddSeconds(-40), IncidentMetric.Cpu, 70);
        state.Record(T0.AddSeconds(-5), IncidentMetric.Cpu, null);
        state.Record(T0.AddSeconds(1), IncidentMetric.Cpu, 99);
        state.Record(T0.AddSeconds(-60), IncidentMetric.Gpu, 0);
        var evidence = state.Capture().Before(T0);
        Assert.Equal(2, evidence.Metrics.Count);
        Assert.Null(evidence.Metrics.Single(m => m.Metric == IncidentMetric.Cpu).Percent);
        Assert.Equal(0, evidence.Metrics.Single(m => m.Metric == IncidentMetric.Gpu).Percent);
        Assert.Null(evidence.Processes);
    }

    [Fact]
    public void LatestConflictingValuesRemainUnknownInEitherOrderAndHaveNoChartBar()
    {
        foreach (bool reversed in new[] { false, true })
        {
            var state = new IncidentObservationHistory.State();
            state.Record(T0.AddSeconds(-10), IncidentMetric.Cpu, 25);
            foreach (int value in reversed ? new[] { 70, 30 } : new[] { 30, 70 })
                state.Record(T0.AddSeconds(-2), IncidentMetric.Cpu, value);
            var replay = state.Capture().Before(T0);
            var row = Assert.Single(replay.Metrics);
            Assert.Equal(T0.AddSeconds(-2), row.At);
            Assert.Null(row.Percent);
            Assert.Empty(replay.Baselines);
            Assert.Empty(OptimizerWpf.Views.HealthTimelineWindow.BuildMetricVisuals(replay));
            Assert.Contains("—", OptimizerWpf.Views.HealthTimelineWindow.ReplayText(replay));
        }
    }

    [Fact]
    public void SimultaneousDriveScopesAreNotMergedAndIdenticalObservationsRemainKnown()
    {
        var state = new IncidentObservationHistory.State();
        state.Record(T0.AddSeconds(-2), IncidentMetric.DiskCapacity, 20, "C:");
        state.Record(T0.AddSeconds(-2), IncidentMetric.DiskCapacity, 20, "D:");
        state.Record(T0.AddSeconds(-2), IncidentMetric.Gpu, 0);
        state.Record(T0.AddSeconds(-2), IncidentMetric.Gpu, 0);
        var replay = state.Capture().Before(T0);
        var disk = replay.Metrics.Single(m => m.Metric == IncidentMetric.DiskCapacity);
        Assert.Null(disk.Scope);
        Assert.Null(disk.Percent);
        Assert.Equal(0, replay.Metrics.Single(m => m.Metric == IncidentMetric.Gpu).Percent);
        Assert.Single(OptimizerWpf.Views.HealthTimelineWindow.BuildMetricVisuals(replay));
    }

    [Fact]
    public void DiskScopeIsRequiredAndLatestObservedDriveIsRetained()
    {
        var state = new IncidentObservationHistory.State();
        state.Record(T0.AddSeconds(-5), IncidentMetric.DiskCapacity, 20, "C:");
        state.Record(T0.AddSeconds(-2), IncidentMetric.DiskCapacity, 80, "D:");
        state.Record(T0, IncidentMetric.DiskCapacity, 99);
        var disk = Assert.Single(state.Capture().Before(T0).Metrics);
        Assert.Equal("D:", disk.Scope);
        Assert.Equal(80, disk.Percent);
    }

    [Fact]
    public void RetentionIsBoundedAndSnapshotsAreIndependentOfNewWrites()
    {
        var state = new IncidentObservationHistory.State();
        for (int i = 0; i < 500; i++)
            state.Record(T0.AddSeconds(i), IncidentMetric.Cpu, i % 101);
        var snapshot = state.Capture();
        Assert.Equal(IncidentObservationHistory.MetricCapacity, snapshot.Metrics.Count);
        Assert.Equal(T0.AddSeconds(380), snapshot.Metrics[0].At);
        state.Record(T0.AddSeconds(500), IncidentMetric.Cpu, 88);
        Assert.Equal(T0.AddSeconds(380), snapshot.Metrics[0].At);
        Assert.Empty(snapshot.Before(T0).Metrics);
    }

    [Fact]
    public void ProcessReplayKeepsOnlyObservedTopWorkingSetsBeforeEvent()
    {
        var state = new IncidentObservationHistory.State();
        var rows = Enumerable.Range(1, 10).Select(i => new ProcessRow(i, "fixture" + i, i * 10, false));
        for (int i = 0; i < 25; i++) state.RecordProcesses(T0.AddSeconds(i - 25), rows);
        state.RecordProcesses(T0.AddSeconds(1), new[] { new ProcessRow(999, "future", 999, false) });
        var snapshot = state.Capture();
        Assert.Equal(IncidentObservationHistory.ProcessCapacity, snapshot.ProcessBatches.Count);
        var batch = snapshot.Before(T0).Processes!;
        Assert.Equal(T0.AddSeconds(-1), batch.At);
        Assert.Equal(new[] { 10, 9, 8, 7, 6 }, batch.Processes.Select(p => p.Pid));
    }

    [Fact]
    public void EarlierRangeUsesDistinctKnownSamplesOutsideIncidentWindow()
    {
        var state = new IncidentObservationHistory.State();
        state.Record(T0.AddMinutes(-4), IncidentMetric.Cpu, 10);
        state.Record(T0.AddMinutes(-3), IncidentMetric.Cpu, 20);
        state.Record(T0.AddMinutes(-3), IncidentMetric.Cpu, 20);
        state.Record(T0.AddMinutes(-2), IncidentMetric.Cpu, 30);
        state.Record(T0.AddSeconds(-80), IncidentMetric.Cpu, null);
        state.Record(T0.AddMinutes(-6), IncidentMetric.Cpu, 99);
        state.Record(T0.AddSeconds(-30), IncidentMetric.Cpu, 100);
        state.Record(T0.AddSeconds(1), IncidentMetric.Cpu, 99);
        var baseline = Assert.Single(state.Capture().Before(T0).Baselines);
        Assert.Equal(3, baseline.Count);
        Assert.Equal(10, baseline.Minimum);
        Assert.Equal(30, baseline.Maximum);
        Assert.Equal(20d, baseline.Mean);
    }

    [Fact]
    public void RangeDoesNotMixDriveScopesOrAmbiguousSamples()
    {
        var state = new IncidentObservationHistory.State();
        state.Record(T0.AddMinutes(-4), IncidentMetric.DiskCapacity, 20, "C:");
        state.Record(T0.AddMinutes(-3), IncidentMetric.DiskCapacity, 30, "C:");
        state.Record(T0.AddMinutes(-2), IncidentMetric.DiskCapacity, 60, "D:");
        state.Record(T0.AddMinutes(-2), IncidentMetric.DiskCapacity, 70, "D:");
        state.Record(T0.AddSeconds(-2), IncidentMetric.DiskCapacity, 80, "D:");
        Assert.Empty(state.Capture().Before(T0).Baselines);
    }


    [Fact]
    public void IncidentChartUsesAbsolutePercentAndActualEarlierRange()
    {
        var state = new IncidentObservationHistory.State();
        state.Record(T0.AddMinutes(-4), IncidentMetric.Cpu, 10);
        state.Record(T0.AddMinutes(-3), IncidentMetric.Cpu, 20);
        state.Record(T0.AddMinutes(-2), IncidentMetric.Cpu, 30);
        state.Record(T0.AddSeconds(-5), IncidentMetric.Cpu, 80);
        state.Record(T0.AddSeconds(-5), IncidentMetric.Gpu, 0);
        state.Record(T0.AddSeconds(-5), IncidentMetric.Ram, null);
        var rows = OptimizerWpf.Views.HealthTimelineWindow.BuildMetricVisuals(state.Capture().Before(T0));
        Assert.Equal(2, rows.Count);
        Assert.Equal(80, rows[0].Percent);
        Assert.Equal(10d, rows[0].BeforeRange.Value);
        Assert.Equal(20d, rows[0].Range.Value);
        Assert.Equal(70d, rows[0].AfterRange.Value);
        Assert.Equal(System.Windows.Visibility.Visible, rows[0].BaselineVisibility);
        Assert.Equal(0, rows[1].Percent);
        Assert.Equal(System.Windows.Visibility.Collapsed, rows[1].BaselineVisibility);
    }

    [Fact]
    public void IncidentChartDoesNotInventRangeWidthOrBorrowAnotherDiskBaseline()
    {
        var state = new IncidentObservationHistory.State();
        foreach (int minute in new[] { 4, 3, 2 })
        {
            state.Record(T0.AddMinutes(-minute), IncidentMetric.Cpu, 40);
            state.Record(T0.AddMinutes(-minute), IncidentMetric.DiskCapacity, 20, "C:");
        }
        state.Record(T0.AddSeconds(-5), IncidentMetric.Cpu, 50);
        state.Record(T0.AddSeconds(-5), IncidentMetric.DiskCapacity, 90, "D:");
        var rows = OptimizerWpf.Views.HealthTimelineWindow.BuildMetricVisuals(state.Capture().Before(T0));
        Assert.Equal(0d, rows[0].Range.Value);
        Assert.Equal(System.Windows.Visibility.Visible, rows[0].BaselineVisibility);
        Assert.NotEmpty(rows[0].BaselineLabel);
        Assert.Equal(System.Windows.Visibility.Collapsed, rows[1].BaselineVisibility);
    }

    [Fact]
    public void MissingReplayIsExplicitInsteadOfInventingMeasurements()
    {
        var evidence = new IncidentObservationHistory.State().Capture().Before(T0);
        Assert.Equal(LanguageService.T("Timeline_ReplayMissing"),
            OptimizerWpf.Views.HealthTimelineWindow.ReplayText(evidence));
    }
}
