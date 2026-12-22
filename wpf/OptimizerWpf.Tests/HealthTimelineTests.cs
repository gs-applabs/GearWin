using System;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class HealthTimelineTests
{
    private static readonly DateTime T0 = new(2026, 10, 1, 12, 0, 0);

    [Fact]
    public void Bsod_IsLinkedToInstallWithin48h()
    {
        var install = new TimelineEntry(T0.AddHours(-5), TimelineKind.Install, "App X");
        var bsod = new TimelineEntry(T0, TimelineKind.Bsod, "");
        var res = HealthTimelineService.Correlate(new[] { install, bsod });
        Assert.Equal(TimelineKind.Bsod, res[0].Kind);
        Assert.Equal("App X", res[0].Suspect?.Text);
    }

    [Fact]
    public void Install_OlderThan48h_IsNotASuspect()
    {
        var install = new TimelineEntry(T0.AddHours(-49), TimelineKind.Driver, "Drv");
        var crash = new TimelineEntry(T0, TimelineKind.Unexpected, "");
        Assert.Null(HealthTimelineService.Correlate(new[] { install, crash })[0].Suspect);
    }

    [Fact]
    public void Result_IsNewestFirst_AndInstallAfterProblemIsIgnored()
    {
        var crash = new TimelineEntry(T0, TimelineKind.Bsod, "");
        var later = new TimelineEntry(T0.AddHours(2), TimelineKind.Install, "Later");
        var res = HealthTimelineService.Correlate(new[] { crash, later });
        Assert.Equal("Later", res[0].Text);
        Assert.Null(res[1].Suspect);
    }

    [Fact]
    public void TimelineLimitAndMissingProvidersNeverClaimCompleteCoverage()
    {
        var entries = new[] { new TimelineEntry(T0, TimelineKind.Bsod, ""), new TimelineEntry(T0.AddDays(-1), TimelineKind.Install, "A") };
        var bounded = HealthTimelineService.BuildSnapshot(entries, true, true, false, 1);
        Assert.True(bounded.LimitReached);
        Assert.False(bounded.Complete);
        Assert.Single(bounded.Entries);
        Assert.False(HealthTimelineService.BuildSnapshot(entries, true, false, false, 10).Complete);
        Assert.False(HealthTimelineService.BuildSnapshot(entries, true, true, true, 10).Complete);
        Assert.True(HealthTimelineService.BuildSnapshot(entries, true, true, false, 10).Complete);
    }

    [Fact]
    public void DailyCountsExcludeUnknownTimestampsAndDoNotInventEmptyDays()
    {
        var rows = HealthTimelineService.SummarizeDays(new[] {
            new TimelineEntry(T0, TimelineKind.Bsod, ""),
            new TimelineEntry(T0.AddHours(-2), TimelineKind.Install, "A"),
            new TimelineEntry(T0.AddDays(-2), TimelineKind.AppCrash, "B"),
            new TimelineEntry(DateTime.MinValue, TimelineKind.Driver, "unknown")
        });
        Assert.Equal(2, rows.Count);
        Assert.Equal(T0.AddDays(-2).Date, rows[0].Day);
        Assert.Equal(1, rows[0].Count);
        Assert.Equal(2, rows[1].Count);
        Assert.Equal(1, rows[1].Problems);
    }

    [Fact]
    public void CorrelationRejectsSameTimeAndClearsPriorAssociation()
    {
        var install = new TimelineEntry(T0, TimelineKind.Install, "A");
        var crash = new TimelineEntry(T0, TimelineKind.Bsod, "") { Suspect = install };
        Assert.Null(HealthTimelineService.Correlate(new[] { crash, install })[0].Suspect);
    }

    [Fact]
    public void TiedDistinctInstallationsNeverProduceArbitraryAssociation()
    {
        var older = new TimelineEntry(T0.AddHours(-2), TimelineKind.Install, "Older");
        var a = new TimelineEntry(T0.AddHours(-1), TimelineKind.Install, "A");
        var b = new TimelineEntry(T0.AddHours(-1), TimelineKind.Driver, "B");
        var crash = new TimelineEntry(T0, TimelineKind.Bsod, "");
        Assert.Null(HealthTimelineService.Correlate(new[] { crash, a, b, older })[0].Suspect);
        Assert.Null(HealthTimelineService.Correlate(new[] { crash, b, a, older })[0].Suspect);
        Assert.Equal(a, HealthTimelineService.Correlate(new[] { crash, a, a, older })[0].Suspect);
    }

    [Fact]
    public void DayChartNormalizesObservedCountsAndRetainsDayIdentity()
    {
        var rows = OptimizerWpf.Views.HealthTimelineWindow.DayRows(new[] {
            new TimelineEntry(T0, TimelineKind.Bsod, ""),
            new TimelineEntry(T0, TimelineKind.Install, "A"),
            new TimelineEntry(T0.AddDays(-2), TimelineKind.AppCrash, "B")
        });
        Assert.Equal(21d, rows[0].BarHeight);
        Assert.Equal(42d, rows[1].BarHeight);
        Assert.Equal(T0.Date, rows[1].Day);
    }

    [Fact]
    public void RestoreHealthEvidenceDistinguishesMissingStaleRecentAndFuture()
    {
        var empty = HealthScoreService.EvaluateRestoreInventory(Array.Empty<RestorePointInfo>(), T0);
        Assert.Equal(-10, empty.Delta);
        Assert.Equal("RestorePoint", empty.Issue!.FixType);
        var old = new RestorePointInfo(1, "old", T0.AddDays(-31));
        var recent = new RestorePointInfo(2, "recent", T0.AddDays(-1));
        Assert.Equal(-5, HealthScoreService.EvaluateRestoreInventory(new[] { old }, T0).Delta);
        Assert.Null(HealthScoreService.EvaluateRestoreInventory(new[] { old, recent }, T0).Issue);
        var future = new RestorePointInfo(3, "future", T0.AddHours(1));
        Assert.Equal("Unknown", HealthScoreService.EvaluateRestoreInventory(new[] { recent, future }, T0).Issue!.FixType);
    }

    [Theory]
    [InlineData(50, 60, 40, true)]
    [InlineData(50, 60, null, false)]
    [InlineData(null, 60, 40, false)]
    [InlineData(50, 0, 40, false)]
    [InlineData(151, 60, 40, false)]
    public void MissingOrImpossibleThermalEvidenceCannotCompleteFullScan(int? cpu, int? gpu, int? ram, bool expected)
    {
        Assert.Equal(expected, OptimizerWpf.Views.HealthCheckWindow.IsThermalInventoryComplete((cpu, gpu, ram)));
        Assert.Equal(expected, OptimizerWpf.Views.HealthCheckWindow.HasCompleteDiagnosticEvidence(true, true, true, expected));
        Assert.False(OptimizerWpf.Views.HealthCheckWindow.HasCompleteDiagnosticEvidence(false, true, true, true));
    }

    [Fact]
    public void MissingOrImpossibleMemoryInventoryIsNotHealthyEvidence()
    {
        Assert.False(OptimizerWpf.Views.HealthCheckWindow.IsMemoryInventoryComplete(default));
        Assert.False(OptimizerWpf.Views.HealthCheckWindow.IsMemoryInventoryComplete(
            new MemoryCleanerService.MemoryStats(100, 101, 0, 0, 0)));
        Assert.True(OptimizerWpf.Views.HealthCheckWindow.IsMemoryInventoryComplete(
            new MemoryCleanerService.MemoryStats(100, 50, 0, 0, 0)));
    }

    [Theory]
    [InlineData("{\"RealTimeProtectionEnabled\":true,\"Products\":null}", 0, null)]
    [InlineData("{\"RealTimeProtectionEnabled\":false,\"Products\":[]}", -20, "Defender")]
    [InlineData("{\"RealTimeProtectionEnabled\":false,\"Products\":[{\"displayName\":\"Other AV\",\"productState\":4096}]}", 0, "Unknown")]
    [InlineData("{\"RealTimeProtectionEnabled\":false,\"Products\":[{\"displayName\":\"Microsoft Defender\",\"productState\":4096}]}", -20, "Defender")]
    [InlineData("{\"RealTimeProtectionEnabled\":false,\"Products\":null}", 0, "Unknown")]
    [InlineData("{\"RealTimeProtectionEnabled\":\"false\",\"Products\":[]}", 0, "Unknown")]
    [InlineData("{\"RealTimeProtectionEnabled\":false,\"Products\":[{\"displayName\":\"Other AV\",\"productState\":\"4096\"}]}", 0, "Unknown")]
    [InlineData("{\"RealTimeProtectionEnabled\":false,\"Products\":[{\"displayName\":\"Other AV\",\"productState\":-1}]}", 0, "Unknown")]
    [InlineData("{\"RealTimeProtectionEnabled\":false,\"Products\":[null]}", 0, "Unknown")]
    [InlineData("{}", 0, "Unknown")]
    [InlineData("{broken", 0, "Unknown")]
    public void AntivirusInventoryNeverTreatsMissingEvidenceAsDisabled(string json, int delta, string? fixType)
    {
        var result = HealthScoreService.EvaluateAntivirusInventory(json);
        Assert.Equal(delta, result.Delta);
        Assert.Equal(fixType, result.Issue?.FixType);
    }
}
