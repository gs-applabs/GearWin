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
