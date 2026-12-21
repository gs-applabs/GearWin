using System;
using System.IO;
using System.Linq;
using System.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class IncidentReplayArchiveTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("gw-incident-archive-").FullName;
    private string Store => Path.Combine(_root, "archive.json");
    private static readonly DateTimeOffset T = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static IncidentObservationHistory.Snapshot Sample(DateTimeOffset at, IncidentMetric metric, int percent)
    {
        var state = new IncidentObservationHistory.State();
        state.Record(at, metric, percent);
        return state.Capture();
    }
    private static IncidentObservationHistory.Snapshot Empty => new IncidentObservationHistory.State().Capture();
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void SavedSessionReplaysAfterReloadWithoutMixingSessions()
    {
        IncidentReplayArchive.SaveUnderLease(Store, Guid.NewGuid(), Sample(T.AddSeconds(-20), IncidentMetric.Cpu, 50), 7, T);
        var data = IncidentReplayArchive.SaveUnderLease(Store, Guid.NewGuid(), Sample(T.AddSeconds(-10), IncidentMetric.Gpu, 60), 7, T);
        Assert.Equal(2, data.Sessions.Length);
        var replay = IncidentReplayArchive.Replay(Empty, data, T);
        Assert.True(replay.Archived);
        Assert.Equal(IncidentMetric.Gpu, Assert.Single(replay.Evidence.Metrics).Metric);
        var live = IncidentReplayArchive.Replay(Sample(T.AddSeconds(-5), IncidentMetric.Ram, 70), data, T);
        Assert.False(live.Archived);
        Assert.Equal(IncidentMetric.Ram, Assert.Single(live.Evidence.Metrics).Metric);
    }

    [Fact]
    public void RetentionRemovesExpiredObservationsOnlyOnExplicitSave()
    {
        var id = Guid.NewGuid();
        var first = IncidentReplayArchive.SaveUnderLease(Store, id, Sample(T.AddDays(-2), IncidentMetric.Cpu, 50), 7, T);
        Assert.Single(first.Sessions);
        var original = File.ReadAllText(Store);
        Assert.Empty(IncidentReplayArchive.Retain(first, T, 1).Sessions);
        Assert.Equal(original, File.ReadAllText(Store));
        var saved = IncidentReplayArchive.SaveUnderLease(Store, id, Sample(T, IncidentMetric.Cpu, 60), 1, T);
        Assert.Equal(1, saved.RetentionDays);
        Assert.Equal(60, Assert.Single(Assert.Single(saved.Sessions).Metrics).Percent);
    }

    [Fact]
    public void RetainsAtMostEightSessionsAndDeduplicatesWithinOne()
    {
        for (int i = 0; i < 10; i++)
            IncidentReplayArchive.SaveUnderLease(Store, Guid.NewGuid(), Sample(T.AddMinutes(i), IncidentMetric.Cpu, i), 7, T.AddMinutes(i));
        var id = Guid.NewGuid();
        var sample = Sample(T.AddMinutes(11), IncidentMetric.Cpu, 70);
        IncidentReplayArchive.SaveUnderLease(Store, id, sample, 7, T.AddMinutes(11));
        var data = IncidentReplayArchive.SaveUnderLease(Store, id, sample, 7, T.AddMinutes(12));
        Assert.Equal(8, data.Sessions.Length);
        Assert.Single(data.Sessions.Single(s => s.Id == id).Metrics);
    }

    [Fact]
    public void ExtendingRetentionDoesNotRevivePreviouslyExpiredStoredSessions()
    {
        IncidentReplayArchive.SaveUnderLease(Store, Guid.NewGuid(), Sample(T, IncidentMetric.Cpu, 50), 1, T);
        var later = T.AddDays(2);
        var result = IncidentReplayArchive.SaveUnderLease(Store, Guid.NewGuid(), Sample(later, IncidentMetric.Gpu, 60), 30, later);
        Assert.Equal(30, result.RetentionDays);
        Assert.Equal(IncidentMetric.Gpu, Assert.Single(Assert.Single(result.Sessions).Metrics).Metric);
    }

    [Fact]
    public void LiveRingCannotResurrectExpiredRowsAfterRetentionExtension()
    {
        var id = Guid.NewGuid();
        var old = Sample(T, IncidentMetric.Cpu, 50);
        IncidentReplayArchive.SaveUnderLease(Store, id, old, 1, T);
        var later = T.AddDays(2);
        var live = new IncidentObservationHistory.Snapshot(
            old.Metrics.Concat(Sample(later, IncidentMetric.Gpu, 60).Metrics).ToArray(), old.ProcessBatches);
        var result = IncidentReplayArchive.SaveUnderLease(Store, id, live, 30, later);
        Assert.Equal(later.AddDays(-1), result.EarliestAllowedUtc);
        Assert.Equal(IncidentMetric.Gpu, Assert.Single(Assert.Single(result.Sessions).Metrics).Metric);
        var again = IncidentReplayArchive.SaveUnderLease(Store, id, live, 30, later.AddDays(1));
        Assert.Equal(IncidentMetric.Gpu, Assert.Single(Assert.Single(again.Sessions).Metrics).Metric);
    }

    [Fact]
    public void ClearingArchivePreventsResavingEarlierLiveObservations()
    {
        var id = Guid.NewGuid();
        var old = Sample(T, IncidentMetric.Cpu, 50);
        IncidentReplayArchive.SaveUnderLease(Store, id, old, 7, T);
        var cutoff = T.AddMinutes(2);
        var cleared = IncidentReplayArchive.ClearUnderLease(Store, cutoff);
        Assert.Empty(cleared.Sessions);
        Assert.Equal(cutoff, cleared.EarliestAllowedUtc);
        var next = IncidentReplayArchive.SaveUnderLease(Store, id, old, 30, cutoff.AddMinutes(1));
        Assert.Empty(next.Sessions);
        Assert.Equal(cutoff, next.EarliestAllowedUtc);
        var fresh = IncidentReplayArchive.SaveUnderLease(Store, id, Sample(cutoff.AddMinutes(2), IncidentMetric.Ram, 70), 30, cutoff.AddMinutes(2));
        Assert.Equal(70, Assert.Single(Assert.Single(fresh.Sessions).Metrics).Percent);
    }

    [Fact]
    public void AmbiguousArchivedSessionIsNotPresentedAsEvidence()
    {
        IncidentReplayArchive.SaveUnderLease(Store, Guid.NewGuid(), Sample(T.AddSeconds(-1), IncidentMetric.Cpu, 50), 7, T);
        var data = IncidentReplayArchive.SaveUnderLease(Store, Guid.NewGuid(), Sample(T.AddSeconds(-1), IncidentMetric.Cpu, 60), 7, T);
        Assert.Empty(IncidentReplayArchive.Replay(Empty, data, T).Evidence.Metrics);
    }

    [Fact]
    public void CancellationAndCorruptionNeverReplaceArchive()
    {
        Assert.Throws<OperationCanceledException>(() => IncidentReplayArchive.SaveUnderLease(Store, Guid.NewGuid(), Empty, 7, T, new CancellationToken(true)));
        Assert.False(File.Exists(Store));
        File.WriteAllText(Store, "{broken");
        Assert.ThrowsAny<Exception>(() => IncidentReplayArchive.SaveUnderLease(Store, Guid.NewGuid(), Empty, 7, T));
        Assert.Equal("{broken", File.ReadAllText(Store));
        Assert.ThrowsAny<Exception>(() => IncidentReplayArchive.ClearUnderLease(Store, T));
        Assert.Equal("{broken", File.ReadAllText(Store));
    }
}
