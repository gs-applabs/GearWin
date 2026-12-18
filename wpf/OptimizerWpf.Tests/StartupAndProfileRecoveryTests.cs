using System;
using System.Linq;
using System.Xml.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class StartupAndProfileRecoveryTests
{
    [Fact]
    public void StartupTimingRequiresUniqueActiveRegistrationAndProcessObservation()
    {
        var baseline = new DateTime(2026, 1, 1, 0, 0, 0);
        var active = new StartupItem("Example", @"C:\Apps\example.exe", "HKCU", false);
        var observations = new[] { ("explorer", baseline), ("example", baseline.AddSeconds(3)) };
        Assert.Equal(TimeSpan.FromSeconds(3), SystemService.MatchStartupObservations(new[] { active }, observations)["Example"]);
        Assert.Null(SystemService.MatchStartupObservations(new[] { active with { IsDisabled = true } }, observations)["Example"]);
        Assert.Null(SystemService.MatchStartupObservations(new[] { active, active with { Location = "HKLM", Name = "EXAMPLE" } }, observations)["Example"]);
        Assert.Null(SystemService.MatchStartupObservations(new[] { active, active with { Name = "Other" } }, observations)["Example"]);
        Assert.Null(SystemService.MatchStartupObservations(new[] { active }, observations.Append(("example", baseline.AddSeconds(4))))["Example"]);
        Assert.Null(SystemService.MatchStartupObservations(new[] { active }, observations.Append(("explorer", baseline.AddSeconds(1))))["Example"]);
    }

    [Theory]
    [InlineData("example.exe")]
    [InlineData(@"C:\Program Files\Example\example.exe")]
    [InlineData(@"C:\Apps\example.cmd")]
    [InlineData(@"C:\Windows\System32\cmd.exe /c example.exe")]
    public void AmbiguousOrNonExecutableStartupCommandsHaveNoTiming(string command)
    {
        var baseline = new DateTime(2026, 1, 1);
        var item = new StartupItem("Example", command, "HKCU", false);
        var observations = new[] { ("explorer", baseline), ("example", baseline.AddSeconds(3)), ("cmd", baseline.AddSeconds(1)) };
        Assert.Null(SystemService.MatchStartupObservations(new[] { item }, observations)["Example"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StartupMoveNeverRenamesWithinRunKey(bool enabled)
    {
        var (source, destination) = SystemService.StartupMovePaths(enabled);
        Assert.NotEqual(source, destination);
        Assert.Equal(SystemService.DisabledStartupKeyPath, enabled ? source : destination);
        Assert.EndsWith(@"\Run", enabled ? destination : source);
    }

    [Fact]
    public async System.Threading.Tasks.Task UndoOutcomeIsNotChangedByFaultyObserver()
    {
        int calls = 0, observed = 0;
        Action fault = () => throw new InvalidOperationException("observer fixture");
        Action observe = () => observed++;
        ChangeJournalService.Changed += fault;
        ChangeJournalService.Changed += observe;
        try
        {
            var entry = ChangeJournalService.Record("undo observer fixture", (Action)(() => calls++));
            Assert.True(await ChangeJournalService.UndoAsync(entry));
            Assert.True(entry.IsUndone);
            Assert.False(entry.CanUndo);
            Assert.False(await ChangeJournalService.UndoAsync(entry));
            Assert.Equal(1, calls);
            Assert.True(observed >= 2);
        }
        finally
        {
            ChangeJournalService.Changed -= fault;
            ChangeJournalService.Changed -= observe;
        }
    }

    [Fact]
    public async System.Threading.Tasks.Task FailedUndoRemainsRetryableAfterNotification()
    {
        int attempts = 0;
        var entry = ChangeJournalService.Record("undo retry fixture", (Action)(() =>
        {
            if (++attempts == 1) throw new InvalidOperationException("fixture");
        }));
        Assert.False(await ChangeJournalService.UndoAsync(entry));
        Assert.False(entry.IsUndone);
        Assert.True(entry.CanUndo);
        Assert.True(await ChangeJournalService.UndoAsync(entry));
        Assert.True(entry.IsUndone);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public void DelayTaskUsesLeastPrivilegeWithoutChangingGearWinAutostart()
    {
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        var xml = TaskSchedulerService.BuildLogonTaskXml(@"C:\Apps\example.exe", "--test", 15, "user", "test", elevated: false);
        Assert.Equal("LeastPrivilege", XDocument.Parse(xml).Descendants(ns + "RunLevel").Single().Value);
        var gearwin = TaskSchedulerService.BuildLogonTaskXml(@"C:\Apps\GearWin.exe", "--tray", 15, "user", "test");
        Assert.Equal("HighestAvailable", XDocument.Parse(gearwin).Descendants(ns + "RunLevel").Single().Value);
    }

    [Fact]
    public void DelayedTaskRecoveryRequiresExactLeastPrivilegeAndLogonPolicy()
    {
        const string sid = "S-1-5-21-1-2-3-1001";
        var xml = TaskSchedulerService.BuildLogonTaskXml(@"C:\Apps\example.exe", "--test", 15, sid,
            "GearWin - delayed startup: Example", elevated: false);
        Assert.True(TaskSchedulerService.DelayedRegistrationMatches(xml, xml));
        Assert.False(TaskSchedulerService.DelayedRegistrationMatches(xml, xml.Replace("LeastPrivilege", "HighestAvailable")));
        Assert.False(TaskSchedulerService.DelayedRegistrationMatches(xml, xml.Replace("PT15S", "PT30S")));
        Assert.False(TaskSchedulerService.DelayedRegistrationMatches(xml, xml.Replace(sid, "S-1-5-21-1-2-3-1002")));
        Assert.False(TaskSchedulerService.DelayedRegistrationMatches(xml, xml.Replace("--test", "--different")));
        Assert.False(TaskSchedulerService.DelayedRegistrationMatches(xml, xml.Replace("GearWin - delayed startup: Example", "Other")));
    }

    [Fact]
    public void DelayedStartupRecoveryNeverGuessesMissingOrChangedOriginal()
    {
        var original = new StartupDelayService.StartupValue("raw", (int)Microsoft.Win32.RegistryValueKind.ExpandString, "expanded");
        Assert.True(StartupDelayService.CanRestore(original, null, original));
        Assert.True(StartupDelayService.CanRestore(original, original, original));
        Assert.True(StartupDelayService.CanRestore(original, original, null));
        Assert.False(StartupDelayService.CanRestore(original, null, null));
        Assert.False(StartupDelayService.CanRestore(original, original with { Raw = "different" }, original));
    }

    [Fact]
    public void ScopedTaskIdentityDoesNotCollideAcrossUsersOrSanitizedNames()
    {
        var a = StartupDelayService.BuildScopedTaskName("Example/A", "S-1-5-21-1");
        Assert.NotEqual(a, StartupDelayService.BuildScopedTaskName("Example_A", "S-1-5-21-1"));
        Assert.NotEqual(a, StartupDelayService.BuildScopedTaskName("Example/A", "S-1-5-21-2"));
        Assert.Equal(a, StartupDelayService.BuildScopedTaskName("EXAMPLE/A", "S-1-5-21-1"));
        Assert.StartsWith(@"GearWinDelayed\User-", a);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    [InlineData(null, true, true)]
    [InlineData(null, false, false)]
    public void PendingOrExternallyChangedProfileIsNeverReportedAsActive(bool? committed, bool matches, bool expected)
        => Assert.Equal(expected, PowerModeService.IsConfirmedActive(committed, matches));

    [Theory]
    [InlineData("original", "original", true, true)]
    [InlineData("original", "changed", true, false)]
    [InlineData("original", "original", false, false)]
    [InlineData("original", null, true, false)]
    public void InterruptedMoveCanResumeOnlyWhenRawDataAndTypeMatch(string raw, string? staged, bool sameKind, bool expected)
        => Assert.Equal(expected, SystemService.CanResumeStartupMove(raw, Microsoft.Win32.RegistryValueKind.ExpandString,
            staged, sameKind ? Microsoft.Win32.RegistryValueKind.ExpandString : Microsoft.Win32.RegistryValueKind.String));
}
