using System;
using System.IO;
using System.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class FrameCadenceProbeTests
{
    private static readonly FrameCadenceProbe.Context Context = new(2, "Default", 900, 600, 1, 1);
    private static readonly DateTimeOffset Time = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private static FrameCadenceProbe.Result? Sample(double interval, DateTimeOffset at)
    {
        var sampler = new FrameCadenceProbe.Sampler();
        for (int i = 0; i * interval <= 5000; i++)
        {
            sampler.Record(i * 10000L, i * interval);
            sampler.Record(i * 10000L, i * interval + 0.1); // duplicate timestamp
        }
        return sampler.Finish(at, Context, 5000);
    }

    [Fact]
    public void ActualArrivalIntervalsIgnoreDuplicateRenderingTimestamp()
    {
        var result = Sample(20, Time)!;
        Assert.Equal(250, result.Intervals);
        Assert.Equal(5000d, result.ObservedMs);
        Assert.Equal(20d, result.MedianMs);
        Assert.Equal(20d, result.P95Ms);
    }

    [Fact]
    public void InsufficientCoverageOrInvalidChronologyIsNotMeasurement()
    {
        var sampler = new FrameCadenceProbe.Sampler();
        for (int i = 0; i <= 30; i++) sampler.Record(i, i * 20);
        Assert.Null(sampler.Finish(Time, Context, 5000));
        sampler.Record(100, 1); // backwards arrival
        Assert.Null(sampler.Finish(Time, Context, 5000));
        var complete = Sample(20, Time)!;
        Assert.False((complete with { WallMs = 8000 }).Valid);
        Assert.False((complete with { WallMs = 4950 }).Valid);
    }

    [Fact]
    public void SampleLimitFailsClosed()
    {
        var sampler = new FrameCadenceProbe.Sampler();
        for (int i = 0; i <= FrameCadenceProbe.MaxSamples; i++) sampler.Record(i, i);
        Assert.Null(sampler.Finish(Time, Context, 5000));
    }

    [Fact]
    public void ComparisonsRequireSameContextAndChronology()
    {
        var before = Sample(20, Time)!;
        var after = Sample(25, Time.AddSeconds(6))!;
        Assert.Equal(25d, FrameCadenceProbe.Compare(before, after));
        Assert.Null(FrameCadenceProbe.Compare(after, before));
        Assert.Null(FrameCadenceProbe.Compare(before, after with { Context = Context with { DpiX = 1.25 } }));
    }

    [Fact]
    public void ExportDoesNotClaimGameFpsOrOverwrite()
    {
        string root = Directory.CreateTempSubdirectory("gw-ui-cadence-").FullName;
        try
        {
            string path = Path.Combine(root, "report.json");
            var result = Sample(20, Time)!;
            FrameCadenceProbe.Export(path, result, null, default);
            string original = File.ReadAllText(path);
            Assert.Contains("Not game FPS", original);
            Assert.Contains("wpf-rendering-distinct-callback-arrival-v1", original);
            Assert.Throws<IOException>(() => FrameCadenceProbe.Export(path, result, null, default));
            Assert.Equal(original, File.ReadAllText(path));
        }
        finally { Directory.Delete(root, true); }
    }
}
