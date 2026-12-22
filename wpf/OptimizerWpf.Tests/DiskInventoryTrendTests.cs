using System;
using System.IO;
using System.Linq;
using System.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class DiskInventoryTrendTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("gw-disk-trend-").FullName;
    private string Store => Path.Combine(_root, "history.json");
    private static readonly string Scope = new('A', 64);
    private static readonly string OtherScope = new('B', 64);
    private static DateTimeOffset Time(int minutes) => new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero).AddMinutes(minutes);
    private static DiskSubfolderSize Folder(string name, long bytes) =>
        new(name, bytes / 1073741824d) { FullPath = @"C:\Data\" + name, Bytes = bytes };
    private static DiskDrilldownSnapshot Snapshot(long bytes, long count, params DiskSubfolderSize[] folders) =>
        new(folders, Array.Empty<DiskSubfolderSize>(), Array.Empty<DiskSubfolderSize>(), bytes, count, 200, 100);

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void SameScopeComparesTotalAndOnlyMatchedFolders()
    {
        var before = Snapshot(1000, 10, Folder("A", 100), Folder("B", 800));
        var after = Snapshot(1200, 12, Folder("A", 150), Folder("C", 950));
        Assert.True(DiskInventoryTrendService.RecordUnderLease(Store, Scope, before, Time(1)).Saved);
        var result = DiskInventoryTrendService.RecordUnderLease(Store, Scope, after, Time(2));
        Assert.True(result.Saved);
        Assert.Equal(200L, result.Change!.Bytes);
        Assert.Equal(2L, result.Change.FileCount);
        Assert.Equal("A", result.Change.LargestMatched!.Name);
        Assert.Equal(50L, result.Change.LargestMatched.Bytes);
        Assert.Equal(new long[] { 1000, 1200 }, result.Points.Select(p => p.Bytes));
        Assert.DoesNotContain("Data", File.ReadAllText(Store));
    }

    [Fact]
    public void DifferentScopeAndUnmatchedFoldersAreNotTreatedAsDeletion()
    {
        Assert.True(DiskInventoryTrendService.RecordUnderLease(Store, Scope, Snapshot(500, 5, Folder("A", 400)), Time(1)).Saved);
        var other = DiskInventoryTrendService.RecordUnderLease(Store, OtherScope, Snapshot(100, 1, Folder("B", 100)), Time(2));
        Assert.Null(other.Change);
        Assert.Single(other.Points);
        var same = DiskInventoryTrendService.RecordUnderLease(Store, Scope, Snapshot(100, 1, Folder("B", 100)), Time(3));
        Assert.Null(same.Change!.LargestMatched);
        Assert.Equal(new long[] { 500, 100 }, same.Points.Select(p => p.Bytes));
    }

    [Fact]
    public void IncompleteOrStaleScanLeavesPriorHistoryUntouched()
    {
        var snapshot = Snapshot(100, 1, Folder("A", 100));
        Assert.True(DiskInventoryTrendService.RecordUnderLease(Store, Scope, snapshot, Time(2)).Saved);
        var original = File.ReadAllText(Store);
        Assert.False(DiskInventoryTrendService.RecordUnderLease(Store, Scope, snapshot with { SkippedFolders = 1 }, Time(3)).Saved);
        Assert.False(DiskInventoryTrendService.RecordUnderLease(Store, Scope, snapshot, Time(2)).Saved);
        Assert.False(DiskInventoryTrendService.RecordUnderLease(Store, Scope, snapshot, Time(1)).Saved);
        Assert.Equal(original, File.ReadAllText(Store));
    }

    [Fact]
    public void VolumeIdentityExclusionsAndRootOrderBindScope()
    {
        var one = new[] { new[] { @"C:\Data", "volume-a" }, new[] { @"C:\Other", "volume-a" } };
        var baseline = DiskInventoryTrendService.ScopeFingerprint(one, Array.Empty<string>());
        Assert.Equal(baseline, DiskInventoryTrendService.ScopeFingerprint(one, Array.Empty<string>()));
        Assert.NotEqual(baseline, DiskInventoryTrendService.ScopeFingerprint(one.Reverse().ToArray(), Array.Empty<string>()));
        Assert.NotEqual(baseline, DiskInventoryTrendService.ScopeFingerprint(one, new[] { @"C:\Data\Excluded" }));
        Assert.NotEqual(baseline, DiskInventoryTrendService.ScopeFingerprint(new[] { new[] { @"C:\Data", "volume-b" }, one[1] }, Array.Empty<string>()));
    }

    [Fact]
    public void RetentionIsBoundedPerScope()
    {
        for (int i = 1; i <= 15; i++)
            Assert.True(DiskInventoryTrendService.RecordUnderLease(Store, Scope, Snapshot(i, i), Time(i)).Saved);
        var data = DailyHistoryStorage.Read(Store, () => new DiskInventoryTrendService.Document(1, new()));
        Assert.Equal(12, data.Rows.Count);
        Assert.Equal(Time(4), data.Rows[0].CapturedAtUtc);
    }

    [Fact]
    public void TrendBarsUseSameScopeObservationsAndKeepKnownZero()
    {
        var points = new[] { new DiskInventoryTrendService.TrendPoint(Time(3), 100, 2),
            new DiskInventoryTrendService.TrendPoint(Time(1), 0, 0), new DiskInventoryTrendService.TrendPoint(Time(2), 50, 1) };
        var bars = OptimizerWpf.Views.DiskDrilldownWindow.TrendBars(points);
        Assert.Equal(new[] { 0d, 21d, 42d }, bars.Select(b => b.Height));
        Assert.Empty(OptimizerWpf.Views.DiskDrilldownWindow.TrendBars(new[] { points[0], points[0] }));
    }

    [Fact]
    public void CancellationAndCorruptionDoNotReplaceHistory()
    {
        Assert.Throws<OperationCanceledException>(() => DiskInventoryTrendService.RecordUnderLease(Store, Scope, Snapshot(1, 1), Time(1), new CancellationToken(true)));
        Assert.False(File.Exists(Store));
        File.WriteAllText(Store, "{broken");
        Assert.ThrowsAny<Exception>(() => DiskInventoryTrendService.RecordUnderLease(Store, Scope, Snapshot(1, 1), Time(1)));
        Assert.Equal("{broken", File.ReadAllText(Store));
    }
}
