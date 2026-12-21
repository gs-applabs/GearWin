using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class BenchmarkThermalTests
{
    [Theory]
    [InlineData(60)]
    [InlineData(85)]
    public void KnownCriticalTemperatureStopsWork(int value)
    {
        var guard = new BenchmarkThermalGuard(() => value);
        Assert.Throws<IOException>(() => guard.Check(default, force: true));
        Assert.False(guard.Observation.Valid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(151)]
    public void MissingOrInvalidTemperatureIsNotInvented(int? value)
    {
        var guard = new BenchmarkThermalGuard(() => value);
        guard.Check(default);
        Assert.Equal(1, guard.Observation.Checks);
        Assert.Equal(0, guard.Observation.Known);
        Assert.Null(guard.Observation.HighestC);
        Assert.True(guard.Observation.Valid);
    }

    [Fact]
    public void SamplingIsBoundedAndExcludesProbeFromWorkloadClock()
    {
        long clock = 0;
        var stopwatch = Stopwatch.StartNew();
        var guard = new BenchmarkThermalGuard(() =>
        {
            Assert.False(stopwatch.IsRunning);
            return 45;
        }, () => clock);
        guard.Check(default, stopwatch);
        Assert.True(stopwatch.IsRunning);
        clock = 2999;
        guard.Check(default, stopwatch);
        Assert.Equal(1, guard.Observation.Checks);
        clock = 3000;
        guard.Check(default, stopwatch);
        guard.Check(default, stopwatch, force: true);
        Assert.Equal(3, guard.Observation.Known);
        Assert.Equal(45, guard.Observation.HighestC);
    }

    [Fact]
    public void CancellationBeforeProbeNeverCallsProvider()
    {
        var guard = new BenchmarkThermalGuard(() => throw new InvalidOperationException());
        Assert.Throws<OperationCanceledException>(() => guard.Check(new CancellationToken(true)));
        Assert.Equal(0, guard.Observation.Checks);
    }
}
