using System.Collections.Concurrent;
using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class LifecycleRetentionTests
{
    [Fact]
    public void RepeatedResumeOnlyInvalidatesObservations()
    {
        var topology = HomeDiskMetadataService.TopologyGeneration;
        for (int i = 0; i < 10_000; i++) SystemLifecycleService.InvalidateAfterResume();
        Assert.True(HomeDiskMetadataService.TopologyGeneration >= topology + 10_000);
        Assert.True(SystemLifecycleService.ShouldDelaySessionEnd(true));
        Assert.False(SystemLifecycleService.ShouldDelaySessionEnd(false));
    }

    [Fact]
    public void TenThousandIdenticalHistoryWritesTouchTheDiskOnce()
    {
        var folder = Path.Combine(Path.GetTempPath(), "gearwin-history-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "history.json");
            var data = new List<int> { 1, 2, 3 };
            DailyHistoryStorage.Write(path, data);
            var old = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(path, old);
            for (int i = 0; i < 10_000; i++) DailyHistoryStorage.Write(path, data);
            Assert.Equal(old, File.GetLastWriteTimeUtc(path));
            Assert.Single(Directory.GetFileSystemEntries(folder));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void TrafficCountersOfExitedProcessesAreReleased()
    {
        var counters = new ConcurrentDictionary<int, NetworkTrafficService.Counter>();
        for (int pid = 1; pid <= 5000; pid++) counters[pid] = new NetworkTrafficService.Counter { Sent = 10 };
        Assert.Equal(5000, NetworkTrafficService.Drain(counters).Count);
        // A process that stays busy is retained while the idle ones age out.
        for (int round = 0; round < NetworkTrafficService.IdleSamplesBeforeRelease; round++)
        {
            counters[1].Recv += 5;
            Assert.Single(NetworkTrafficService.Drain(counters));
        }
        Assert.Equal(new[] { 1 }, counters.Keys);
    }
}
