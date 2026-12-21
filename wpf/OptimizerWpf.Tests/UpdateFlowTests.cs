using static OptimizerWpf.Tests.CoreWaitEvidence;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests
{
    // 6.9.8: ροή ενημέρωσης (επανασάρωση, ενιαίο τελικό μήνυμα), εικονίδια Edge/Teams, ελαφρύτερες σαρώσεις αρχείων.
    public class UpdateFlowTests
    {
        [Theory]
        [InlineData("1.2.3", true)]
        [InlineData("Unknown", false)]
        [InlineData("1.0\\", false)]
        [InlineData("1.0 --force", false)]
        public void ExactWingetVersionRejectsAmbiguousArguments(string value, bool expected) =>
            Assert.Equal(expected, WingetService.IsExactWingetVersion(value));

        [Fact]
        public void DriverBackupFailureReportsNotStartedRatherThanAttemptedFailures()
        {
            var empty = Array.Empty<string>();
            var summary = OptimizationView.BuildUpdateSummary(empty, empty, empty, empty, empty, empty, 0, false,
                notStarted: new[] { "Driver A", "Driver B" }, driverPrerequisiteFailed: true);
            Assert.Contains(LanguageService.T("Opt_BackupFailedOrCancelled"), summary);
            Assert.Contains(LanguageService.T("Opt_UpdateNotStarted"), summary);
            Assert.Contains("Driver A", summary);
            Assert.Contains("Driver B", summary);
            Assert.DoesNotContain(LanguageService.T("Opt_FilterDrivers") + ": 0 / 2", summary);
        }

        [Fact]
        public void SevenHealthProbesKeepUnknownSeparateFromConfirmedFailure()
        {
            var results = new (int Delta, HealthIssue? Issue)[] {
                (0, null), (0, null), (0, null), (0, null), (0, null),
                HealthScoreService.EvaluateSecurityUpdates(null), HealthScoreService.EvaluateSmart(false)
            };
            var components = HealthScoreService.BuildComponents(results);
            Assert.Equal(100, components.Sum(c => c.Maximum));
            Assert.Null(components[5].Points);
            Assert.Equal(0, components[6].Points);
            Assert.True(WindowsUpdateService.IsSecurityCategory("0FA1201D-4330-4FA8-8AE9-B877473B6441"));
            Assert.False(WindowsUpdateService.IsSecurityCategory("not a guid"));
        }

        [Fact]
        public void WuaCombinedCriteriaDoesNotIncludeHiddenOrInstalledUpdates()
        {
            Assert.Equal("IsInstalled=0 and IsHidden=0", WindowsUpdateService.SearchCriteria(true));
            Assert.Equal("IsInstalled=0 and IsHidden=0 and Type='Software'", WindowsUpdateService.SearchCriteria(false));
        }

        [Fact]
        public void WeightedHealthComponentsPreserveUnknownEvidence()
        {
            var results = new (int Delta, HealthIssue? Issue)[] {
                (0, null), (-10, new HealthIssue("reboot", "Restart")),
                (0, new HealthIssue("unknown", "Unknown")), (0, null), (-5, new HealthIssue("old", "RestorePoint"))
            };
            var components = HealthScoreService.BuildComponents(results);
            Assert.Equal(100, components.Sum(c => c.Maximum));
            Assert.Null(components[2].Points);
            Assert.Equal(0, components[1].Points);
            Assert.Equal(7, components[4].Points);
        }

        [Theory]
        [InlineData(2, 0, true)]
        [InlineData(2, 1, false)]
        [InlineData(3, 0, false)]
        [InlineData(4, 0, false)]
        public void WuaRequiresCompleteSearch(int code, int warnings, bool expected) =>
            Assert.Equal(expected, WindowsUpdateService.IsCompleteSearch(code, warnings));

        [Theory]
        [InlineData(0, 0, true)]
        [InlineData(1, 0, false)]
        [InlineData(0, 2, false)]
        public void SecurityCenterRequiresConfirmedHealthyState(int hr, int health, bool expected) =>
            Assert.Equal(expected, HealthScoreService.IsConfirmedHealthyAntivirus(hr, health));

        [Fact]
        public void RetryDoesNotReuseExpiredOrFutureProviderEvidence()
        {
            var now = new DateTime(2026, 12, 11, 12, 0, 0);
            Assert.True(UpdateNotificationService.CanReuseProvider(0, now.AddMinutes(-20), now, 6));
            Assert.False(UpdateNotificationService.CanReuseProvider(null, now, now, 6));
            Assert.False(UpdateNotificationService.CanReuseProvider(1, now.AddHours(-6), now, 6));
            Assert.False(UpdateNotificationService.CanReuseProvider(1, now.AddMinutes(1), now, 6));
        }

        [Fact]
        public void FailedAutomaticUpdateCycleRetriesAfterFifteenMinutes()
        {
            var now = new DateTime(2026, 12, 11, 12, 0, 0);
            Assert.False(UpdateNotificationService.IsCheckDue(now, now.AddMinutes(-1), 6, true, 899999, 1));
            Assert.True(UpdateNotificationService.IsCheckDue(now, now.AddMinutes(-1), 6, true, 900001, 1));
            Assert.False(UpdateNotificationService.IsCheckDue(now, now.AddMinutes(-1), 6, false, 900001, 1));
            Assert.True(UpdateNotificationService.IsCheckDue(now, now.AddHours(1), 6, false, 900001, 1));
        }

        [Theory]
        [InlineData(5, false, false, false, true)]   // αποτελέσματα, χωρίς rescan: μόνο Ενημέρωση
        [InlineData(5, false, false, true, false)]   // μετά την ενημέρωση (rescan): μόνο το γρανάζι, ενεργό
        [InlineData(0, false, false, true, false)]   // καμία εγγραφή και rescan: μόνο γρανάζι
        [InlineData(5, true, false, true, false)]    // σάρωση πάνω από rescan: γρανάζι σε πρόοδο (ανενεργό)
        [InlineData(5, false, true, true, true)]     // νέα ενημέρωση ξεκινά: μόνο Ενημέρωση σε πρόοδο
        public void RescanModeShowsOnlyTheGear(int results, bool scanning, bool installing, bool rescan, bool updateVisible)
        {
            var s = OptimizationView.DecideActionButtons(results, scanning, installing, rescan);
            Assert.Equal(updateVisible, s.UpdateVisible);
            Assert.NotEqual(s.ScanVisible, s.UpdateVisible);
            if (!scanning && !installing && rescan) { Assert.True(s.ScanEnabled); Assert.False(s.UpdateEnabled); }
        }

        [Fact]
        public void OneSummaryHasCorrectCountsPerCategory()
        {
            var original = LanguageService.Current;
            try
            {
                LanguageService.SetLanguage("en");
                var text = OptimizationView.BuildUpdateSummary(new[] { "A", "B" }, new[] { "C [x]" }, new[] { "KB1" }, Array.Empty<string>(), Array.Empty<string>(), new[] { "Drv" }, 1, true);
                var lines = text.Split(Environment.NewLine);
                Assert.Contains(lines, l => l.StartsWith("Apps: 2 / 3") && l.Contains("C [x]"));
                Assert.Contains(lines, l => l.StartsWith("Windows: 1 / 1"));
                Assert.Contains(lines, l => l.StartsWith("Drivers: 0 / 1") && l.Contains("Drv"));
                Assert.DoesNotContain(lines, l => l.StartsWith("Apps: 0"));
            }
            finally { LanguageService.SetLanguage(original); }
        }

        [Fact]
        public void OnlyCategoriesThatRanAppearInTheSummary()
        {
            var text = OptimizationView.BuildUpdateSummary(Array.Empty<string>(), Array.Empty<string>(), new[] { "KB1", "KB2" }, Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(), 0, false);
            Assert.Single(text.Split(Environment.NewLine));
            Assert.Contains("2 / 2", text);
        }

        [Fact]
        public void EdgeAndTeamsDoNotShareTheGenericMicrosoftLogoSource()
        {
            Assert.True(LogoCacheService.HasLogoSource("Microsoft.Edge"));
            Assert.True(LogoCacheService.HasLogoSource("Microsoft.Teams"));
            var edge = LogoCacheService.SourceFor("Microsoft.Edge")!;
            var teams = LogoCacheService.SourceFor("Microsoft.Teams")!;
            Assert.NotEqual(edge.Url, teams.Url);
            Assert.NotEqual(edge.Sha256, teams.Sha256);
            Assert.Contains("microsoft.microsoftedge.stable.png", edge.Url);
            Assert.Contains("msteams.png", teams.Url);
        }

        [Fact]
        public async System.Threading.Tasks.Task LargeFileScanKeepsOnlyTheFiftyBiggestInOrder()
        {
            var dir = Path.Combine(Path.GetTempPath(), "gw_large_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(dir, "sub"));
            try
            {
                for (var i = 1; i <= 60; i++) File.WriteAllBytes(Path.Combine(dir, i % 2 == 0 ? "sub" : "", $"f{i}.bin"), new byte[i * 1024]);
                var top = await AwaitWithCoreEvidence(SystemService.FindLargeFilesInFolderAsync(dir));
                Assert.Equal(50, top.Count);
                Assert.Equal(60 * 1024 / 1024.0 / 1024.0, top[0].SizeMb, 2);
                Assert.True(top.Zip(top.Skip(1), (a, b) => a.SizeMb >= b.SizeMb).All(x => x));
                Assert.DoesNotContain(top, t => t.Path.EndsWith("f1.bin") || t.Path.EndsWith("f10.bin"));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public async System.Threading.Tasks.Task DuplicateScanSeparatesFilesThatOnlyDifferAfterTheFirstBlock()
        {
            var dir = Path.Combine(Path.GetTempPath(), "gw_dup_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var a = new byte[200 * 1024]; new Random(1).NextBytes(a);
                var b = (byte[])a.Clone(); b[^1] ^= 0xFF;   // same size, same first 64 KB, different tail
                File.WriteAllBytes(Path.Combine(dir, "a1.bin"), a);
                File.WriteAllBytes(Path.Combine(dir, "a2.bin"), a);
                File.WriteAllBytes(Path.Combine(dir, "b.bin"), b);
                var dups = await AwaitWithCoreEvidence(SystemService.FindDuplicatesInFolderAsync(dir));
                Assert.Equal(2, dups.Count);
                Assert.DoesNotContain(dups, d => d.Path.EndsWith("b.bin"));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public async System.Threading.Tasks.Task SharedDuplicateScanPreservesGroupsAndDeduplicatesOverlappingRoots()
        {
            var dir = Path.Combine(Path.GetTempPath(), "gw_dup_shared_" + Guid.NewGuid().ToString("N"));
            var child = Path.Combine(dir, "child");
            Directory.CreateDirectory(child);
            try
            {
                var a = new byte[128 * 1024]; new Random(2).NextBytes(a);
                var b = (byte[])a.Clone(); b[^1] ^= 1;
                File.WriteAllBytes(Path.Combine(dir, "a.bin"), a);
                File.WriteAllBytes(Path.Combine(child, "a2.bin"), a);
                File.WriteAllBytes(Path.Combine(child, "b.bin"), b);
                var group = Assert.Single(await AwaitWithCoreEvidence(
                    DuplicateFileService.ScanRootsAsync(new[] { dir, child, dir }, a.Length)));
                Assert.Equal(2, group.Paths.Count);
                Assert.Equal(a.Length, group.SizeBytes);
                Assert.DoesNotContain(group.Paths, p => p.EndsWith("b.bin"));
                Assert.Empty(await AwaitWithCoreEvidence(
                    DuplicateFileService.ScanRootsAsync(new[] { dir }, a.Length - 1)));
                var cancelled = new System.Threading.CancellationToken(true);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    DuplicateFileService.ScanAsync(dir, ct: cancelled));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public async System.Threading.Tasks.Task DuplicateDetailedScanReportsLimitAndReviewNeverPreselectsDeletion()
        {
            var dir = Path.Combine(Path.GetTempPath(), "gw_dup_limit_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                foreach (var name in new[] { "a.bin", "b.bin", "c.bin" })
                    File.WriteAllText(Path.Combine(dir, name), "identical");
                var limited = await AwaitWithCoreEvidence(DuplicateFileService.ScanDetailedAsync(
                    new[] { dir }, 100, maxObserved: 2));
                Assert.True(limited.LimitReached);
                Assert.True(limited.Incomplete);
                Assert.Equal(2, limited.ObservedFiles);
                var group = Assert.Single(limited.Groups);
                var vm = new OptimizerWpf.Views.DuplicateGroupVm(group);
                Assert.All(vm.Files, row => Assert.False(row.IsSelected));
                var full = await AwaitWithCoreEvidence(DuplicateFileService.ScanDetailedAsync(new[] { dir }, 100));
                Assert.False(full.Incomplete);
                Assert.Equal(3, Assert.Single(full.Groups).Paths.Count);
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void ReadOnlyWuaScanOwnsOnlyLocalReferencesAndCleansUpBeforeReleasingJob()
        {
            var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
            var source = System.IO.File.ReadAllText(System.IO.Path.Combine(dir!.FullName, "OptimizerWpf", "Services", "WindowsUpdateService.cs"));
            Assert.Contains("Marshal.ReleaseComObject(value)", source);
            Assert.DoesNotContain("Marshal.FinalReleaseComObject(", source);
            Assert.Contains("using var rowScope = new LocalComReferences();", source);
            Assert.Contains("scope.Own((object)result.Updates)", source);
            Assert.Contains("finally { ReleaseLocalCom((object)job); }", source);
            Assert.Contains("finally { GC.KeepAlive(callback); }", source);
            Assert.Contains("if (!(bool)searcher.Online) return Fail", source);
        }
    }
}
