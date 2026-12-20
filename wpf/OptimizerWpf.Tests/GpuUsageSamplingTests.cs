using System.Collections.Generic;
using System.Diagnostics;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class GpuUsageSamplingTests
{
    private static CounterSample At(long busy, long time) => new(busy, 0, 10_000_000, 10_000_000, time, time, PerformanceCounterType.Timer100Ns);

    private static string Instance(int pid) => $"pid_{pid}_luid_0x0_0x1_phys_0_eng_0_engtype_3D";

    [Fact]
    public void UsageNeedsBothSamplesAndSurvivesMoreInstancesThanTheOldHandleCap()
    {
        var before = new Dictionary<string, CounterSample>();
        var after = new Dictionary<string, CounterSample>();
        for (var pid = 1; pid <= GpuInfoService.MaxUsageCounters + 100; pid++)
        {
            before[Instance(pid)] = At(0, 1_000_000);
            after[Instance(pid)] = At(pid <= 4 ? 100_000 : 0, 2_000_000);
        }
        after[Instance(9999)] = At(500_000, 2_000_000); // started between the samples: no baseline yet

        Assert.Equal(40, GpuInfoService.UsageFromSamples(before, after));
        Assert.Null(GpuInfoService.UsageFromSamples(new Dictionary<string, CounterSample>(), after));
    }

    [Fact]
    public void TimerJitterAboveFullLoadIsClampedNotDiscarded() =>
        Assert.Equal(100f, GpuInfoService.Percent(At(0, 1_000_000), At(1_000_500, 2_000_000)));
}
