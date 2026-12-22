using System;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class GpuBenchmarkSessionHistoryTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 22, 1, 0, 0, TimeSpan.Zero);
    private static readonly DxgiAdapter A = new("A", 1, 2, 3, 4, 1024, "a", false);
    private static readonly DxgiAdapter B = new("B", 1, 2, 3, 4, 1024, "b", false);
    private static GpuBufferBenchmark.Result At(DxgiAdapter adapter, int minute) =>
        new(T.AddMinutes(minute), adapter, 0xb000, 1, 2, 50);

    [Fact]
    public void AlternatingCardsCompareOnlyTheirOwnPreviousObservation()
    {
        var history = new GpuBenchmarkSessionHistory();
        var a = At(A, 1); var b = At(B, 2);
        Assert.Null(history.Record(a));
        Assert.Null(history.Record(b));
        Assert.Equal(a, history.Record(At(A, 3)));
        Assert.Equal(b, history.Record(At(B, 4)));
    }

    [Fact]
    public void RefreshPrunesAbsentCardsAndRejectsOutOfOrderOrInvalidResults()
    {
        var history = new GpuBenchmarkSessionHistory();
        var a = At(A, 2);
        Assert.Null(history.Record(a));
        Assert.Null(history.Record(At(A, 1)));
        Assert.Null(history.Record(At(A, 3) with { Seconds = 0 }));
        Assert.Equal(a, history.Record(At(A, 4)));
        history.Retain(new[] { B });
        Assert.Null(history.Record(At(A, 5)));
    }
}
