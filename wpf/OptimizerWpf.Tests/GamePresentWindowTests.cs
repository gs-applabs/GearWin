using System;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class GamePresentWindowTests
{
    [Fact]
    public void OneChainUsesActualEventTimestampIntervalsAndIgnoresTests()
    {
        var window = new GamePresentWindow();
        for (int i = 0; i <= 60; i++) window.Record(42, 0, i * 16d);
        window.Record(99, 1, 980); // DXGI_PRESENT_TEST does not enter the stream
        Assert.True(window.TryTake(1000, out var result));
        Assert.NotNull(result);
        Assert.Equal(61, result!.Rate);
        Assert.Equal(60, result.Intervals);
        Assert.Equal(16d, result.P50);
        Assert.Equal(16d, result.P95);
        Assert.Equal(16d, result.Maximum);
        Assert.True(window.TryTake(1000, out var empty));
        Assert.Null(empty);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AmbiguousOrUnorderedWindowsAreUnknown(int kind)
    {
        var window = new GamePresentWindow();
        window.Record(1, 0, 100);
        if (kind == 0) window.Record(2, 0, 110);
        if (kind == 1) window.Record(1, 0, 99);
        if (kind == 2) window.Invalidate();
        Assert.True(window.TryTake(1000, out var result));
        Assert.Null(result);
    }

    [Fact]
    public void SparseSamplesDoNotProducePercentilesAndOverflowIsRejected()
    {
        var window = new GamePresentWindow();
        window.Record(1, 0, 10); window.Record(1, 0, 20);
        Assert.True(window.TryTake(1000, out var sparse));
        Assert.Equal(2, sparse!.Rate);
        Assert.Null(sparse.P95);
        for (int i = 0; i <= GamePresentWindow.MaxSamples; i++) window.Record(1, 0, i);
        Assert.True(window.TryTake(1000, out var overflow));
        Assert.Null(overflow);
    }

    [Fact]
    public void UnsignedPayloadsAreExplicitlyValidated()
    {
        Assert.True(GamePresentWindow.TryUnsigned(42u, out var number));
        Assert.Equal(42ul, number);
        Assert.False(GamePresentWindow.TryUnsigned("42", out _));
        Assert.False(GamePresentWindow.TryUnsigned(-1, out _));
        Assert.False(GamePresentWindow.TryUnsigned(null, out _));
    }
}
