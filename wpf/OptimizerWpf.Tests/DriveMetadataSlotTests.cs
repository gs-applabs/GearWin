using System;
using System.Threading;
using System.Threading.Tasks;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class DriveMetadataSlotTests
{
    [Theory]
    [InlineData("c:\\", "C:")]
    [InlineData("D:", "D:")]
    [InlineData("z:\\", "Z:")]
    [InlineData("C:\\Windows", null)]
    [InlineData("\\\\server\\share", null)]
    [InlineData("1:", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void KeysAreBoundedToDriveLetters(string? input, string? expected)
        => Assert.Equal(expected, HomeDiskMetadataService.NormalizeDrive(input));

    [Fact]
    public async Task RapidNavigationSharesOneReadAndDoesNotQueueOtherDrives()
    {
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        int reads = 0;
        var slot = new DriveMetadataSlot<string>(async _ =>
        {
            Interlocked.Increment(ref reads);
            return await gate.Task;
        });
        var first = slot.ReadAsync("C:");
        try
        {
            for (int i = 0; i < 1000; i++)
            {
                Assert.Same(first, slot.ReadAsync("c:\\"));
                Assert.Null(await slot.ReadAsync("D:"));
            }
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(cancel.Token));
            Assert.False(first.IsCompleted);
            Assert.Equal(1, reads);
        }
        finally { gate.TrySetResult("SSD"); }
        Assert.Equal("SSD", await first);
        Assert.Equal("SSD", await slot.ReadAsync("C:"));
        Assert.Equal(1, reads);
    }

    [Fact]
    public async Task InvalidationDiscardsPendingReadWithoutStartingAnother()
    {
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        int reads = 0;
        var slot = new DriveMetadataSlot<string>(_ => ++reads == 1 ? gate.Task : Task.FromResult("new"));
        var old = slot.ReadAsync("C:");
        slot.Invalidate();
        Assert.Null(await slot.ReadAsync("C:"));
        Assert.Null(await slot.ReadAsync("D:"));
        Assert.Equal(1, reads);
        gate.SetResult("old");
        Assert.Null(await old);
        Assert.Equal(0, slot.CachedCount);
        Assert.Equal("new", await slot.ReadAsync("C:"));
        Assert.Equal(2, reads);
    }

    [Fact]
    public async Task InvalidationClearsPreviouslyCachedLetters()
    {
        int reads = 0;
        var slot = new DriveMetadataSlot<string>(_ => Task.FromResult((++reads).ToString()));
        Assert.Equal("1", await slot.ReadAsync("C:"));
        Assert.Equal("2", await slot.ReadAsync("D:"));
        slot.Invalidate();
        Assert.Equal(0, slot.CachedCount);
        Assert.Equal("3", await slot.ReadAsync("C:"));
    }

    [Theory]
    [InlineData(0x0219, 0x0007L, true)]
    [InlineData(0x0219, 0x8000L, true)]
    [InlineData(0x0219, 0x8004L, true)]
    [InlineData(0x0219, 0x8001L, false)]
    [InlineData(0x0218, 0x0007L, true)]
    [InlineData(0x0218, 0x0012L, true)]
    [InlineData(0x0218, 0x0004L, false)]
    [InlineData(0x000F, 0x8000L, false)]
    public void OnlyTopologyOrResumeBroadcastsInvalidate(int msg, long change, bool expected) =>
        Assert.Equal(expected, OptimizerWpf.Views.HomeView.IsDiskTopologyMessage(msg, change));

    [Theory]
    [InlineData(100L, 0L, 100)]
    [InlineData(100L, 100L, 0)]
    [InlineData(100L, 25L, 75)]
    [InlineData(0L, 0L, null)]
    [InlineData(-1L, 0L, null)]
    [InlineData(100L, -1L, null)]
    [InlineData(100L, 101L, null)]
    public void DiskPercentRejectsUnavailableOrInconsistentCapacity(long total, long free, int? expected) =>
        Assert.Equal(expected, OptimizerWpf.Views.HomeView.DiskUsedPercent(total, free));

    [Theory]
    [InlineData(1L, 1L, true, false, false, true)]
    [InlineData(1L, 2L, true, false, false, false)]
    [InlineData(1L, 1L, false, false, false, false)]
    [InlineData(1L, 1L, true, true, false, false)]
    [InlineData(1L, 1L, true, false, true, false)]
    public void SmartBadgeRequiresCurrentVisibleLifetime(long captured, long current, bool visible, bool dirty, bool canceled, bool expected) =>
        Assert.Equal(expected, OptimizerWpf.Views.HomeView.CanPublishSmartSample(captured, current, visible, dirty, canceled));

    [Theory]
    [InlineData(null, PhysicalDriveKind.Unknown, false, 10000L)]
    [InlineData("model", PhysicalDriveKind.Unknown, false, 10000L)]
    [InlineData("model", PhysicalDriveKind.Ssd, true, 10000L)]
    [InlineData(null, PhysicalDriveKind.Ssd, false, 10000L)]
    [InlineData(" ", PhysicalDriveKind.Ssd, false, 10000L)]
    [InlineData("model", PhysicalDriveKind.Ssd, false, 120000L)]
    [InlineData("model", PhysicalDriveKind.Nvme, false, 120000L)]
    public void MetadataCacheDistinguishesCompleteObservations(string? model, PhysicalDriveKind kind, bool estimated, long expected)
        => Assert.Equal(expected, HomeDiskMetadataService.MetadataCacheTtl(new(model, kind, estimated)));

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(-1, false)]
    public void IncompleteMetadataHasBoundedRetryBudget(int retries, bool expected)
    {
        var unknown = new HomeDiskMetadataService.Snapshot(null, PhysicalDriveKind.Unknown, false);
        var known = new HomeDiskMetadataService.Snapshot("synthetic model", PhysicalDriveKind.Ssd, false);
        Assert.Equal(expected, HomeDiskMetadataService.ShouldRetryIncompleteMetadata(unknown, retries));
        Assert.False(HomeDiskMetadataService.ShouldRetryIncompleteMetadata(known, retries));
    }

    [Theory]
    [InlineData(null, 10000L)]
    [InlineData(false, 60000L)]
    [InlineData(true, 60000L)]
    public void SmartCacheDistinguishesUnknownFromKnownHealth(bool? healthy, long expected)
        => Assert.Equal(expected, HomeDiskMetadataService.SmartCacheTtl(healthy));

    [Fact]
    public async Task UnknownMetadataRetriesEarlierThenRetainsCompleteObservation()
    {
        long clock = 0;
        int reads = 0;
        var unknown = new HomeDiskMetadataService.Snapshot(null, PhysicalDriveKind.Unknown, false);
        var known = new HomeDiskMetadataService.Snapshot("synthetic model", PhysicalDriveKind.Ssd, false);
        var slot = new DriveMetadataSlot<HomeDiskMetadataService.Snapshot>(
            _ => Task.FromResult(++reads == 1 ? unknown : known),
            () => clock, HomeDiskMetadataService.MetadataCacheTtl);
        Assert.Same(unknown, await slot.ReadAsync("C:"));
        clock = 9999;
        Assert.Same(unknown, await slot.ReadAsync("C:"));
        Assert.Equal(1, reads);
        clock = 10000;
        Assert.Same(known, await slot.ReadAsync("C:"));
        Assert.Equal(2, reads);
        clock = 129999;
        Assert.Same(known, await slot.ReadAsync("C:"));
        Assert.Equal(2, reads);
        clock = 130000;
        Assert.Same(known, await slot.ReadAsync("C:"));
        Assert.Equal(3, reads);
    }

    [Fact]
    public async Task SlowReadCacheLifetimeStartsAtCompletion()
    {
        long clock = 0;
        int reads = 0;
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var slot = new DriveMetadataSlot<string>(
            _ => ++reads == 1 ? gate.Task : Task.FromResult("fresh"),
            () => clock, _ => 10000);
        var pending = slot.ReadAsync("D:");
        clock = 30000;
        gate.SetResult("first");
        Assert.Equal("first", await pending);
        clock = 39999;
        Assert.Equal("first", await slot.ReadAsync("D:"));
        clock = 40000;
        Assert.Equal("fresh", await slot.ReadAsync("D:"));
        Assert.Equal(2, reads);
    }

    [Fact]
    public async Task FailedReadDoesNotBlockLaterRetryOrBecomeCached()
    {
        int reads = 0;
        var slot = new DriveMetadataSlot<string>(_ => ++reads == 1
            ? Task.FromException<string>(new InvalidOperationException("synthetic provider failure"))
            : Task.FromResult("fresh"));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => { await slot.ReadAsync("E:"); });
        Assert.Equal(0, slot.CachedCount);
        Assert.Equal("fresh", await slot.ReadAsync("E:"));
        Assert.Equal(2, reads);
    }

    [Fact]
    public async Task CacheExpiresAndCannotGrowBeyondAlphabet()
    {
        long clock = 0;
        int reads = 0;
        var slot = new DriveMetadataSlot<string>(key => { reads++; return Task.FromResult(key); }, () => clock);
        for (char letter = 'A'; letter <= 'Z'; letter++)
            Assert.Equal(letter + ":", await slot.ReadAsync(letter + ":"));
        Assert.Equal(26, slot.CachedCount);
        for (int i = 0; i < 1000; i++) Assert.Null(await slot.ReadAsync("invalid-" + i));
        Assert.Equal(26, reads);
        clock = 119999;
        Assert.Equal("C:", await slot.ReadAsync("C:"));
        Assert.Equal(26, reads);
        clock = 120000;
        Assert.Equal("C:", await slot.ReadAsync("C:"));
        Assert.Equal(27, reads);
        Assert.Equal(26, slot.CachedCount);
    }
}


// Advisory UI states must not confuse high CPU/GPU utilization with overheating.
public class HardwareCardSeverityTests
{
    [Theory]
    [InlineData("CPU", null, 100, "Neutral")]
    [InlineData("CPU", 69, 100, "Neutral")]
    [InlineData("CPU", 70, 5, "Warning")]
    [InlineData("CPU", 85, 5, "Critical")]
    [InlineData("GPU", 74, 100, "Neutral")]
    [InlineData("GPU", 75, 100, "Warning")]
    [InlineData("GPU", 85, 0, "Critical")]
    [InlineData("RAM", null, 84, "Neutral")]
    [InlineData("RAM", null, 85, "Warning")]
    [InlineData("RAM", null, 95, "Critical")]
    [InlineData("RAM", 75, 15, "Critical")]
    [InlineData("Disk", 50, 20, "Warning")]
    [InlineData("Disk", 60, 20, "Critical")]
    [InlineData("Disk", 35, 96, "Critical")]
    [InlineData("Disk", 151, 101, "Neutral")]
    [InlineData("RAM", 0, -1, "Neutral")]
    [InlineData("GPU", null, null, "Neutral")]
    public void ClassifiesOnlyValidReadings(string device, int? temperature, int? usage, string expected)
        => Assert.Equal(expected, OptimizerWpf.Views.HardwareCardSeverityConverter.Severity(device, temperature, usage));
}


public class HardwareUsageHistoryTests
{
    [Fact]
    public void RetainsOnlyLatest24SamplesAndPreservesGaps()
    {
        var history = new OptimizerWpf.Views.HardwareUsageHistory();
        for (int i = 0; i < 30; i++) history.Push(i);
        Assert.Equal(24, history.Count);
        Assert.Equal(System.Linq.Enumerable.Select(System.Linq.Enumerable.Range(6, 24), i => (int?)i), history.Samples);
        history.Push(null);
        history.Push(-1);
        history.Push(101);
        Assert.Equal(24, history.Count);
        Assert.All(System.Linq.Enumerable.TakeLast(history.Samples, 3), sample => Assert.Null(sample));
        history.Clear();
        Assert.Empty(history.Samples);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 100)]
    [InlineData(56, 56)]
    [InlineData(-1, null)]
    [InlineData(101, null)]
    [InlineData(null, null)]
    public void UsageNormalizationNeverManufacturesZero(int? input, int? expected)
        => Assert.Equal(expected, OptimizerWpf.Views.HardwareUsageHistory.Normalize(input));

    [Theory]
    [InlineData(2, 2)]
    [InlineData(88, 88)]
    [InlineData(125, 125)]
    [InlineData(150, 150)]
    [InlineData(151, null)]
    [InlineData(1, null)]
    [InlineData(null, null)]
    public void ThermalHistoryRetainsDegreesAndGaps(int? input, int? expected)
    {
        var history = new OptimizerWpf.Views.HardwareUsageHistory();
        history.Push(input, temperature: true);
        Assert.Equal(expected, Assert.Single(history.Samples));
    }

    [Fact]
    public void ThermalHistoryIsBoundedAndClearable()
    {
        var history = new OptimizerWpf.Views.HardwareUsageHistory();
        for (int i = 0; i < 30; i++) history.Push(40 + i, temperature: true);
        Assert.Equal(24, history.Count);
        Assert.Equal((int?)46, System.Linq.Enumerable.First(history.Samples));
        history.Clear();
        Assert.Empty(history.Samples);
    }

}
