using System;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class AutoGameProfileJournalTests
{
    private const string Exe = @"C:\Games\Game.exe";
    private static TweakValue Missing => TweakValue.Missing;
    [Fact]
    public void RebootAndLaunchTimeSettingsNeverEnterAutomaticPlan()
    {
        var data = new GameProfileData { GpuPreference = GpuPreference.HighPerformance, DisableFullscreenOptimizations = true };
        data.GlobalTweaks["Hags"] = true;
        Assert.Null(AutoGameProfileJournal.BuildPlan(Exe, data, Missing, Missing));
    }

    [Fact]
    public void OnlySelectedGlobalValuesAreChanged()
    {
        var data = new GameProfileData();
        data.GlobalTweaks["GameMode"] = false;
        data.GlobalTweaks["VrrOptimize"] = true;
        var plan = AutoGameProfileJournal.BuildPlan(Exe, data, Missing, new("string", "Other=abc;"))!;
        Assert.True(plan.IsValid);
        Assert.Equal(Missing, plan.ModeBefore);
        Assert.Equal(new TweakValue("dword", "0"), plan.ModeAfter);
        Assert.Equal("Other=abc;VRROptimizeEnable=1;", plan.DxAfter!.Data);
        Assert.Null(plan.Windowed);
    }

    [Fact]
    public void AlreadyMatchingValuesCreateNoJournal()
    {
        var data = new GameProfileData();
        data.GlobalTweaks["GameMode"] = true;
        data.GlobalTweaks["WindowedOpt"] = true;
        Assert.Null(AutoGameProfileJournal.BuildPlan(Exe, data, new("dword", "1"), new("string", "SwapEffectUpgradeEnable=1;")));
    }

    [Fact]
    public void JournalRejectsUnrelatedDirectXModification()
    {
        var data = new GameProfileData();
        data.GlobalTweaks["VrrOptimize"] = true;
        var plan = AutoGameProfileJournal.BuildPlan(Exe, data, Missing, new("string", "Other=abc;"))!;
        Assert.False((plan with { DxAfter = new("string", "Other=other;VRROptimizeEnable=1;") }).IsValid);
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, true, false)]
    [InlineData(2, true, true)]
    public void NewJournalOnlyRestoresDurablyAdmittedMembers(int prefix, bool mode, bool dx)
    {
        var data = new GameProfileData();
        data.GlobalTweaks["GameMode"] = true;
        data.GlobalTweaks["VrrOptimize"] = true;
        var legacy = AutoGameProfileJournal.BuildPlan(Exe, data, Missing, Missing)!;
        Assert.True(legacy.ModeAdmitted && legacy.DxAdmitted);
        var plan = legacy with { Attempted = prefix };
        Assert.True(plan.IsValid);
        Assert.Equal(mode, plan.ModeAdmitted);
        Assert.Equal(dx, plan.DxAdmitted);
        Assert.False((plan with { Attempted = -1 }).IsValid);
        Assert.False((plan with { Attempted = 3 }).IsValid);
    }

    [Fact]
    public void SingleDirectXMemberHasOneCheckpoint()
    {
        var data = new GameProfileData();
        data.GlobalTweaks["VrrOptimize"] = true;
        var plan = AutoGameProfileJournal.BuildPlan(Exe, data, Missing, Missing)!;
        Assert.False((plan with { Attempted = 0 }).DxAdmitted);
        Assert.True((plan with { Attempted = 1 }).DxAdmitted);
        Assert.False((plan with { Attempted = 2 }).IsValid);
    }

    [Fact]
    public void RestoreRefusesExternalChanges()
    {
        var original = Missing;
        var applied = new TweakValue("dword", "1");
        Assert.True(AutoGameProfileJournal.CanRestoreValue(original, original, applied));
        Assert.True(AutoGameProfileJournal.CanRestoreValue(applied, original, applied));
        Assert.False(AutoGameProfileJournal.CanRestoreValue(new("dword", "0"), original, applied));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AdmittedRecoveryAttemptsBothMembersAndRetainsParentOnFailure(bool failDx)
    {
        var attempted = new System.Collections.Generic.List<string>();
        bool completed = false;
        void Restore(string name, bool fail)
        {
            attempted.Add(name);
            if (fail) throw new System.IO.IOException("Injected member failure");
        }
        Assert.Throws<AggregateException>(() => AutoGameProfileJournal.RestoreAdmittedMembers(
            () => Restore("mode", !failDx), () => Restore("dx", failDx), () => completed = true));
        Assert.Equal(new[] { "dx", "mode" }, attempted);
        Assert.False(completed);
        attempted.Clear();
        AutoGameProfileJournal.RestoreAdmittedMembers(
            () => Restore("mode", false), () => Restore("dx", false), () => completed = true);
        Assert.Equal(new[] { "dx", "mode" }, attempted);
        Assert.True(completed);
    }

    [Fact]
    public void ManualHandoffSuppressesOnlyCurrentForegroundSession()
    {
        var handoff = new AutoGamingManualHandoff();
        handoff.Start(10);
        Assert.False(handoff.Observe(10, "game-a"));
        Assert.False(handoff.Suppress("game-a"));
        Assert.True(handoff.Observe(11, "game-a"));
        Assert.True(handoff.Suppress("game-a"));
        Assert.False(handoff.Observe(11, "game-a"));
        Assert.True(handoff.Suppress("game-a"));
        Assert.False(handoff.Suppress("game-b"));
        Assert.False(handoff.Suppress("game-a"));
    }

    [Fact]
    public void ManualHandoffClearsAfterForegroundExitOrRestart()
    {
        var handoff = new AutoGamingManualHandoff();
        handoff.Start(0);
        Assert.True(handoff.Observe(1, "game"));
        Assert.False(handoff.Suppress(null));
        Assert.False(handoff.Suppress("game"));
        Assert.True(handoff.Observe(2, "game"));
        handoff.Start(2);
        Assert.False(handoff.Suppress("game"));
    }

    [Fact]
    public void FailedApplyRequiresRecoveryBeforeAnotherProfile()
    {
        var state = new AutoGamingRecoveryState();
        state.Start();
        state.Recover(() => { });
        Assert.False(state.RequiresRecovery);
        state.RequireRecovery();
        Assert.Throws<InvalidOperationException>(() => state.Recover(() => throw new InvalidOperationException()));
        Assert.True(state.RequiresRecovery);
        state.Recover(() => { });
        Assert.False(state.RequiresRecovery);
    }

    [Fact]
    public void StopBeforeFirstTickAttemptsRecoveryAndOnlyClearsOnSuccess()
    {
        var state = new AutoGamingRecoveryState();
        int calls = 0;
        state.Stop(() => calls++);
        Assert.Equal(0, calls);
        state.Start();
        Assert.Throws<InvalidOperationException>(() => state.Stop(() => throw new InvalidOperationException()));
        Assert.True(state.StopRequired);
        state.Stop(() => calls++);
        Assert.False(state.StopRequired);
        Assert.True(state.RequiresRecovery);
        state.Stop(() => calls++);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(true, 0, true)]
    [InlineData(false, 0, false)]
    [InlineData(false, 1, false)]
    [InlineData(false, 2, true)]
    public void ManualProfileTakesPriorityWithoutForegroundDebounce(bool manual, int misses, bool expected) =>
        Assert.Equal(expected, AutoGamingModeService.ShouldRestoreActive(manual, misses));

    [Theory]
    [InlineData(0, 0, 1920, 1080, 0, 0, 1920, 1080, true)]
    [InlineData(-2560, 0, 0, 1440, -2560, 0, 0, 1440, true)]
    [InlineData(1920, -300, 4480, 1140, 1920, -300, 4480, 1140, true)]
    [InlineData(10, 0, 1930, 1080, 0, 0, 1920, 1080, false)]
    [InlineData(0, 0, 1920, 1040, 0, 0, 1920, 1080, false)]
    public void FullscreenUsesActualMonitorBounds(int l, int t, int r, int b, int ml, int mt, int mr, int mb, bool expected) =>
        Assert.Equal(expected, AutoGamingModeService.CoversMonitor(l,t,r,b,ml,mt,mr,mb));

    [Theory]
    [InlineData(null, "a", 0, 1)]
    [InlineData("a", "a", 1, 2)]
    [InlineData("a", "a", 2, 2)]
    [InlineData("a", "b", 2, 1)]
    [InlineData("a", null, 2, 0)]
    public void ForegroundMustBeStableForTwoTicks(string? previous, string? current, int count, int expected) =>
        Assert.Equal(expected, AutoGamingModeService.NextStableTicks(previous, current, count));

    [Theory]
    [InlineData(1L, 1L, true, 5L, 5L, true)]
    [InlineData(1L, 2L, true, 5L, 5L, false)]
    [InlineData(1L, 1L, false, 5L, 5L, false)]
    [InlineData(1L, 1L, true, 5L, 6L, false)]
    public void DelayedAutoGamingReadCannotCrossDisableOrManualHandoff(long captured, long current,
        bool enabled, long epoch, long currentEpoch, bool expected) =>
        Assert.Equal(expected, AutoGamingModeService.IsCurrentProbe(captured, current, enabled, epoch, currentEpoch));

    [Fact]
    public void AutoGamingReadsDoNotHoldThreadAffineMutationLeaseAcrossAwait()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Services"))) dir = dir.Parent;
        var source = System.IO.File.ReadAllText(System.IO.Path.Combine(dir!.FullName, "OptimizerWpf", "Services", "AutoGamingModeService.cs"));
        Assert.Contains("if (_tickInFlight || _timer == null) return;", source);
        Assert.Contains("finally { _tickInFlight = false; }", source);
        var read = source.IndexOf("await Task.Run(() => GameProfileService.Load(path))", StringComparison.Ordinal);
        var lease = source.IndexOf("using var applyLease", StringComparison.Ordinal);
        var confirm = source.IndexOf("var confirmed = ForegroundGame();", StringComparison.Ordinal);
        Assert.True(read >= 0 && read < lease && lease < confirm);
        Assert.Contains("if (!CanContinue(generation, manualEpoch)) return;", source[read..lease]);
        Assert.DoesNotContain("await ", source[lease..source.IndexOf("catch (Exception ex)", lease, StringComparison.Ordinal)]);
    }

}
