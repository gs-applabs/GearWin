using System;
using System.IO;
using System.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class CpuBenchmarkHistoryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("gw-cpu-history-").FullName;
    private string Store => Path.Combine(_root, "history.json");
    private static readonly string Key = new('A', 64);
    private static CpuBenchmarkService.Result Measurement(int minute, double seconds = 2, string? key = null) =>
        new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero).AddMinutes(minute), 42, "X64", 8, seconds, 2, 45)
        { ProfileKey = key ?? Key };
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void ReloadComparesMatchingProfileNotTopologyGeneration()
    {
        Assert.True(CpuBenchmarkHistory.RecordUnderLease(Store, Measurement(1)).Saved);
        var result = Measurement(2, 1);
        var receipt = CpuBenchmarkHistory.RecordUnderLease(Store, result);
        Assert.True(receipt.Saved);
        Assert.True(receipt.Previous!.Archived);
        Assert.Equal(100d, CpuBenchmarkService.Compare(receipt.Previous, result));
        Assert.Null(CpuBenchmarkService.Compare(receipt.Previous, result with { ProfileKey = null }));
        Assert.Null(CpuBenchmarkService.Compare(receipt.Previous, result with { ProfileKey = new string('B', 64) }));
    }

    [Fact]
    public void UnknownOrStaleEvidenceCannotReplaceHistory()
    {
        Assert.True(CpuBenchmarkHistory.RecordUnderLease(Store, Measurement(2)).Saved);
        string before = File.ReadAllText(Store);
        Assert.False(CpuBenchmarkHistory.RecordUnderLease(Store, Measurement(1)).Saved);
        Assert.False(CpuBenchmarkHistory.RecordUnderLease(Store, Measurement(3) with { ProfileKey = null }).Saved);
        Assert.False(CpuBenchmarkHistory.RecordUnderLease(Store, Measurement(3) with { HighestC = 85 }).Saved);
        Assert.Equal(before, File.ReadAllText(Store));
    }

    [Fact]
    public void HistoryIsBoundedAndOtherProfilesAreNotCompared()
    {
        for (int i = 1; i <= 35; i++)
            Assert.True(CpuBenchmarkHistory.RecordUnderLease(Store, Measurement(i)).Saved);
        Assert.Null(CpuBenchmarkHistory.RecordUnderLease(Store, Measurement(36, key: new string('B', 64))).Previous);
        var doc = DailyHistoryStorage.Read(Store, () => new CpuBenchmarkHistory.Document(1, new()));
        Assert.Equal(33, doc.Rows.Count);
    }

    [Fact]
    public void InvalidHistoryAndCancellationDoNotOverwrite()
    {
        Assert.Throws<OperationCanceledException>(() => CpuBenchmarkHistory.RecordUnderLease(Store, Measurement(1), new CancellationToken(true)));
        Assert.False(File.Exists(Store));
        File.WriteAllText(Store, "{broken");
        Assert.ThrowsAny<Exception>(() => CpuBenchmarkHistory.RecordUnderLease(Store, Measurement(1)));
        Assert.Equal("{broken", File.ReadAllText(Store));
    }

    [Fact]
    public void ProfileRequiresRealInventoryAndChangesWithRuntimeOrCpu()
    {
        var cpu = new CpuInfo("Model A", "Vendor", null, 4, 8, 0, 0, null, null, false);
        var key = CpuBenchmarkHistory.ProfileKey(cpu, "X64", 8, "runtime-a", "os-a");
        Assert.NotNull(key);
        Assert.NotEqual(key, CpuBenchmarkHistory.ProfileKey(cpu with { Name = "Model B" }, "X64", 8, "runtime-a", "os-a"));
        Assert.NotEqual(key, CpuBenchmarkHistory.ProfileKey(cpu, "X64", 8, "runtime-b", "os-a"));
        Assert.Null(CpuBenchmarkHistory.ProfileKey(cpu, "X64", 16, "runtime-a", "os-a"));
        Assert.Null(CpuBenchmarkHistory.ProfileKey(cpu with { Name = null }, "X64", 8, "runtime-a", "os-a"));
    }
}
