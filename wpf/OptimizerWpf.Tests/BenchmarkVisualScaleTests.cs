using System;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class BenchmarkVisualScaleTests
{
    [Fact]
    public void RatiosUseOneLinearZeroBasedScale()
    {
        Assert.Equal(new[] { 0d, 0.25, 1d }, BenchmarkVisualScale.Normalize(new[] { 0d, 25d, 100d })!);
        Assert.Equal(new[] { 1d, 1d }, BenchmarkVisualScale.Normalize(new[] { 4d, 4d })!);
    }

    [Fact]
    public void InvalidOrInsufficientObservationsProduceNoChart()
    {
        Assert.Null(BenchmarkVisualScale.Normalize(Array.Empty<double>()));
        Assert.Null(BenchmarkVisualScale.Normalize(new[] { 10d }));
        Assert.Null(BenchmarkVisualScale.Normalize(new[] { 0d, 0d }));
        Assert.Null(BenchmarkVisualScale.Normalize(new[] { -1d, 2d }));
        Assert.Null(BenchmarkVisualScale.Normalize(new[] { double.NaN, 2d }));
        Assert.Null(BenchmarkVisualScale.Normalize(new[] { 1d, double.PositiveInfinity }));
    }
}
