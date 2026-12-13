using System;
using System.Threading;
using System.Threading.Tasks;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class AntiPileUpTests
{
    [Theory]
    [InlineData(PerformanceTier.Low, 128)]
    [InlineData(PerformanceTier.Balanced, 256)]
    [InlineData(PerformanceTier.High, 512)]
    public void ProcessHistoryRemainsBoundedUnderHighIdentityChurn(PerformanceTier tier, int expected)
    {
        // Same production State implementation; do not assume the CI host is High tier
        // or modify process-global performance settings to make a test pass.
        var history = new ProcessHistoryService.State(() => ProcessHistoryService.Budget(tier));
        const string oldest = "oldest";
        history.RecordSample(oldest, 1);
        history.RecordSample(oldest, 2);
        Assert.NotEmpty(history.GetSparkline(oldest));
        for (int i = 0; i < ProcessHistoryService.MaxProcesses * 4; i++)
            history.RecordSample("fixture_" + i, 2);
        Assert.Equal(expected, history.TrackedCount);
        Assert.Empty(history.GetSparkline(oldest));
        const string recent = "recent";
        for (int i = 0; i < 100; i++) history.RecordSample(recent, i);
        Assert.Equal(20, history.GetSparkline(recent).Length);
        Assert.Equal(expected, history.TrackedCount);
    }

    [Fact]
    public async Task RemovedJournalEntryCannotExecuteStaleUndo()
    {
        int calls = 0;
        var entry = ChangeJournalService.Record("stale", (Action)(() => calls++));
        for (int i = 0; i < 200; i++) ChangeJournalService.Record("fixture", (Action?)null);
        Assert.Null(entry.UndoAction);
        Assert.False(await ChangeJournalService.UndoAsync(entry));
        var cleared = ChangeJournalService.Record("cleared", (Action)(() => calls++));
        ChangeJournalService.Clear();
        Assert.Null(cleared.UndoAction);
        Assert.False(await ChangeJournalService.UndoAsync(cleared));
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task UndoCannotAccumulateDuplicateWorkAndReleasesCompletedClosure()
    {
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var entry = ChangeJournalService.Record("test", (Func<Task>)(async () =>
        {
            Interlocked.Increment(ref calls);
            await gate.Task;
        }));
        try
        {
            var first = ChangeJournalService.UndoAsync(entry);
            for (int i = 0; i < 100; i++) Assert.False(await ChangeJournalService.UndoAsync(entry));
            Assert.Equal(1, calls);
            gate.TrySetResult(true);
            Assert.True(await first.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Null(entry.UndoAction);
            Assert.False(entry.CanUndo);
        }
        finally { gate.TrySetResult(true); }
    }

    [Fact]
    public async Task OptionalBackgroundTicksDoNotAccumulateDuringHeavyWork()
    {
        var core = new OperationCoordinator(() => 1);
        using var active = await core.AcquireAsync(CoreWork.Backup, CorePriority.User);
        for (int i = 0; i < 10000; i++)
            Assert.Null(core.TryAcquireBackground(CoreWork.ProfileChange));
        Assert.Equal(0, core.PendingCount);
        Assert.Equal(1, core.ActiveCount);
    }
}
