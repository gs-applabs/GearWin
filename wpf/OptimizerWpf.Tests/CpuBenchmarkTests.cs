using System;
using System.IO;
using System.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class CpuBenchmarkTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(85)]
    public void MissingOrCriticalSensorPreventsWork(int? reading)
    {
        Assert.Throws<IOException>(() => CpuBenchmarkService.Measure(() => reading, () => 1, null, default));
    }

    [Fact]
    public void CancelBeforeWorkDoesNotReadSensor()
    {
        Assert.Throws<OperationCanceledException>(() => CpuBenchmarkService.Measure(
            () => throw new InvalidOperationException(), () => 1, null, new CancellationToken(true)));
    }

    [Fact]
    public void CompletedWorkHasActualThroughputAndThermalCoverage()
    {
        var result = CpuBenchmarkService.Measure(() => 45, () => 1, null, default);
        Assert.True(result.Valid);
        Assert.True(result.MiBps > 0);
        Assert.Equal(45, result.HighestC);
        Assert.True(result.ThermalChecks >= 2);
    }

    [Fact]
    public void ComparisonRejectsDifferentTopologyAndNonchronologicalSamples()
    {
        var before = new CpuBenchmarkService.Result(DateTimeOffset.UtcNow, 1, "X64", 8, 2, 2, 45);
        var after = before with { CapturedAtUtc = before.CapturedAtUtc.AddSeconds(1), Seconds = 1 };
        Assert.Equal(100d, CpuBenchmarkService.Compare(before, after));
        Assert.Null(CpuBenchmarkService.Compare(before, after with { TopologyGeneration = 2 }));
        Assert.Null(CpuBenchmarkService.Compare(after, before));
        Assert.Null(CpuBenchmarkService.Compare(before, after with { HighestC = 85 }));
    }
}
