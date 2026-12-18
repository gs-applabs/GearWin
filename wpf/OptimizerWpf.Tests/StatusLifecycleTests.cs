using System;
using System.Threading.Tasks;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class StatusLifecycleTests
{
    [Fact]
    public void CatalogScopeTransitionsKeepImmutableStructuredHistory()
    {
        var original = LanguageService.Current;
        var state = new StatusService.State();
        try
        {
            LanguageService.SetLanguage("en");
            using var scope = state.BeginScope("", structured: StatusService.ResultText.Key("Core_Backup"));
            var admitted = Assert.Single(state.CaptureActivityHistory());
            scope.UpdateCatalog("Core_RunningStatus", "Core_Backup");
            var running = Assert.Single(state.CaptureActivityHistory());
            Assert.NotNull(running.Structured);
            LanguageService.SetLanguage("el");
            Assert.Equal(LanguageService.T("Core_Backup"), admitted.Display);
            Assert.Equal(string.Format(LanguageService.T("Core_RunningStatus"), LanguageService.T("Core_Backup")), running.Display);
            scope.UpdateKey("Err_Cancelled");
            Assert.Equal(LanguageService.T("Err_Cancelled"), Assert.Single(state.CaptureActivityHistory()).Display);
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public async Task RetiredLegacyFlowAndUnmatchedIdleCannotReplaceNewerCompletion()
    {
        var state = new StatusService.State();
        state.SetBusy("legacy owner");
        var resume = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stale = Task.Run(async () =>
        {
            await resume.Task;
            state.SetIdle("stale legacy completion");
        });
        state.SetIdle("legacy completed");
        using (var next = state.BeginScope("new operation")) next.End("verified newer result");
        resume.TrySetResult(true);
        await stale;
        state.SetIdle("unmatched idle notification");
        var frame = state.Capture();
        Assert.False(frame.Busy);
        Assert.Equal("verified newer result", frame.Message);
        Assert.Equal("verified newer result", frame.Completion);
        Assert.DoesNotContain("stale legacy completion", frame.Recent);
        Assert.DoesNotContain("unmatched idle notification", frame.Recent);
    }

    [Fact]
    public void HealthManualResultsRetainIssueTitlesAndLocalizeAfterLanguageSwitch()
    {
        var original = LanguageService.Current;
        var state = new StatusService.State();
        try
        {
            LanguageService.SetLanguage("en");
            var issues = new[]
            {
                HealthIssue.Localized("Storage", "HealthScore_DiskLowSpace"),
                HealthIssue.Localized("Unknown", "HealthData_Insufficient", subjectKey: "Home_UpdatesWindows")
            };
            using (var scope = state.BeginScope("health"))
                scope.EndParts(OptimizerWpf.Views.HealthFixReview.ManualStatusParts(issues));
            foreach (var language in new[] { "el", "de", "ar", "en" })
            {
                LanguageService.SetLanguage(language);
                var expected = string.Format(LanguageService.T("Home_FixAllManual"),
                    string.Join(" / ", System.Linq.Enumerable.Select(issues, issue => issue.TitleFor(language))));
                Assert.Equal(expected, state.Capture().Completion);
            }
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public void NetworkInventoryCountAndFailureRemainLocalizedAfterNavigation()
    {
        var original = LanguageService.Current;
        var state = new StatusService.State();
        try
        {
            LanguageService.SetLanguage("en");
            var result = OptimizerWpf.Views.NetworkView.InventoryResult(7, "Net_RulesLoadedSuffix");
            using (var scope = state.BeginScope("inventory")) scope.EndParts(result);
            LanguageService.SetLanguage("de");
            Assert.Equal(LanguageService.T("Net_RulesLoadedPrefix") + "7" + LanguageService.T("Net_RulesLoadedSuffix"), state.Capture().Completion);
            Assert.Equal(state.Capture().Completion, StatusService.RenderParts(result));
            using (var scope = state.BeginScope("inventory")) scope.EndParts(OptimizerWpf.Views.NetworkView.InventoryResult(null, "Net_RulesLoadedSuffix"));
            LanguageService.SetLanguage("ar");
            Assert.Equal(LanguageService.T("Net_InventoryFailed"), state.Capture().Completion);
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public void MigrationCompletionRendersKnownSentencesAndLiteralDetailAfterLanguageSwitch()
    {
        var original = LanguageService.Current;
        var state = new StatusService.State();
        try
        {
            LanguageService.SetLanguage("en");
            using (var scope = state.BeginScope("migration"))
                scope.EndParts(MigrationMessage.StatusParts("File contents copied and verified. Timestamps preserved except for 3 entries. fixture-detail"));
            foreach (var language in new[] { "el", "de", "ar", "en" })
            {
                LanguageService.SetLanguage(language);
                var expected = LanguageService.T("Mig_Copied") + " " +
                    string.Format(LanguageService.T("Mig_TimesExcept"), "3") + " fixture-detail";
                Assert.Equal(expected, state.Capture().Completion);
            }
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public void CapturedFrameHasConsistentCountMessageAndDetails()
    {
        var state = new StatusService.State();
        using var a = state.BeginScope("first");
        using var b = state.BeginScope("second");
        state.Report("notice");
        var frame = state.Capture();
        Assert.True(frame.Busy);
        Assert.Equal(2, frame.Count);
        Assert.Equal(new[] { "first", "second" }, frame.Active);
        Assert.Contains("first", frame.Message);
        Assert.Contains("second", frame.Message);
        Assert.Contains(frame.Notice, frame.Message);
        b.End("completed");
        Assert.Equal(2, frame.Count);
        Assert.Equal(1, state.Capture().Count);
        Assert.Contains("completed", state.Capture().Recent);
    }

    [Fact]
    public void FaultyLocalizedRendererCannotHideOtherOperationsOrLeakScope()
    {
        var state = new StatusService.State();
        using var a = state.BeginScope("fallback", () => throw new InvalidOperationException("fixture"));
        using var b = state.BeginScope("other operation");
        Assert.Equal(2, state.Capture().Count);
        Assert.Contains("fallback", state.Capture().Active);
        Assert.Contains("other operation", state.Capture().Active);
        a.Dispose();
        Assert.Equal(1, state.Capture().Count);
        b.Dispose();
        Assert.False(state.Capture().Busy);
    }

    [Theory]
    [InlineData((int)CoreWork.SystemSnapshot, (int)CorePriority.User, true)]
    [InlineData((int)CoreWork.HealthScan, (int)CorePriority.User, true)]
    [InlineData((int)CoreWork.HardwareScan, (int)CorePriority.User, true)]
    [InlineData((int)CoreWork.ProcessSnapshot, (int)CorePriority.User, true)]
    [InlineData((int)CoreWork.TweakChange, (int)CorePriority.User, false)]
    [InlineData((int)CoreWork.Backup, (int)CorePriority.User, false)]
    [InlineData((int)CoreWork.UpdateScan, (int)CorePriority.Background, true)]
    public void NestedReadLeaseDoesNotBecomeAForegroundStatus(int kind, int priority, bool expected) =>
        Assert.Equal(expected, GearWinCore.IsBackgroundStatus((CoreWork)kind, (CorePriority)priority));

    [Fact]
    public void TransientForegroundAdmissionAndReadyDoNotEraseCompletedResult()
    {
        var state = new StatusService.State();
        using (var user = state.BeginScope("user")) user.EndKey("Err_Cancelled");
        using var auto = state.BeginScope("auto", background: true);
        using (var temporary = state.BeginScope("transient read"))
        {
            var frame = state.Capture();
            Assert.Equal(1, frame.ForegroundCount);
            Assert.StartsWith("transient read", frame.Message);
            Assert.Contains(LanguageService.T("Err_Cancelled"), frame.Message);
        }
        state.ReportKey("Ready");
        Assert.Contains(LanguageService.T("Err_Cancelled"), state.Capture().Message);
        using (var read = state.BeginScope("another read")) read.EndKey("Ready");
        auto.Dispose();
        Assert.Equal(LanguageService.T("Err_Cancelled"), state.Capture().Message);
        using (var next = state.BeginScope("next action")) next.End("new real result");
        Assert.Equal("new real result", state.Capture().Completion);
        Assert.Equal("new real result", state.Capture().Message);
    }

    [Fact]
    public void BackgroundDiagnosticsKeepHistoryWithoutReplacingForegroundCompletion()
    {
        var state = new StatusService.State();
        using (var user = state.BeginScope("user")) user.End("confirmed result");
        using var next = state.BeginScope("next action");
        state.ReportBackgroundParts(new[] { StatusService.Part.Key("Err_Disk") });
        Assert.Equal("confirmed result", state.Capture().Completion);
        Assert.Contains("next action", state.Capture().Message);
        Assert.Contains(LanguageService.T("Err_Disk"), state.Capture().Recent);
        Assert.DoesNotContain(LanguageService.T("Err_Disk"), state.Capture().Message);
    }

    [Fact]
    public void AutomaticReadCannotEraseOrHideExplicitCompletion()
    {
        var state = new StatusService.State();
        using (var user = state.BeginScope("user")) user.End("literal completion");
        using (var automatic = state.BeginScope("automatic scan", background: true))
        {
            Assert.True(state.Capture().Busy);
            Assert.Contains("literal completion", state.Capture().Message);
            Assert.Contains("automatic scan", state.Capture().Active);
            automatic.Update("new automatic scan");
            Assert.Contains("literal completion", state.Capture().Message);
            automatic.EndKey("Ready");
        }
        Assert.Equal("literal completion", state.Capture().Message);
        Assert.Equal(new[] { "literal completion" }, state.Capture().Recent);
    }

    [Fact]
    public void ForegroundWorkKeepsPriorityOverBackgroundRead()
    {
        var state = new StatusService.State();
        using var auto = state.BeginScope("automatic", background: true);
        using var user = state.BeginScope("foreground");
        Assert.Equal("foreground", state.Capture().Message);
        Assert.Equal(2, state.Capture().Count);
        user.EndKey("Err_Cancelled");
        Assert.Contains(LanguageService.T("Err_Cancelled"), state.Capture().Message);
        auto.Dispose();
        Assert.Equal(LanguageService.T("Err_Cancelled"), state.Capture().Message);
    }

    [Fact]
    public void KeyBackedScopeAndUpdateRenderAcrossLanguageSwitches()
    {
        var original = LanguageService.Current;
        try
        {
            LanguageService.SetLanguage("en");
            using var scope = StatusService.BeginKeyScope("Vive_Checking");
            Assert.Contains(LanguageService.T("Vive_Checking"), StatusService.Capture().Active);
            LanguageService.SetLanguage("de");
            Assert.Contains(LanguageService.T("Vive_Checking"), StatusService.Capture().Active);
            scope.UpdateKey("Sys_CreatingRestorePoint");
            LanguageService.SetLanguage("ar");
            Assert.Contains(LanguageService.T("Sys_CreatingRestorePoint"), StatusService.Capture().Active);
            scope.EndKey("Err_Cancelled");
            Assert.Contains(LanguageService.T("Err_Cancelled"), StatusService.Capture().Recent);
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public void CatalogCompletionAndLiteralDiagnosticsSurviveLanguageSwitch()
    {
        var state = new StatusService.State();
        var original = LanguageService.Current;
        try
        {
            LanguageService.SetLanguage("en");
            using (var a = state.BeginScope("operation")) a.EndKey("Err_Cancelled");
            Assert.Equal(LanguageService.T("Err_Cancelled"), state.Capture().Message);
            LanguageService.SetLanguage("de");
            Assert.Equal(LanguageService.T("Err_Cancelled"), state.Capture().Message);
            Assert.Equal(LanguageService.T("Err_Cancelled"), state.Capture().Recent[0]);
            using var b = state.BeginScope("operation");
            state.ReportKey("Vive_Checking");
            LanguageService.SetLanguage("ar");
            Assert.Equal(LanguageService.T("Vive_Checking"), state.Capture().Notice);
            b.End("literal file/path");
            LanguageService.SetLanguage("el");
            Assert.Equal("literal file/path", state.Capture().Message);
            Assert.Equal(LanguageService.T("Err_Cancelled"), state.Capture().Recent[1]);
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public void FormattedCatalogResultsKeepLiteralArgumentsAndTranslateOnRead()
    {
        var state = new StatusService.State();
        var original = LanguageService.Current;
        try
        {
            LanguageService.SetLanguage("en");
            var arguments = new[] { "driver-fixture" };
            using (var scope = state.BeginScope("work"))
                scope.EndFormat("Opt_UninstallDone", arguments);
            arguments[0] = "changed";
            LanguageService.SetLanguage("de");
            Assert.Equal(string.Format(LanguageService.T("Opt_UninstallDone"), "driver-fixture"), state.Capture().Completion);
            Assert.Contains("driver-fixture", state.Capture().Recent[0]);
            using (var scope = state.BeginScope("work")) scope.EndKeySuffix("Opt_FilterDrivers", ": 3 / 5");
            LanguageService.SetLanguage("fr");
            Assert.Equal(LanguageService.T("Opt_FilterDrivers") + ": 3 / 5", state.Capture().Completion);
            using (var scope = state.BeginScope("health tool")) scope.EndLabeledKey("Health_SfcBtn", true, ": ", "Health_ToolCancelled");
            LanguageService.SetLanguage("de");
            Assert.Equal(LanguageService.T("Health_SfcBtn") + ": " + LanguageService.T("Health_ToolCancelled"), state.Capture().Completion);
            using (var scope = state.BeginScope("health tool")) scope.EndLabeledKey("DISM CheckHealth", false, ": ", "Health_ToolCancelled");
            LanguageService.SetLanguage("fr");
            Assert.Equal("DISM CheckHealth: " + LanguageService.T("Health_ToolCancelled"), state.Capture().Completion);
            state.ReportFormat("Opt_SelectionSaved", "42");
            LanguageService.SetLanguage("ar");
            Assert.Equal(string.Format(LanguageService.T("Opt_SelectionSaved"), "42"), state.Capture().Message);
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public void ActivityHistoryUsesImmutableCatalogLabelsAndExcludesIdleCompletion()
    {
        var state = new StatusService.State();
        var original = LanguageService.Current;
        try
        {
            LanguageService.SetLanguage("el");
            state.ReportKey("Ready");
            using var work = state.BeginScope("", () => string.Format(LanguageService.T("Core_WaitingStatus"), LanguageService.T("Core_HardwareCheck")), true,
                "Core_WaitingStatus", "Core_HardwareCheck");
            var snapshot = state.CaptureActivityHistory();
            Assert.Single(snapshot);
            work.UpdateCatalog("Core_RunningStatus", "Core_HardwareCheck");
            var running = state.CaptureActivityHistory();
            work.Dispose();
            Assert.Empty(state.CaptureActivityHistory());
            LanguageService.SetLanguage("en");
            Assert.Equal(string.Format(LanguageService.T("Core_WaitingStatus"), LanguageService.T("Core_HardwareCheck")), ActionLogService.RenderLabels(snapshot));
            Assert.Equal(string.Format(LanguageService.T("Core_RunningStatus"), LanguageService.T("Core_HardwareCheck")), ActionLogService.RenderLabels(running));
            Assert.DoesNotContain(LanguageService.T("Ready"), ActionLogService.RenderLabels(running));
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public void CompositeResultsRetainLiteralDataAndTranslateAllKeys()
    {
        var state = new StatusService.State();
        var original = LanguageService.Current;
        try
        {
            LanguageService.SetLanguage("en");
            var parts = new[] { StatusService.Part.Key("Opt_FilterDrivers"), StatusService.Part.Literal(": driver-fixture | "), StatusService.Part.Key("Health_ToolCancelled") };
            using (var scope = state.BeginScope("work")) scope.EndParts(parts);
            parts[1] = StatusService.Part.Literal("changed");
            LanguageService.SetLanguage("ar");
            Assert.Equal(LanguageService.T("Opt_FilterDrivers") + ": driver-fixture | " + LanguageService.T("Health_ToolCancelled"), state.Capture().Completion);
            Assert.DoesNotContain("changed", state.Capture().Recent[0]);
            state.ReportParts(new[] { StatusService.Part.Literal(new string('x', 10000)) });
            Assert.Equal(4097, state.Capture().Message.Length);
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public void LiveStructuredActivityHistoryUsesCatalogKeysAndKeepsLiteralArguments()
    {
        var state = new StatusService.State();
        var original = LanguageService.Current;
        try
        {
            LanguageService.SetLanguage("el");
            var parts = new[] { StatusService.Part.Key("Opt_CheckingCatalogPrefix"), StatusService.Part.Literal("fixture GPU") };
            using var work = state.BeginScope("", structured: StatusService.ResultText.Composite(parts));
            var first = state.CaptureActivityHistory();
            parts[1] = StatusService.Part.Literal("changed");
            work.UpdateFormatParts("Opt_UpdateProgress", StatusService.Part.Key("Opt_FilterDrivers"),
                StatusService.Part.Literal("1"), StatusService.Part.Literal("2"), StatusService.Part.Literal("fixture GPU"));
            var second = state.CaptureActivityHistory();
            LanguageService.SetLanguage("en");
            Assert.Equal(LanguageService.T("Opt_CheckingCatalogPrefix") + "fixture GPU", ActionLogService.RenderLabels(first));
            var expected = string.Format(LanguageService.T("Opt_UpdateProgress"), LanguageService.T("Opt_FilterDrivers"), "1", "2", "fixture GPU");
            Assert.Equal(expected, ActionLogService.RenderLabels(second));
            Assert.Contains(expected, state.Capture().Message);
            work.Dispose();
            work.UpdateParts(StatusService.Part.Key("Ready"));
            Assert.Empty(state.CaptureActivityHistory());
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public void FormattedCatalogArgumentsAndScanCacheRemainLocalized()
    {
        var state = new StatusService.State();
        var scan = new ScanState();
        var original = LanguageService.Current;
        try
        {
            LanguageService.SetLanguage("el");
            var parts = new[] { StatusService.Part.Key("Opt_FilterDrivers"), StatusService.Part.Literal(" | "), StatusService.Part.Format("Drv_Unversioned", "3") };
            scan.SetStatusParts(parts);
            using (var scope = state.BeginScope("scan")) scope.EndParts(parts);
            parts[0] = StatusService.Part.Literal("changed");
            LanguageService.SetLanguage("en");
            var expected = LanguageService.T("Opt_FilterDrivers") + " | " + string.Format(LanguageService.T("Drv_Unversioned"), "3");
            Assert.Equal(expected, scan.Status);
            Assert.Equal(expected, state.Capture().Completion);
            state.ReportFormatParts("Preset_Result", new[] { StatusService.Part.Key("Opt_FilterDrivers"), StatusService.Part.Literal("1"), StatusService.Part.Literal("2"), StatusService.Part.Literal("3") });
            LanguageService.SetLanguage("fr");
            Assert.Equal(string.Format(LanguageService.T("Preset_Result"), LanguageService.T("Opt_FilterDrivers"), "1", "2", "3"), state.Capture().Message);
            scan.SetStatus("literal");
            Assert.Equal("literal", scan.Status);
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public void ScanStateFaultyObserverCannotBlockAdmissionCompletionOrOtherObservers()
    {
        var scan = new ScanState();
        int observed = 0;
        scan.Changed += () => throw new InvalidOperationException("observer");
        scan.Changed += () => observed++;
        Assert.True(scan.TryBegin());
        Assert.False(scan.TryBegin());
        scan.SetStatusParts(StatusService.Part.Key("Ready"));
        scan.End();
        Assert.False(scan.Busy);
        Assert.Equal(3, observed);
        Assert.True(scan.TryBegin());
        scan.End();
        Assert.Equal(5, observed);
    }

    [Fact]
    public void InventoryScanCountRemainsLocalizedInCacheAndOwnedCompletion()
    {
        var original = LanguageService.Current;
        var state = new StatusService.State();
        var scan = new ScanState();
        try
        {
            LanguageService.SetLanguage("el");
            var parts = new[] { StatusService.Part.Key("Adv_GhostFoundPrefix"), StatusService.Part.Literal("7"), StatusService.Part.Key("Adv_GhostFoundSuffix") };
            scan.SetStatusParts(parts);
            using (var scope = state.BeginScope("inventory")) scope.EndParts(parts);
            LanguageService.SetLanguage("en");
            var expected = LanguageService.T("Adv_GhostFoundPrefix") + "7" + LanguageService.T("Adv_GhostFoundSuffix");
            Assert.Equal(expected, scan.Status);
            Assert.Equal(expected, state.Capture().Completion);
            LanguageService.SetLanguage("fr");
            expected = LanguageService.T("Adv_GhostFoundPrefix") + "7" + LanguageService.T("Adv_GhostFoundSuffix");
            Assert.Equal(expected, scan.Status);
            Assert.Equal(expected, state.Capture().Completion);
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public void BoostCompletionRetainsMeasuredOutcomeAcrossLanguageSwitch()
    {
        var original = LanguageService.Current;
        var state = new StatusService.State();
        var result = new MemoryCleanerService.MemoryCleanResult(
            new(8589934592, 268435456, 0, 0, 0), new(8589934592, 1073741824, 0, 0, 0), 3, false);
        try
        {
            LanguageService.SetLanguage("el");
            using (var scope = state.BeginScope("boost")) scope.EndParts(MemoryCleanerService.DescribeParts(result));
            foreach (var language in new[] { "el", "en", "fr" })
            {
                LanguageService.SetLanguage(language);
                var frame = state.Capture();
                Assert.False(frame.Busy);
                Assert.Equal(0, frame.Count);
                Assert.Equal(MemoryCleanerService.Describe(result), frame.Completion);
                Assert.Contains(LanguageService.T("Mem_AvailableRam"), frame.Completion);
                Assert.NotEqual(LanguageService.T("Ready"), frame.Completion);
            }
        }
        finally { LanguageService.SetLanguage(original); }
    }

    [Fact]
    public void RetainedStructuredHistoryIsBoundedAndEquivalentAcrossCopies()
    {
        var parts = Enumerable.Range(0, 128).Select(i => StatusService.Part.Literal(i + new string('x', 5000))).ToArray();
        var result = StatusService.ResultText.Composite(parts);
        Assert.InRange(result.StoredChars, 1, StatusService.MaxStoredPartChars);
        Assert.True(result.Equivalent(StatusService.ResultText.Composite(parts)));
        var state = new StatusService.State();
        using var a = state.BeginScope("", structured: result);
        using var b = state.BeginScope("", structured: StatusService.ResultText.Composite(parts));
        var first = state.CaptureActivityHistory();
        Assert.Single(first);
        Assert.True(ActionLogService.SameLabels(first, state.CaptureActivityHistory()));
        using var c = state.BeginScope("", structured: StatusService.ResultText.Composite(parts.Reverse()));
        var second = state.CaptureActivityHistory();
        Assert.False(ActionLogService.SameLabels(first, second));
        Assert.InRange(second.Sum(x => x.StoredChars), 1, StatusService.MaxHistoryRowChars);
        Assert.InRange(ActionLogService.RenderLabels(second).Length, 1, ActionLogService.MaxMessageChars);
    }

    [Fact]
    public void AllStatusSurfacesBoundIndividualMessagesAndRecentResults()
    {
        var state = new StatusService.State();
        string longText = new string('x', 10000);
        using (var a = state.BeginScope(longText))
        {
            Assert.Equal(4097, state.Capture().Active[0].Length);
            state.Report(longText);
            Assert.Equal(4097, state.Capture().Notice.Length);
            a.UpdateLocalized(() => longText);
            Assert.Equal(4097, state.Capture().Active[0].Length);
            a.End(longText);
        }
        Assert.Equal(4097, state.Capture().Message.Length);
        Assert.Equal(4097, state.Capture().Recent[0].Length);
        for (int i = 0; i < 30; i++)
            using (var scope = state.BeginScope("work")) scope.End(i.ToString());
        Assert.Equal(20, state.Capture().Recent.Length);
        Assert.Equal("29", state.Capture().Recent[0]);
    }

    [Fact]
    public void DelayedReadyCompletionUsesCurrentCatalogLanguage()
    {
        var state = new StatusService.State();
        var expected = LanguageService.T("Ready");
        foreach (var catalog in LanguageService.AllTranslations.Values)
        {
            using var scope = state.BeginScope("work");
            scope.End(catalog["Ready"]);
            var frame = state.Capture();
            Assert.Equal(expected, frame.Message);
            Assert.Equal(expected, frame.Recent[0]);
            Assert.False(frame.Busy);
        }
        state.Report("literal user result");
        Assert.Equal("literal user result", state.Snapshot().Message);
    }

    [Fact]
    public void UnmatchedLegacyIdleCannotEndTrackedOperation()
    {
        var before = StatusService.ActiveCount;
        using var scope = StatusService.BeginScope("tracked backup");
        StatusService.SetIdle("unmatched notification");
        Assert.Equal(before + 1, StatusService.ActiveCount);
        Assert.Contains("tracked backup", StatusService.Snapshot().Message);
        Assert.True(StatusService.Snapshot().Busy);
    }

    [Fact]
    public async Task OutOfOrderLegacyCompletionRetainsOtherAsyncFlow()
    {
        var before = StatusService.ActiveCount;
        var startedA = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var startedB = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishA = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishB = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var a = Task.Run(async () =>
        {
            StatusService.SetBusy("legacy-A");
            startedA.TrySetResult(true);
            try { await finishA.Task; }
            finally { StatusService.SetIdle("A ended"); }
        });
        var b = Task.Run(async () =>
        {
            await startedA.Task;
            StatusService.SetBusy("legacy-B");
            startedB.TrySetResult(true);
            try { await finishB.Task; }
            finally { StatusService.SetIdle("B ended"); }
        });
        try
        {
            await startedB.Task.WaitAsync(TimeSpan.FromSeconds(5));
            finishB.TrySetResult(true);
            await b.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(before + 1, StatusService.ActiveCount);
            Assert.Contains("legacy-A", StatusService.Snapshot().Message);
            Assert.DoesNotContain("legacy-B", StatusService.Snapshot().Message);
        }
        finally
        {
            finishA.TrySetResult(true);
            finishB.TrySetResult(true);
            await Task.WhenAll(a, b).WaitAsync(TimeSpan.FromSeconds(5));
        }
        Assert.Equal(before, StatusService.ActiveCount);
    }

    [Fact]
    public void DisposingScopesOutOfOrderPreservesCorrectIdentity()
    {
        var before = StatusService.ActiveCount;
        using var first = StatusService.BeginScope("scope-A");
        using var second = StatusService.BeginScope("scope-B");
        second.End("done");
        second.Dispose();
        Assert.Equal(before + 1, StatusService.ActiveCount);
        Assert.Contains("scope-A", StatusService.Snapshot().Message);
        Assert.DoesNotContain("scope-B", StatusService.Snapshot().Message);
    }

    [Fact]
    public void FaultySubscriberCannotLeakStatusEntryOrBlockOtherSubscriber()
    {
        var before = StatusService.ActiveCount;
        bool received = false;
        void Fault(string _, bool __) => throw new InvalidOperationException("test");
        void Observe(string _, bool __) => received = true;
        StatusService.Changed += Fault;
        StatusService.Changed += Observe;
        try
        {
            using (StatusService.BeginScope("operation")) Assert.True(received);
            Assert.Equal(before, StatusService.ActiveCount);
        }
        finally { StatusService.Changed -= Fault; StatusService.Changed -= Observe; }
    }


    [Fact]
    public void LastSilentDisposalPreservesExplicitCompletionFromConcurrentScope()
    {
        var state = new StatusService.State();
        using var a = state.BeginScope("explicit operation");
        using var b = state.BeginScope("silent operation");
        a.End("explicit completion");
        Assert.True(state.Snapshot().Busy);
        b.Dispose();
        Assert.False(state.Snapshot().Busy);
        Assert.Equal("explicit completion", state.Snapshot().Message);
        using (state.BeginScope("new cycle")) { }
        // Silent completion is not a new result.
        Assert.Equal("explicit completion", state.Snapshot().Message);
    }

    [Fact]
    public void UnmatchedIdleWhileBusyDoesNotReplaceOwnedCompletion()
    {
        var state = new StatusService.State();
        using var a = state.BeginScope("owned operation");
        using var b = state.BeginScope("other operation");
        a.End("owned completion");
        state.SetIdle("unmatched notice");
        Assert.Contains("other operation", state.Snapshot().Message);
        b.Dispose();
        Assert.False(state.Snapshot().Busy);
        Assert.Equal("owned completion", state.Snapshot().Message);
    }

    [Fact]
    public async Task GracefulExitRefusesHeavyWorkThenClosesAdmission()
    {
        var core = new OperationCoordinator(() => 2);
        using var active = await core.AcquireAsync(CoreWork.Backup, CorePriority.User);
        var pending = core.AcquireAsync(CoreWork.Cleanup, CorePriority.User);
        Assert.False(core.TryStopWhenSafe());
        active.Dispose();
        // Admission is synchronous under the coordinator gate; do not time the thread pool.
        Assert.True(pending.IsCompletedSuccessfully);
        Assert.Equal(1, core.ActiveCount);
        Assert.Equal(0, core.PendingCount);
        using var cleanup = await pending;
        Assert.False(core.TryStopWhenSafe());
        cleanup.Dispose();
        Assert.True(core.TryStopWhenSafe());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => core.AcquireAsync(CoreWork.Repair, CorePriority.User));
    }

    [Fact]
    public async Task RepeatedNoncancellableHandoffsDoNotAccumulatePendingWork()
    {
        var core = new OperationCoordinator(() => 2);
        for (int i = 0; i < 250; i++)
        {
            using var first = await core.AcquireAsync(CoreWork.Backup, CorePriority.User);
            var pending = core.AcquireAsync(CoreWork.Cleanup, CorePriority.User);
            Assert.False(pending.IsCompleted);
            Assert.Equal(1, core.PendingCount);
            first.Dispose();
            Assert.True(pending.IsCompletedSuccessfully);
            using var next = await pending;
            Assert.Equal(1, core.ActiveCount);
            Assert.Equal(0, core.PendingCount);
        }
        Assert.Equal(0, core.ActiveCount);
        Assert.True(core.TryStopWhenSafe());
    }

    [Fact]
    public async Task CompatibleUserReadsStillRunTogether()
    {
        var core = new OperationCoordinator(() => 1);
        using var first = await core.AcquireAsync(CoreWork.CleanupScan, CorePriority.User);
        var secondTask = core.AcquireAsync(CoreWork.UpdateScan, CorePriority.User);
        Assert.True(secondTask.IsCompletedSuccessfully);
        using var second = await secondTask;
        Assert.Equal(2, core.ActiveCount);
        Assert.Equal(0, core.PendingCount);
    }

    [Fact]
    public async Task CancelledQueuedRequestReleasesItsQueueSlot()
    {
        var core = new OperationCoordinator(() => 2);
        using var first = await core.AcquireAsync(CoreWork.Backup, CorePriority.User);
        using var cancel = new System.Threading.CancellationTokenSource();
        var pending = core.AcquireAsync(CoreWork.Cleanup, CorePriority.User, cancel.Token);
        Assert.Equal(1, core.PendingCount);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Equal(0, core.PendingCount);
        first.Dispose();
        Assert.Equal(0, core.ActiveCount);
    }

    [Theory]
    [InlineData(System.Windows.Input.Key.D3, "Health#1")]
    [InlineData(System.Windows.Input.Key.NumPad3, "Health#1")]
    [InlineData(System.Windows.Input.Key.D8, "System#1")]
    [InlineData(System.Windows.Input.Key.NumPad8, "System#1")]
    [InlineData(System.Windows.Input.Key.D1, "Home")]
    [InlineData(System.Windows.Input.Key.D9, "System")]
    [InlineData(System.Windows.Input.Key.F12, null)]
    public void NumericShortcutResolvesExistingDestination(System.Windows.Input.Key key, string? expected)
        => Assert.Equal(expected, OptimizerWpf.MainWindow.ShortcutDestination(key));
}
