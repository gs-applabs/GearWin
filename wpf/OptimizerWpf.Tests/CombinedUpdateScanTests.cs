using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class CombinedUpdateScanTests
{
    [Fact]
    public async Task SequentialCancellationNeverStartsDrivers()
    {
        using var cts = new CancellationTokenSource();
        var drivers = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CombinedUpdateScan.RunAsync(false,
            _ => { cts.Cancel(); return Task.CompletedTask; },
            _ => { drivers++; return Task.CompletedTask; }, cts.Token));
        Assert.Equal(0, drivers);
    }

    [Fact]
    public async Task SequentialWaitsForActualAppsCompletion()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        var run = CombinedUpdateScan.RunAsync(false, async _ => { order.Add("apps"); await gate.Task; },
            _ => { order.Add("drivers"); return Task.CompletedTask; }, default);
        Assert.Equal(new[]{"apps"}, order);
        gate.SetResult();
        await run;
        Assert.Equal(new[]{"apps","drivers"}, order);
    }

    [Fact]
    public async Task ParallelStartsBothAndAwaitsBoth()
    {
        var apps = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var drivers = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = 0;
        var run = CombinedUpdateScan.RunAsync(true, _ => { started++; return apps.Task; },
            _ => { started++; return drivers.Task; }, default);
        Assert.Equal(2, started);
        apps.SetResult();
        Assert.False(run.IsCompleted);
        drivers.SetResult();
        await run;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PreCancelledBatchStartsNeither(bool parallel)
    {
        var started = 0;
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CombinedUpdateScan.RunAsync(parallel,
            _ => { started++; return Task.CompletedTask; }, _ => { started++; return Task.CompletedTask; }, cts.Token));
        Assert.Equal(0, started);
    }
}
