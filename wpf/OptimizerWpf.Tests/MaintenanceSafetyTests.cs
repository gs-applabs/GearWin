using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class MaintenanceSafetyTests
{
    [Theory]
    [InlineData("\"C:\\Program Files\\Vendor\\app.exe\" /silent", @"C:\Program Files\Vendor\app.exe")]
    [InlineData(@"C:\Tools\app.exe /silent", @"C:\Tools\app.exe")]
    [InlineData(@"C:\Program Files\Vendor\app.exe /silent", null)]
    [InlineData(@"msiexec.exe /x {GUID}", null)]
    [InlineData(@"rundll32.exe example.dll,Run", null)]
    [InlineData("\"C:\\Tools\\app.exe", null)]
    public void RegistryCommandParsingDoesNotGuess(string command, string? expected)
        => Assert.Equal(expected, HealthCleanupService.GetExePath(command));

    [Theory]
    [InlineData(@"\\server\share\missing.exe")]
    [InlineData(@"relative.exe")]
    [InlineData(@"C:\")]
    [InlineData(@"C:\%GEARWIN_UNDEFINED_TEST_VAR%\missing.exe")]
    public void UncertainPathsAreNeverClassifiedAsMissing(string path)
        => Assert.False(HealthCleanupService.IsConfirmedMissingLocalPath(path));

    [Fact]
    public void MissingRegistryPathRejectsAmbiguousNamesBeforeMissingAncestor()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gw_missing_" + System.Guid.NewGuid().ToString("N"));
        Assert.True(HealthCleanupService.IsConfirmedMissingLocalPath(System.IO.Path.Combine(root, "app.exe")));
        Assert.False(HealthCleanupService.IsConfirmedMissingLocalPath(System.IO.Path.Combine(root, "app.exe:stream")));
        Assert.False(HealthCleanupService.IsConfirmedMissingLocalPath(System.IO.Path.Combine(root, "*.exe")));
    }

    [Theory]
    [InlineData("{\"Name\":\"C:\\\\Old\\\\App.exe.FriendlyAppName\",\"Value\":\"Example\"}", true)]
    [InlineData("{\"Name\":\"C:\\\\Old\\\\App.exe.FriendlyAppName\",\"Value\":null}", false)]
    [InlineData("{\"Name\":\"C:\\\\Old\\\\App.exe.FriendlyAppName\",\"Value\":\"One\",\"Value\":\"Two\"}", false)]
    [InlineData("{\"Name\":\"C:\\\\Old\\\\App.exe.FriendlyAppName\",\"Value\":\"One\",\"Extra\":true}", false)]
    [InlineData("{\"Name\":\"Unknown\",\"Value\":\"One\"}", false)]
    [InlineData("[]", false)]
    public void RegistryBackupParserRejectsMalformedOrAmbiguousRecords(string json, bool valid)
    {
        using var stream = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        if (valid) Assert.Equal("Example", HealthCleanupService.ParseMuiBackup(stream).Value);
        else Assert.Throws<System.IO.InvalidDataException>(() => HealthCleanupService.ParseMuiBackup(stream));
    }

    [Fact]
    public void RegistryBackupStateRequiresExactValueAndType()
    {
        Assert.Equal(RegistryBackupState.Ready, HealthCleanupService.ClassifyMuiValue("saved", null, null));
        Assert.Equal(RegistryBackupState.AlreadyRestored, HealthCleanupService.ClassifyMuiValue("saved", "saved", Microsoft.Win32.RegistryValueKind.String));
        Assert.Equal(RegistryBackupState.Conflict, HealthCleanupService.ClassifyMuiValue("saved", "saved", Microsoft.Win32.RegistryValueKind.ExpandString));
        Assert.Equal(RegistryBackupState.Conflict, HealthCleanupService.ClassifyMuiValue("saved", "changed", Microsoft.Win32.RegistryValueKind.String));
        Assert.Equal(RegistryBackupState.Conflict, HealthCleanupService.ClassifyMuiValue("saved", 1, Microsoft.Win32.RegistryValueKind.DWord));
    }

    [Theory]
    [InlineData(RegistryBackupState.Ready, true)]
    [InlineData(RegistryBackupState.AlreadyRestored, false)]
    [InlineData(RegistryBackupState.Conflict, false)]
    [InlineData(RegistryBackupState.Legacy, false)]
    [InlineData(RegistryBackupState.Invalid, false)]
    [InlineData(RegistryBackupState.Unverified, false)]
    public void RegistryRestoreRowUsesVerifiedStateNotFileExtension(RegistryBackupState state, bool allowed)
    {
        var entry = new RegistryBackupEntry("backup.json", @"C:\Backup\backup.json", System.DateTime.Now, 100) { State = state };
        Assert.Equal(allowed, new OptimizerWpf.Views.RegistryBackupRow(entry).CanRestore);
    }

    [Fact]
    public void RegistryBackupParserRejectsOversizedInput()
    {
        using var stream = new System.IO.MemoryStream(new byte[1024 * 1024 + 1]);
        Assert.Throws<System.IO.InvalidDataException>(() => HealthCleanupService.ParseMuiBackup(stream));
    }

    [Theory]
    [InlineData(true, 1, 1, true)]
    [InlineData(true, 0, 1, false)]
    [InlineData(false, 0, 1, false)]
    public void ProfileRestoreDoesNotOverwriteIndependentChanges(bool exists, int value, int applied, bool owned)
        => Assert.Equal(owned, PowerModeService.StillOwned(exists, value, applied));

    [Fact]
    public void GameSaveBackupVerifiesArchiveBeforeReplacing()
    {
        var temp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(temp);
        try
        {
            var saves = System.IO.Path.Combine(temp, "Saves");
            System.IO.Directory.CreateDirectory(saves);
            var save = System.IO.Path.Combine(saves, "game.sav");
            var archive = System.IO.Path.Combine(temp, "backup.zip");
            System.IO.File.WriteAllText(save, "new save");
            System.IO.File.WriteAllText(archive, "last good backup");
            using (var locked = System.IO.File.Open(save, System.IO.FileMode.Open, System.IO.FileAccess.ReadWrite, System.IO.FileShare.None))
            {
                Assert.False(GameSaveBackupService.BackupFolders(new[] { saves }, archive));
                Assert.Equal("last good backup", System.IO.File.ReadAllText(archive));
            }
            Assert.True(GameSaveBackupService.BackupFolders(new[] { saves }, archive));
            using var zip = System.IO.Compression.ZipFile.OpenRead(archive);
            using var reader = new System.IO.StreamReader(zip.GetEntry("Saves/game.sav")!.Open());
            Assert.Equal("new save", reader.ReadToEnd());
        }
        finally { System.IO.Directory.Delete(temp, true); }
    }

    [Fact]
    public void GameSaveBackupRefusesDestinationWithinSource()
    {
        var temp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(temp);
        try
        {
            var archive = System.IO.Path.Combine(temp, "backup.zip");
            System.IO.File.WriteAllText(archive, "old");
            Assert.False(GameSaveBackupService.BackupFolders(new[] { temp }, archive));
            Assert.Equal("old", System.IO.File.ReadAllText(archive));
        }
        finally { System.IO.Directory.Delete(temp, true); }
    }

    [Theory]
    [InlineData(@"C:\Temp\Opsis\config.json", true)]
    [InlineData(@"C:\Temp\Microsoft\PowerToys\config.json", true)]
    [InlineData(@"C:\Temp\GEARWIN\state.json", true)]
    [InlineData(@"C:\Temp\User.lnk", true)]
    [InlineData(@"C:\Temp\Website.URL", true)]
    [InlineData(@"C:\Temp\MyGearWinNotes\old.txt", false)]
    [InlineData(@"C:\Temp\ordinary.txt", false)]
    public void MaintenanceProtectionUsesComponentsAndShortcuts(string path, bool expected) =>
        Assert.Equal(expected, MaintenancePaths.IsProtectedMaintenancePath(path));

    [Theory]
    [InlineData("00000000-0000-0000-0000-000000000001|1", true)]
    [InlineData("00000000-0000-0000-0000-000000000000|1", false)]
    [InlineData("00000000-0000-0000-0000-000000000001|0", false)]
    [InlineData("00000000-0000-0000-0000-000000000001|-1", false)]
    [InlineData("title|1", false)]
    [InlineData("00000000-0000-0000-0000-000000000001| 1", false)]
    public void WindowsUpdateRequiresExactIdentity(string rowId, bool expected) =>
        Assert.Equal(expected, WindowsUpdateService.TryParseRowId(rowId, out _, out _));

    [Theory]
    [InlineData(2, 2, 0, true)]
    [InlineData(3, 2, 0, false)]
    [InlineData(2, 3, 0, false)]
    [InlineData(2, 2, -1, false)]
    [InlineData(4, 4, -1, false)]
    public void WindowsUpdateRequiresPerItemSuccess(int aggregate, int item, int hresult, bool expected) =>
        Assert.Equal(expected, WindowsUpdateService.ExactOperationSuccess(aggregate, item, hresult));

    [Fact]
    public void AggregateBrowserPlanDeduplicatesOnlyActualNestedRoots()
    {
        var roots = HealthCleanupService.UniqueCacheRoots(new[] {
            @"C:\Cache\Nested", @"C:\Cache\", @"c:\cache", @"C:\Cache2", "relative" });
        Assert.Equal(2, roots.Count);
        Assert.Contains(roots, path => string.Equals(path, @"C:\Cache", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(roots, path => string.Equals(path, @"C:\Cache2", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CleanupPreservesRecentAndLockedFilesAndCountsRemovedBytes()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(root);
        try
        {
            var old = System.IO.Path.Combine(root, "old.txt");
            var recent = System.IO.Path.Combine(root, "recent.txt");
            var locked = System.IO.Path.Combine(root, "locked.txt");
            System.IO.File.WriteAllBytes(old, new byte[128]);
            System.IO.File.WriteAllBytes(recent, new byte[256]);
            System.IO.File.WriteAllBytes(locked, new byte[512]);
            System.IO.File.SetLastWriteTimeUtc(old, System.DateTime.UtcNow.AddDays(-10));
            System.IO.File.SetLastWriteTimeUtc(locked, System.DateTime.UtcNow.AddDays(-10));
            using (var hold = System.IO.File.Open(locked, System.IO.FileMode.Open, System.IO.FileAccess.ReadWrite, System.IO.FileShare.None))
                Assert.Equal(128L, MaintenancePaths.CleanFiles(root, System.TimeSpan.FromDays(7)));
            Assert.False(System.IO.File.Exists(old));
            Assert.True(System.IO.File.Exists(recent));
            Assert.True(System.IO.File.Exists(locked));
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Fact]
    public async System.Threading.Tasks.Task VaultRoundTripPreservesOriginalAndRefusesOverwrite()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(root);
        try
        {
            var source = System.IO.Path.Combine(root, "source");
            System.IO.Directory.CreateDirectory(source);
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(source, "empty"));
            var file = System.IO.Path.Combine(source, "file.txt");
            System.IO.File.WriteAllText(file, "original");
            await FolderLockService.LockFolderAsync(source, "fixture-password");
            var vault = source + FolderLockService.VaultExtension;
            Assert.True(System.IO.File.Exists(vault));
            Assert.Equal("original", System.IO.File.ReadAllText(file));
            await Assert.ThrowsAsync<System.IO.IOException>(() => FolderLockService.UnlockFolderAsync(vault, "fixture-password", source));
            var restore = System.IO.Path.Combine(root, "restored");
            await FolderLockService.UnlockFolderAsync(vault, "fixture-password", restore);
            Assert.Equal("original", System.IO.File.ReadAllText(System.IO.Path.Combine(restore, "file.txt")));
            Assert.True(System.IO.Directory.Exists(System.IO.Path.Combine(restore, "empty")));
            Assert.True(System.IO.File.Exists(vault));
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Fact]
    public async System.Threading.Tasks.Task MalformedVaultDoesNotCreateRestoreDestination()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(root);
        try
        {
            var vault = System.IO.Path.Combine(root, "bad.vault");
            System.IO.File.WriteAllBytes(vault, new byte[3]);
            var restore = System.IO.Path.Combine(root, "restore");
            await Assert.ThrowsAsync<System.IO.InvalidDataException>(() => FolderLockService.UnlockFolderAsync(vault, "fixture-password", restore));
            Assert.False(System.IO.Directory.Exists(restore));
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("Opera")]
    [InlineData("OperaGX")]
    public async System.Threading.Tasks.Task BrowserCleanupNeverDeletesProfileData(string browser)
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(root);
        try
        {
            var cache = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, "Cache")).FullName;
            var cached = System.IO.Path.Combine(cache, "old-cache");
            var bookmarks = System.IO.Path.Combine(root, "Bookmarks");
            var logins = System.IO.Path.Combine(root, "Login Data");
            foreach (var file in new[] { cached, bookmarks, logins })
            {
                System.IO.File.WriteAllBytes(file, new byte[64]);
                System.IO.File.SetLastWriteTimeUtc(file, System.DateTime.UtcNow.AddDays(-10));
            }
            var entry = new BrowserCacheEntry(browser, browser, new[] { root });
            Assert.Equal(64L, await HealthCleanupService.ClearBrowserCacheAsync(entry));
            Assert.False(System.IO.File.Exists(cached));
            Assert.True(System.IO.File.Exists(bookmarks));
            Assert.True(System.IO.File.Exists(logins));
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("ObsoleteMuiCache", @"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache", @"C:\Old\App.exe.FriendlyAppName", true)]
    [InlineData("OrphanedStartupEntry", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", "App", false)]
    [InlineData("MissingUninstaller", @"HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall\App", null, false)]
    [InlineData("ObsoleteMuiCache", @"HKLM\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache", @"C:\Old\App.exe.FriendlyAppName", false)]
    [InlineData("ObsoleteMuiCache", @"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache", "Unknown", false)]
    public void RegistryCleanerOnlyMutatesAllowlistedDisplayCache(string category, string path, string? name, bool expected)
        => Assert.Equal(expected, HealthCleanupService.CanDeleteFinding(new RegistryFinding(category, "", path, name)));

    [Fact]
    public void SettingsPersistenceSkipsIdenticalContent()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(root);
        try
        {
            var path = System.IO.Path.Combine(root, "settings.json");
            Assert.True(AppSettingsService.WriteIfChanged(path, "{}", null));
            System.IO.File.SetLastWriteTimeUtc(path, System.DateTime.UtcNow.AddDays(-1));
            var timestamp = System.IO.File.GetLastWriteTimeUtc(path);
            Assert.False(AppSettingsService.WriteIfChanged(path, "{}", "{}"));
            Assert.Equal(timestamp, System.IO.File.GetLastWriteTimeUtc(path));
            Assert.True(AppSettingsService.WriteIfChanged(path, "{\"Language\":\"el\"}", "{}"));
            Assert.Equal("{\"Language\":\"el\"}", System.IO.File.ReadAllText(path));
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Fact]
    public void SettingsBackupPreservesPreviousValidVersionAndDetectsExternalEdit()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(root);
        try
        {
            var path = System.IO.Path.Combine(root, "settings.json");
            var first = System.Text.Json.JsonSerializer.Serialize(new AppSettings { Language = "el" });
            var second = System.Text.Json.JsonSerializer.Serialize(new AppSettings { Language = "en" });
            Assert.True(AppSettingsService.WriteSettingsWithBackup(path, first, null));
            Assert.True(AppSettingsService.WriteSettingsWithBackup(path, second, first));
            Assert.Equal(first, System.IO.File.ReadAllText(path + ".bak"));
            Assert.False(AppSettingsService.WriteSettingsWithBackup(path, second, second));
            System.IO.File.WriteAllText(path, first);
            Assert.Throws<System.IO.IOException>(() => AppSettingsService.WriteSettingsWithBackup(path, second, second));
            Assert.Equal(first, System.IO.File.ReadAllText(path));
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Fact]
    public void SettingsRecoveryPreservesCorruptOriginalAndValidBackup()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(root);
        try
        {
            var path = System.IO.Path.Combine(root, "settings.json");
            var good = System.Text.Json.JsonSerializer.Serialize(new AppSettings { Language = "en" });
            System.IO.File.WriteAllText(path, "{broken");
            System.IO.File.WriteAllText(path + ".bak", good);
            Assert.Equal("en", AppSettingsService.TryRecoverSettings(path)!.Language);
            Assert.Equal("{broken", System.IO.File.ReadAllText(path));
            Assert.True(AppSettingsService.WriteSettingsWithBackup(path, good, null, explicitRepair: true));
            Assert.Equal("{broken", System.IO.File.ReadAllText(Assert.Single(System.IO.Directory.GetFiles(root, "*.corrupt.*"))));
            Assert.Equal(good, System.IO.File.ReadAllText(path + ".bak"));
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(0L, 0L, false)]
    [InlineData(8589934592L, 4294967296L, false)]
    [InlineData(8589934592L, 268435456L, true)]
    [InlineData(17179869184L, 1073741824L, true)]
    public void MemoryMaintenanceRequiresRealPressure(long total, long available, bool expected)
        => Assert.Equal(expected, MemoryCleanerService.NeedsMaintenance(new MemoryCleanerService.MemoryStats(total, available, 0, 0, 0)));

    [Theory]
    [InlineData(12, 10, 1, 1, 11, true)]
    [InlineData(10, 10, 1, 1, 11, false)]
    [InlineData(11, 10, 1, 1, 11, false)]
    [InlineData(12, 10, 0, 1, 11, false)]
    [InlineData(12, 10, 2, 1, 11, false)]
    [InlineData(12, 10, 1, 1, -1, false)]
    [InlineData(12, 10, 0, 0, 11, false)]
    public void MemoryTrimRequiresOwnInteractiveSessionAndKnownBackgroundProcess(
        int pid, int current, int session, int ownSession, int foreground, bool expected) =>
        Assert.Equal(expected, SystemService.CanTrimProcess(pid, current, session, ownSession, foreground));

    [Theory]
    [InlineData(1.0, true, 2.0)]
    [InlineData(4.0, true, 4.0)]
    [InlineData(1.0, false, 8.0)]
    [InlineData(4.0, false, 8.0)]
    public void HomePollingRespectsVisibilityAndPerformanceFloor(double configured, bool active, double expected)
        => Assert.Equal(expected, OptimizerWpf.Views.HomeView.PollSeconds(configured, active));

    [Theory]
    [InlineData(1000L, 0L, true)]
    [InlineData(3999L, 1000L, false)]
    [InlineData(4000L, 1000L, true)]
    public void SensorRefreshIsCoalesced(long now, long last, bool expected)
        => Assert.Equal(expected, SensorService.RefreshDue(now, last));

    [Theory]
    [InlineData(14999L, 0L, true)]
    [InlineData(15000L, 0L, false)]
    [InlineData(1L, 2L, false)]
    public void HealthSnapshotHasBoundedFreshness(long now, long previous, bool expected)
        => Assert.Equal(expected, HealthScoreService.IsFresh(now, previous));

    [Theory]
    [InlineData(true, false, "UserTemp,ThumbnailCache")]
    [InlineData(false, true, "BrowserCache")]
    [InlineData(true, true, "UserTemp,ThumbnailCache,BrowserCache")]
    [InlineData(false, false, "")]
    public void UnifiedMaintenancePlanNeverIncludesRiskyCategories(bool space, bool browser, string expected)
    {
        var items = new[]
        {
            new QuickCleanItem("UserTemp", "", 100, true),
            new QuickCleanItem("ThumbnailCache", "", 100, true),
            new QuickCleanItem("BrowserCache", "", 100, false),
            new QuickCleanItem("RecycleBin", "", 100, true),
            new QuickCleanItem("WindowsTemp", "", 100, true),
            new QuickCleanItem("WindowsUpdateCache", "", 100, true),
            new QuickCleanItem("UserTemp", "", 100, true)
        };
        Assert.Equal(expected, string.Join(",", SystemMaintenanceService.BuildCleanupPlan(items, space, browser)));
    }

    [Fact]
    public void ReviewedCleanupRejectsMissingDuplicateAndIncompleteSelectedCategories()
    {
        var temp = new QuickCleanItem("UserTemp", "", 100, true);
        var thumbnails = new QuickCleanItem("ThumbnailCache", "", 0, true);
        Assert.Throws<System.IO.IOException>(() => SystemMaintenanceService.BuildReviewedCleanup(new[] { temp }, true, false));
        Assert.Throws<System.IO.IOException>(() => SystemMaintenanceService.BuildReviewedCleanup(new[] { temp, temp, thumbnails }, true, false));
        Assert.Throws<System.IO.IOException>(() => SystemMaintenanceService.BuildReviewedCleanup(new[] { temp, thumbnails with { IsComplete = false } }, true, false));
        var review = SystemMaintenanceService.BuildReviewedCleanup(new[] { temp, thumbnails }, true, false);
        Assert.Equal(100L, review["UserTemp"]);
        Assert.False(review.ContainsKey("ThumbnailCache"));
    }

    [Theory]
    [InlineData(0L, true)]
    [InlineData(99L, true)]
    [InlineData(100L, true)]
    [InlineData(101L, false)]
    [InlineData(-1L, false)]
    public void RecheckDoesNotAdmitGrowthOrInvalidSize(long bytes, bool expected)
    {
        var approved = new System.Collections.Generic.Dictionary<string, long> { ["UserTemp"] = 100 };
        var actual = new System.Collections.Generic.Dictionary<string, long> { ["UserTemp"] = bytes };
        Assert.Equal(expected, QuickCleanService.ReviewedEstimateStillAdmitted(approved, actual, System.Array.Empty<string>()));
    }

    [Fact]
    public void RecheckRejectsMissingExtraAndIncompleteCategories()
    {
        var approved = new System.Collections.Generic.Dictionary<string, long> { ["UserTemp"] = 100 };
        var actual = new System.Collections.Generic.Dictionary<string, long> { ["UserTemp"] = 100 };
        Assert.False(QuickCleanService.ReviewedEstimateStillAdmitted(approved, actual, new[] { "UserTemp" }));
        actual["BrowserCache"] = 1;
        Assert.False(QuickCleanService.ReviewedEstimateStillAdmitted(approved, actual, System.Array.Empty<string>()));
        actual.Clear();
        Assert.False(QuickCleanService.ReviewedEstimateStillAdmitted(approved, actual, System.Array.Empty<string>()));
    }

    [Fact]
    public void IncompleteHealthCheckNeverDisplaysPerfectScore()
    {
        var result = new HealthResult(100, new[] { new HealthIssue("Unavailable", "Unknown") });
        Assert.False(result.IsComplete);
        Assert.Equal("—", result.DisplayScore);
        var known = new HealthResult(100, System.Array.Empty<HealthIssue>());
        Assert.True(known.IsComplete);
        Assert.Equal("100", known.DisplayScore);
    }

    [Theory]
    [InlineData(1, null, null)]
    [InlineData(0, null, false)]
    [InlineData(1, 1, true)]
    public void FirewallUnknownIsNotConfirmedOn(int? first, int? second, bool? expected)
        => Assert.Equal(expected, SecurityStatusService.AllEnabled(new[] { first, second }));

    [Fact]
    public void CleanupEstimateExcludesRecentFiles()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(root);
        try
        {
            var old = System.IO.Path.Combine(root, "old.txt");
            System.IO.File.WriteAllBytes(old, new byte[128]);
            System.IO.File.SetLastWriteTimeUtc(old, System.DateTime.UtcNow.AddDays(-10));
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(root, "recent.txt"), new byte[512]);
            Assert.Equal(128L, MaintenancePaths.MeasureFiles(root, System.TimeSpan.FromDays(7)));
            Assert.Equal(128L, MaintenancePaths.CleanFiles(root, System.TimeSpan.FromDays(7)));
            Assert.Equal(0L, MaintenancePaths.MeasureFiles(root, System.TimeSpan.FromDays(7)));
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Fact]
    public async System.Threading.Tasks.Task CommonCleanupGateSerializesWorkers()
    {
        int active = 0, max = 0;
        long Work()
        {
            var n = System.Threading.Interlocked.Increment(ref active);
            if (n > max) max = n;
            System.Threading.Thread.Sleep(60);
            System.Threading.Interlocked.Decrement(ref active);
            return 1;
        }
        var a = QuickCleanService.RunExclusiveAsync(Work);
        var b = QuickCleanService.RunExclusiveAsync(Work);
        Assert.Equal(new long[] { 1, 1 }, await System.Threading.Tasks.Task.WhenAll(a, b));
        Assert.Equal(1, max);
    }

    [Theory]
    [InlineData(true, false, 300L)]
    [InlineData(false, true, 400L)]
    [InlineData(true, true, 700L)]
    [InlineData(false, false, 0L)]
    public void CleanupReviewMatchesExecutionPolicy(bool space, bool browser, long selected)
    {
        var items = new[]
        {
            new QuickCleanItem("UserTemp", "Temp", 200, true),
            new QuickCleanItem("ThumbnailCache", "Thumbnails", 100, true),
            new QuickCleanItem("BrowserCache", "Browser", 400, false),
            new QuickCleanItem("RecycleBin", "Recycle bin", 900, true),
            new QuickCleanItem("WindowsUpdateCache", "Update", 800, true)
        };
        var review = OptimizerWpf.Views.HealthCheckWindow.BuildCleanupReview(items, space, browser, true);
        Assert.Equal((long?)700, review.Available);
        Assert.Equal((long?)selected, review.Selected);
        Assert.Equal(0d, review.Rows.Single(r => r.Label == "Recycle bin").Share);
        Assert.Equal("—", review.Rows.Single(r => r.Label == "Update").Mark);
        Assert.Equal(100d, review.Rows.Sum(r => r.Share), 6);
    }

    [Theory]
    [InlineData(0L, false)]
    [InlineData(400L, false)]
    [InlineData(-1L, true)]
    public void CleanupSummaryDoesNotLabelUnknownBytesAsMeasured(long bytes, bool complete)
        => Assert.Equal(LanguageService.T("Opt_Unknown"),
            OptimizerWpf.Views.HealthCheckWindow.CleanupAmountLabel(bytes, complete));

    [Fact]
    public void CleanupSummaryRetainsMeasuredZero()
        => Assert.Equal(QuickCleanService.FormatSize(0),
            OptimizerWpf.Views.HealthCheckWindow.CleanupAmountLabel(0, true));

    [Fact]
    public void ScoreSummaryDoesNotClaimZeroFindingsForUnknownEvidence()
    {
        Assert.Equal(LanguageService.T("Check_NoCompleteData"),
            OptimizerWpf.Views.HealthCheckWindow.ScoreFindingLabel(null));
        var result = new HealthResult(0, System.Array.Empty<HealthIssue>())
        {
            Components = new[] { new HealthComponent("SMART", 15, null) }
        };
        Assert.Equal(LanguageService.T("Check_NoCompleteData"),
            OptimizerWpf.Views.HealthCheckWindow.ScoreFindingLabel(result));
    }

    [Fact]
    public void CleanupReviewNeverReportsIncompleteInventoryAsKnown()
    {
        var items = new[] { new QuickCleanItem("UserTemp", "Temp", 200, true) { IsComplete = false } };
        var review = OptimizerWpf.Views.HealthCheckWindow.BuildCleanupReview(items, true, true, false);
        Assert.Null(review.Available);
        Assert.Null(review.Selected);
        Assert.Equal("—", Assert.Single(review.Rows).Size);
        Assert.Equal("—", Assert.Single(review.Rows).Mark);
    }

    [Theory]
    [InlineData(0, 8, 0)]
    [InlineData(3, 8, 37)]
    [InlineData(7, 8, 87)]
    [InlineData(8, 8, 100)]
    [InlineData(9, 8, 100)]
    [InlineData(-1, 8, 0)]
    [InlineData(0, 0, 0)]
    public void ScanProgressUsesOnlyCompletedStages(double completed, double maximum, int expected)
        => Assert.Equal(expected, OptimizerWpf.Views.HealthCheckWindow.ScanProgressPercent(completed, maximum));


    [Theory]
    [InlineData(320L, 230L, 90L, true, 320L)]
    [InlineData(320L, 400L, 30L, true, 320L)]
    [InlineData(320L, 230L, 450L, true, 450L)]
    [InlineData(320L, 50L, null, false, null)]
    [InlineData(320L, null, null, false, null)]
    public void CleanupReceiptUsesIndependentMeasurements(long? estimated, long? removed, long? remaining, bool complete, long? scale)
    {
        var receipt = new OptimizerWpf.Views.HealthCheckWindow.CleanupReceiptState(estimated, removed, remaining, complete);
        Assert.Equal(estimated, receipt.Estimated);
        Assert.Equal(removed, receipt.Removed);
        Assert.Equal(remaining, receipt.Remaining);
        Assert.Equal(complete, receipt.Complete);
        Assert.Equal(scale, receipt.Scale);
    }

    [Theory]
    [InlineData(25L, 100L, 25d)]
    [InlineData(150L, 100L, 100d)]
    [InlineData(0L, 0L, 0d)]
    [InlineData(null, 100L, 0d)]
    [InlineData(-1L, 100L, 0d)]
    public void CleanupReceiptComparisonClampsKnownRatios(long? bytes, long? scale, double expected)
        => Assert.Equal(expected, OptimizerWpf.Views.HealthCheckWindow.CleanupReceiptState.Share(bytes, scale));


    [Theory]
    [InlineData(250d, 500d, 50d)]
    [InlineData(0d, 500d, 0d)]
    [InlineData(500d, 500d, 100d)]
    [InlineData(501d, 500d, 0d)]
    [InlineData(-1d, 500d, 0d)]
    [InlineData(0d, 0d, 0d)]
    public void DiskHistoryFreeSpaceRatioUsesValidMeasurements(double free, double total, double expected)
        => Assert.Equal(expected, OptimizerWpf.Views.HealthView.DiskFreePercent(free, total));

}
