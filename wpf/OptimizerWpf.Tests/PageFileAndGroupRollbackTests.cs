using System;
using System.Collections.Generic;
using System.Linq;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class PageFileAndGroupRollbackTests
{
    [Theory]
    [InlineData(@"?:\pagefile.sys", "Automatic")]
    [InlineData(@"c:\pagefile.sys 0 0", "SystemSized")]
    [InlineData(@"\??\C:\pagefile.sys 1024 4096", "Custom")]
    [InlineData(@"c:\something.dat", "Unknown")]
    public void PageFileEntriesAreClassified(string entry, string mode) =>
        Assert.Equal(mode, PageFileStatus.Parse(new[] { entry }).Mode.ToString());

    [Fact]
    public void NoEntryMeansNoPageFileAndAWrongTypeIsUnknown()
    {
        Assert.Equal(PageFileMode.None, PageFileStatus.Parse(new[] { "" }).Mode);
        Assert.Equal(PageFileMode.Unknown, PageFileStatus.Parse(null).Mode);
        Assert.Equal(PageFileMode.Unknown, PageFileStatus.Parse(@"c:\pagefile.sys 0 0").Mode);
        Assert.Contains("1024", Assert.Single(PageFileStatus.Parse(new[] { @"d:\pagefile.sys 1024 2048" }).Entries));
    }

    [Fact]
    public void RuntimePageFileUsageUsesObservedBytesAndSeparatePeak()
    {
        var row = PageFileStatus.ParseUsage(@"C:\pagefile.sys", 4096u, 1024u, 2048u, false);
        Assert.NotNull(row);
        Assert.Equal(25d, row!.Percent);
        Assert.Equal(2048u, row.Peak);
        Assert.False(row.Temporary);
        var zero = PageFileStatus.ParseUsage(@"D:\pagefile.sys", 0u, 0u, 0u, true);
        Assert.NotNull(zero);
        Assert.Null(zero!.Percent);
        Assert.True(zero.Temporary);
    }

    [Fact]
    public void RuntimePageFileRejectsMissingOrInconsistentObservations()
    {
        Assert.Null(PageFileStatus.ParseUsage(null, 10u, 2u, 4u, false));
        Assert.Null(PageFileStatus.ParseUsage("file", null, 2u, 4u, false));
        Assert.Null(PageFileStatus.ParseUsage("file", 10u, 11u, 12u, false));
        Assert.Null(PageFileStatus.ParseUsage("file", 10u, 4u, 3u, false));
        Assert.Null(PageFileStatus.ParseUsage("file", 10u, 2u, 4u, null));
    }

    [Fact]
    public void AFailedMemberRollsBackOnlyWhatThisCallChanged()
    {
        var journals = new HashSet<int> { 1 }; // member 1 was already owned before the call
        var restored = new List<int>();
        var error = Assert.Throws<InvalidOperationException>(() => GroupedRegistryTweaks.ApplyAll(
            new[] { 1, 2, 3, 4 }, journals.Contains,
            member => { journals.Add(member); if (member == 3) throw new InvalidOperationException("write failed"); },
            journals.Contains,
            member => { restored.Add(member); journals.Remove(member); }));
        Assert.Equal("write failed", error.Message);
        Assert.Equal(new[] { 3, 2 }, restored);
        Assert.Equal(new[] { 1 }, journals.ToArray());
    }

    [Fact]
    public void AnIncompleteRollbackIsReportedAndKeepsTheOtherRestores()
    {
        var restored = new List<int>();
        var error = Assert.Throws<AggregateException>(() => GroupedRegistryTweaks.ApplyAll(
            new[] { 1, 2, 3 }, _ => false,
            member => { if (member == 3) throw new InvalidOperationException("write failed"); },
            member => member != 3,
            member => { if (member == 2) throw new InvalidOperationException("restore failed"); restored.Add(member); }));
        Assert.Equal(2, error.InnerExceptions.Count);
        Assert.Equal(new[] { 1 }, restored);
    }

    [Fact]
    public void PartialRestoreContinuesAndRetryCompletesOnlyRemainingJournals()
    {
        var journals = new HashSet<int> { 1, 2, 3 };
        var calls = new List<int>();
        var completed = 0;
        var error = Assert.Throws<AggregateException>(() => GroupedRegistryTweaks.RestorePlan(
            new[] { 1, 2, 3 }, journals.Contains,
            member => { calls.Add(member); if (member == 2) throw new InvalidOperationException("fixture"); journals.Remove(member); },
            () => completed++));
        Assert.Single(error.InnerExceptions);
        Assert.Equal(new[] { 3, 2, 1 }, calls);
        Assert.Equal(new[] { 2 }, journals.ToArray());
        Assert.Equal(0, completed);
        calls.Clear();
        GroupedRegistryTweaks.RestorePlan(new[] { 1, 2, 3 }, journals.Contains,
            member => { calls.Add(member); journals.Remove(member); }, () => completed++);
        Assert.Equal(new[] { 2 }, calls);
        Assert.Empty(journals);
        Assert.Equal(1, completed);
    }

    [Fact]
    public void ConflictDuringPreflightPreventsEveryRestoreAndPlanDeletion()
    {
        int writes = 0, completed = 0;
        Assert.Throws<InvalidOperationException>(() => GroupedRegistryTweaks.RestorePlan(
            new[] { 1, 2, 3 }, member => member == 3 ? throw new InvalidOperationException("external change") : true,
            _ => writes++, () => completed++));
        Assert.Equal(0, writes);
        Assert.Equal(0, completed);
    }

    [Fact]
    public void CrashAfterLastMemberCanCompleteParentWithoutAnotherMutation()
    {
        int writes = 0, completed = 0;
        GroupedRegistryTweaks.RestorePlan(new[] { 1, 2 }, _ => false, _ => writes++, () => completed++);
        Assert.Equal(0, writes);
        Assert.Equal(1, completed);
    }

    [Fact]
    public void UncertainReadbackCannotDeleteParentPlan()
    {
        int completed = 0;
        Assert.Throws<System.IO.IOException>(() => GroupedRegistryTweaks.RestorePlan(
            new[] { 1 }, _ => true, _ => { }, () => completed++));
        Assert.Equal(0, completed);
    }

    [Fact]
    public void FailedParentCleanupCanBeRetriedWithoutRestoringAgain()
    {
        var journals = new HashSet<int> { 1 };
        int writes = 0, completed = 0;
        Assert.Throws<System.IO.IOException>(() => GroupedRegistryTweaks.RestorePlan(
            new[] { 1 }, journals.Contains, member => { writes++; journals.Remove(member); },
            () => throw new System.IO.IOException("cleanup failed")));
        GroupedRegistryTweaks.RestorePlan(new[] { 1 }, journals.Contains,
            _ => writes++, () => completed++);
        Assert.Equal(1, writes);
        Assert.Equal(1, completed);
    }

    [Fact]
    public void ParentCleanupRemainsAvailableButConflictedOrUnownedStandaloneGroupIsNot()
    {
        var group = new[] { 1, 2 };
        Assert.False(GroupedRegistryTweaks.CanRestoreGroup(group, _ => false, false));
        Assert.True(GroupedRegistryTweaks.CanRestoreGroup(group, _ => false, true));
        Assert.False(GroupedRegistryTweaks.CanRestoreGroup(group,
            member => member == 2 ? throw new InvalidOperationException("external") : true, true));
    }

    [Fact]
    public void ParentCleanupRefusesUnownedAppliedValueEvenAfterAllJournalsAreGone()
    {
        bool parentExists = true;
        Assert.Throws<System.IO.IOException>(() => GroupedRegistryTweaks.RestorePlan(new[] { 1, 2 }, _ => false,
            _ => throw new InvalidOperationException("unexpected restore"),
            () => throw new System.IO.IOException("unowned applied shell value")));
        Assert.True(parentExists);
        GroupedRegistryTweaks.RestorePlan(new[] { 1, 2 }, _ => false,
            _ => throw new InvalidOperationException("unexpected restore"), () => parentExists = false);
        Assert.False(parentExists);
    }

    [Fact]
    public void ASwitchWithAnUnreadableSettingSaysSo()
    {
        SimpleTweak Tweak(bool? state) => new("l", "d", () => { }, () => { }, () => state);
        Assert.Equal(System.Windows.Visibility.Visible, new OptimizerWpf.Views.TweakRowVm(Tweak(null), "t").UnknownStateVisibility);
        Assert.Equal(System.Windows.Visibility.Collapsed, new OptimizerWpf.Views.TweakRowVm(Tweak(false), "t").UnknownStateVisibility);
    }

    [Fact]
    public void ACancelledUpdateRunNamesWhatWasInterruptedAndWhatNeverStarted()
    {
        var none = Array.Empty<string>();
        var summary = OptimizerWpf.Views.OptimizationView.BuildUpdateSummary(new[] { "Alpha" }, none, none, none, none, none, 0, false,
            "Beta", new[] { "Gamma", "Delta" });
        Assert.Contains("Beta", summary);
        Assert.Contains("Gamma, Delta", summary);
        Assert.Contains(LanguageService.T("Opt_UpdateNotStarted"), summary);
        Assert.DoesNotContain(LanguageService.T("Opt_UpdateNotStarted"),
            OptimizerWpf.Views.OptimizationView.BuildUpdateSummary(new[] { "Alpha" }, none, none, none, none, none, 0, false));
    }
}
