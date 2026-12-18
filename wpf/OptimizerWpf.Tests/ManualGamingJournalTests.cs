using System;
using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ManualGamingJournalTests
{
    [Fact]
    public void RepeatedExplicitChangesPreserveFirstOriginal()
    {
        var first = ManualGamingJournal.Next(ManualGamingTarget.GameMode, "AutoGameModeEnabled", null,
            TweakValue.Missing, ManualGamingJournal.Dword(1));
        var second = ManualGamingJournal.Next(first.Target, first.Name, first,
            first.Applied, ManualGamingJournal.Dword(0));
        Assert.Equal(TweakValue.Missing, second.Original);
        Assert.Equal(first.Applied, second.Previous);
        Assert.True(second.Owns(first.Applied));
        Assert.True(second.Owns(second.Applied));
        Assert.False((second with { Committed = true }).Owns(first.Applied));
        Assert.True((second with { Committed = true }).Owns(second.Applied));
        Assert.Throws<IOException>(() => ManualGamingJournal.Next(first.Target, first.Name, first,
            ManualGamingJournal.Dword(7), ManualGamingJournal.Dword(0)));
    }

    [Fact]
    public void MissingAppliedValueIsAnExplicitRecoverableState()
    {
        var target = ManualGamingTarget.Gpu;
        var name = @"C:\Games\Demo.exe";
        var first = ManualGamingJournal.Next(target, name, null,
            ManualGamingJournal.Text("GpuPreference=2;"), TweakValue.Missing);
        Assert.True(first.IsValid);
        Assert.True(first.Owns(TweakValue.Missing));
        Assert.False(first.Owns(ManualGamingJournal.Text("GpuPreference=1;")));
    }

    [Fact]
    public void SessionUndoRequiresExactCommittedRevisionAndRawReadback()
    {
        var state = ManualGamingJournal.Next(ManualGamingTarget.Gpu, @"C:\Games\Demo.exe", null,
            ManualGamingJournal.Text("GpuPreference=1;Other=7;"), ManualGamingJournal.Text("GpuPreference=2;Other=7;")) with { Committed = true };
        Assert.True(ManualGamingJournal.MatchesReceipt(state, state, state.Applied));
        Assert.False(ManualGamingJournal.MatchesReceipt(state with { Revision = Guid.NewGuid() }, state, state.Applied));
        Assert.False(ManualGamingJournal.MatchesReceipt(state, state, ManualGamingJournal.Text("GpuPreference=2;Other=9;")));
        Assert.False(ManualGamingJournal.MatchesReceipt(null, state, state.Applied));
    }

    [Fact]
    public void JournalCannotAddressArbitraryRegistryTargets()
    {
        Assert.Throws<ArgumentException>(() => ManualGamingJournal.CanonicalName(ManualGamingTarget.Hags, "Other"));
        Assert.Throws<ArgumentException>(() => ManualGamingJournal.CanonicalName(ManualGamingTarget.Gpu, @"..\tool.exe"));
        Assert.False(new ManualGamingSnapshot(ManualGamingTarget.Hags, "HwSchMode", TweakValue.Missing,
            TweakValue.Missing, ManualGamingJournal.Text("1")).IsValid);
        Assert.False(new ManualGamingSnapshot(ManualGamingTarget.Hags, "HwSchMode", TweakValue.Missing,
            TweakValue.Missing, ManualGamingJournal.Dword(99)).IsValid);
    }
}
