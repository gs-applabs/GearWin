using System;
using System.IO;
using System.Linq;
using System.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class BenchmarkHistoryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("gw-bench-history-").FullName;
    private string Store => Path.Combine(_root, "history.json");
    private const string A = @"\\?\Volume{11111111-2222-3333-4444-555555555555}";
    private const string B = @"\\?\Volume{aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee}";
    private static BenchmarkResult Result(int index, string? volume = A) =>
        new(100 + index, 200 + index, null)
        {
            VolumeIdentity = volume,
            CapturedAtUtc = new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero).AddMinutes(index)
        };

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void ReloadFindsEarlierSameVolumeNotAnotherVolume()
    {
        Assert.True(BenchmarkHistoryService.RecordUnderLease(Store, Result(1)).Saved);
        Assert.True(BenchmarkHistoryService.RecordUnderLease(Store, Result(2, B)).Saved);
        var receipt = BenchmarkHistoryService.RecordUnderLease(Store, Result(3));
        Assert.True(receipt.Saved);
        Assert.Equal(101, receipt.Previous!.WriteMbps);
        Assert.NotNull(BenchmarkComparison.Compare(receipt.Previous, Result(3)));
        var text = File.ReadAllText(Store);
        Assert.DoesNotContain("11111111-2222", text);
        Assert.DoesNotContain("aaaaaaaa-bbbb", text);
    }

    [Fact]
    public void RetainsNewestThirtyTwoPerVolume()
    {
        for (int i = 1; i <= 40; i++)
            Assert.True(BenchmarkHistoryService.RecordUnderLease(Store, Result(i)).Saved);
        var data = DailyHistoryStorage.Read(Store, () => new BenchmarkHistoryService.Document(1, new()));
        Assert.Equal(32, data.Rows.Count);
        Assert.Equal(Result(9).CapturedAtUtc, data.Rows[0].CapturedAtUtc);
        Assert.Equal(Result(40).CapturedAtUtc, data.Rows[^1].CapturedAtUtc);
    }

    [Fact]
    public void GlobalRetentionIsBoundedAcrossDifferentVolumes()
    {
        var rows = Enumerable.Range(1, 512).Select(i => new BenchmarkHistoryService.Row(
            i.ToString("X64"), Result(i).CapturedAtUtc, 100, 100)).ToList();
        DailyHistoryStorage.Write(Store, new BenchmarkHistoryService.Document(1, rows));
        Assert.True(BenchmarkHistoryService.RecordUnderLease(Store, Result(513)).Saved);
        var data = DailyHistoryStorage.Read(Store, () => new BenchmarkHistoryService.Document(1, new()));
        Assert.Equal(512, data.Rows.Count);
        Assert.Equal(Result(2).CapturedAtUtc, data.Rows[0].CapturedAtUtc);
    }

    [Fact]
    public void InvalidOrOutOfOrderMeasurementDoesNotRewriteHistory()
    {
        Assert.True(BenchmarkHistoryService.RecordUnderLease(Store, Result(2)).Saved);
        string before = File.ReadAllText(Store);
        Assert.False(BenchmarkHistoryService.RecordUnderLease(Store, Result(1)).Saved);
        Assert.False(BenchmarkHistoryService.RecordUnderLease(Store, Result(2)).Saved);
        Assert.False(BenchmarkHistoryService.RecordUnderLease(Store, Result(3, null)).Saved);
        Assert.False(BenchmarkHistoryService.RecordUnderLease(Store, Result(3) with { Error = "failed" }).Saved);
        Assert.Equal(before, File.ReadAllText(Store));
    }

    [Theory]
    [InlineData("{broken")]
    [InlineData("{\"Schema\":2,\"Rows\":[]}")]
    [InlineData("{\"Schema\":1,\"Rows\":[null]}")]
    public void CorruptOrUnknownHistoryIsNotReplaced(string original)
    {
        File.WriteAllText(Store, original);
        Assert.ThrowsAny<Exception>(() => BenchmarkHistoryService.RecordUnderLease(Store, Result(1)));
        Assert.Equal(original, File.ReadAllText(Store));
    }

    [Fact]
    public void CancelledRecordCreatesNoFile()
    {
        Assert.Throws<OperationCanceledException>(() =>
            BenchmarkHistoryService.RecordUnderLease(Store, Result(1), new CancellationToken(true)));
        Assert.False(File.Exists(Store));
    }
}
