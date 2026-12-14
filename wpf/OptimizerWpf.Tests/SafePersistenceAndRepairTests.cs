using System;
using System.IO;
using System.Security.Principal;
using System.Threading.Tasks;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class SafePersistenceAndRepairTests
{
    [Theory]
    [InlineData("S-1-5-32-544", true)]
    [InlineData("S-1-5-18", true)]
    [InlineData("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", true)]
    [InlineData("S-1-5-32-545", false)]
    [InlineData("S-1-5-11", false)]
    [InlineData("S-1-1-0", false)]
    [InlineData("S-1-5-21-1-2-3-1234", false)]
    public void OnlyKnownPrivilegedWritersAreTrusted(string sid, bool expected)
        => Assert.Equal(expected, SecureStorage.IsTrustedWriter(new SecurityIdentifier(sid)));

    [Theory]
    [InlineData("../outside")]
    [InlineData(".xml\\outside")]
    [InlineData(".exe:stream")]
    [InlineData("")]
    public void TempExtensionCannotRedirectStagedFile(string extension)
        => Assert.Throws<ArgumentException>(() => SecureStorage.NewPrivateTempFile("test", extension));

    [Theory]
    [InlineData(10, 20)]
    [InlineData(20, 20)]
    [InlineData(100000, 20)]
    [InlineData(4097, 4096)]
    [InlineData(8195, 4097)]
    [InlineData(65537, 65536)]
    public async Task RepairOutputDrainsAllDataButRetainsBoundedText(int length, int limit)
    {
        using var reader = new StringReader(new string('x', length));
        var result = await HealthCleanupService.ReadBoundedOutputAsync(reader, limit);
        Assert.StartsWith(new string('x', Math.Min(length, limit)), result);
        Assert.Equal(-1, reader.Peek());
        if (length > limit) Assert.Equal(new string('x', limit) + "\n[Output truncated]", result);
        else Assert.Equal(length, result.Length);
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(5, 4)]
    [InlineData(8195, 4097)]
    public async Task SharedPipeReaderKeepsExactPrefixAndDrains(int length, int limit)
    {
        var input = new string('a', length);
        using var reader = new StringReader(input);
        var result = await BoundedProcessOutput.ReadAsync(reader, limit, System.Threading.CancellationToken.None);
        Assert.Equal(input[..Math.Min(length, limit)], result.Text);
        Assert.Equal(length > limit, result.Exceeded);
        Assert.Equal(-1, reader.Peek());
    }

    [Fact]
    public void StaticAddressCheckpointHasStructuralReadbackEquality()
    {
        var record = new StaticIpRecord("{01234567-89ab-cdef-0123-456789abcdef}", new StaticIpv4("192.0.2.3/24", "192.0.2.1"));
        var first = new StaticIpJournal(1, new System.Collections.Generic.List<StaticIpRecord> { record });
        using var stream = new System.IO.MemoryStream(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(first));
        Assert.Equal(first, ProtectedOperationJournal.Parse<StaticIpJournal>(stream, StaticAddressRestore.Validate));
    }

    [Fact]
    public void BulkTrackedRecoveryDistinguishesAbsentFailedAndVerifiedUnits()
    {
        bool a = true, b = true;
        int absentWrites = 0;
        var units = new (string Id, System.Func<bool> Pending, System.Action Restore)[]
        {
            ("absent", () => false, () => absentWrites++),
            ("unreadable", () => throw new System.IO.IOException("fixture"), () => throw new System.Exception()),
            ("retained", () => b, () => { }),
            ("verified", () => a, () => a = false)
        };
        var result = OptimizerWpf.Services.TweakService.RestoreUnits(units);
        Assert.Equal(1, result.Restored);
        Assert.Equal(2, result.Unresolved);
        Assert.False(result.Complete);
        Assert.False(a);
        Assert.True(b);
        Assert.Equal(0, absentWrites);
    }

    [Fact]
    public void SettingsStageIsCompleteAndLeavesNoTemporaryFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gearwin-settings-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "settings.json");
        try
        {
            Assert.True(AppSettingsService.WriteIfChanged(path, "{\"Language\":\"el\"}", null));
            Assert.True(AppSettingsService.WriteIfChanged(path, "{\"Language\":\"en\"}", null));
            Assert.Equal("{\"Language\":\"en\"}", AppSettingsService.ReadSettingsFile(path));
            Assert.False(AppSettingsService.WriteIfChanged(path, "{\"Language\":\"en\"}", "{\"Language\":\"en\"}"));
            Assert.Single(Directory.GetFiles(dir));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void OversizedSettingsAreRejectedBeforeAllocatingEntireDocument()
    {
        var path = Path.Combine(Path.GetTempPath(), "gearwin-settings-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var stream = new FileStream(path, FileMode.CreateNew)) stream.SetLength(16L * 1024 * 1024 + 1);
            Assert.Throws<InvalidDataException>(() => AppSettingsService.ReadSettingsFile(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void MissingPrimaryRecoversBackupWithoutImplicitOverwrite()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gw_missing_settings_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "AppSettings.json");
        try
        {
            Assert.Null(AppSettingsService.RecoverMissingPrimary(path, out var blocked));
            Assert.False(blocked);
            var prior = "{\"Language\":\"en\"}";
            File.WriteAllText(path + ".bak", prior);
            var recovered = AppSettingsService.RecoverMissingPrimary(path, out blocked);
            Assert.True(blocked);
            Assert.Equal("en", recovered!.Language);
            Assert.Throws<IOException>(() => AppSettingsService.WriteSettingsWithBackup(path, "{\"Language\":\"el\"}", null));
            Assert.False(File.Exists(path));
            Assert.Equal(prior, File.ReadAllText(path + ".bak"));
            Assert.True(AppSettingsService.WriteSettingsWithBackup(path, prior, null, explicitRepair: true));
            Assert.Equal(prior, File.ReadAllText(path));
            File.Delete(path);
            File.WriteAllText(path + ".bak", "corrupt");
            Assert.Null(AppSettingsService.RecoverMissingPrimary(path, out blocked));
            Assert.True(blocked);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void MissingPreviouslyPersistedPrimaryIsNotSilentlyRecreated()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gw_deleted_settings_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "AppSettings.json");
        try
        {
            Assert.Throws<IOException>(() => AppSettingsService.WriteSettingsWithBackup(path, "{\"Language\":\"el\"}", "{\"Language\":\"en\"}"));
            Assert.False(File.Exists(path));
            File.WriteAllText(path, "external");
            Assert.Throws<IOException>(() => AppSettingsService.WriteIfChanged(path, "new", null, overwrite: false));
            Assert.Equal("external", File.ReadAllText(path));
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
        }
        finally { Directory.Delete(dir, true); }
    }


    [Fact]
    public void SettingsLateComparisonRefusesChangedPrimaryAndCleansStage()
    {
        var dir = Directory.CreateTempSubdirectory("gw_late_settings_").FullName;
        var path = Path.Combine(dir, "settings.json");
        try
        {
            File.WriteAllText(path, "{\"Language\":\"el\"}");
            Assert.Throws<IOException>(() => AppSettingsService.WriteIfChanged(path, "{\"Language\":\"en\"}",
                null, expectedCurrentText: "{\"Language\":\"de\"}"));
            Assert.Equal("{\"Language\":\"el\"}", File.ReadAllText(path));
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
            Assert.True(AppSettingsService.WriteIfChanged(path, "{\"Language\":\"en\"}", null,
                expectedCurrentText: "{\"Language\":\"el\"}"));
            Assert.Equal("{\"Language\":\"en\"}", File.ReadAllText(path));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void SchedulerReadbackRequiresOneMatchingExecutableAndArguments()
    {
        var xml = TaskSchedulerService.BuildWeeklyTaskXml(@"C:\Program Files\GearWin\GearWin.exe",
            "--scheduled-maintenance", "User", "Maintenance");
        Assert.True(TaskSchedulerService.ActionsMatch(xml, xml));
        Assert.False(TaskSchedulerService.ActionsMatch(xml, xml.Replace("--scheduled-maintenance", "--other")));
        Assert.False(TaskSchedulerService.ActionsMatch(xml, xml.Replace("GearWin.exe", "Other.exe")));
        Assert.False(TaskSchedulerService.ActionsMatch(xml, xml.Replace("</Actions>", "<Exec><Command>other.exe</Command></Exec></Actions>")));
        Assert.False(TaskSchedulerService.ActionsMatch(xml, xml.Replace("</Exec>", "<WorkingDirectory>C:\\Other</WorkingDirectory></Exec>")));
        Assert.False(TaskSchedulerService.ActionsMatch(xml, "<!DOCTYPE Task [<!ENTITY x 'test'>]><Task>&x;</Task>"));
    }

    [Fact]
    public void SettingsExternalUnknownFieldsCannotBeSilentlyOverwritten()
    {
        var dir = Directory.CreateTempSubdirectory("gw_settings_document_").FullName;
        var path = Path.Combine(dir, "settings.json");
        try
        {
            var original = "{\"Language\":\"el\"}";
            var external = "{\"Language\":\"el\",\"FutureOption\":true}";
            File.WriteAllText(path, external);
            var baseline = System.Text.Json.JsonSerializer.Serialize(AppSettingsService.ParseSettings(original));
            Assert.Throws<IOException>(() => AppSettingsService.WriteSettingsWithBackup(path,
                "{\"Language\":\"en\"}", baseline, expectedDocument: original));
            Assert.Equal(external, File.ReadAllText(path));
            Assert.False(File.Exists(path + ".bak"));
            Assert.True(AppSettingsService.SameSettingsDocument(original, "{ \"Language\" : \"el\" }"));
            Assert.Equal(AppSettingsService.SettingsMutexName(path), AppSettingsService.SettingsMutexName(path.ToUpperInvariant()));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("<Sunday />", "<Monday />")]
    [InlineData("<WeeksInterval>1</WeeksInterval>", "<WeeksInterval>2</WeeksInterval>")]
    [InlineData("03:00:00", "04:00:00")]
    [InlineData("HighestAvailable", "LeastPrivilege")]
    [InlineData("InteractiveToken", "Password")]
    [InlineData("<UserId>S-1-5-18</UserId>", "<UserId>S-1-5-19</UserId>")]
    [InlineData("<StartWhenAvailable>true</StartWhenAvailable>", "<StartWhenAvailable>false</StartWhenAvailable>")]
    [InlineData("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>", "<DisallowStartIfOnBatteries>true</DisallowStartIfOnBatteries>")]
    public void WeeklySchedulerReadbackRefusesDifferentPolicy(string original, string replacement)
    {
        var xml = TaskSchedulerService.BuildWeeklyTaskXml(@"C:\GearWin\GearWin.exe", "--auto-maintenance", "S-1-5-18", "Maintenance");
        Assert.True(TaskSchedulerService.WeeklyPolicyMatches(xml, xml));
        Assert.False(TaskSchedulerService.WeeklyPolicyMatches(xml, xml.Replace(original, replacement)));
    }

    [Fact]
    public void WeeklyRegistrationRequiresBothExactActionAndPolicy()
    {
        var xml = TaskSchedulerService.BuildWeeklyTaskXml(@"C:\GearWin\GearWin.exe", "--auto-maintenance", "S-1-5-18", "Maintenance");
        Assert.True(TaskSchedulerService.RegistrationMatches(xml, xml));
        Assert.False(TaskSchedulerService.RegistrationMatches(xml, xml.Replace("--auto-maintenance", "--other")));
        Assert.False(TaskSchedulerService.RegistrationMatches(xml, xml.Replace("<Sunday />", "<Monday />")));
        Assert.False(TaskSchedulerService.RegistrationMatches(xml, xml.Replace("Context=\"Author\"", "Context=\"Other\"")));
    }

    [Fact]
    public void SettingsWriterLeaseRejectsCompetingThreadWithoutChangingFiles()
    {
        var dir = Directory.CreateTempSubdirectory("gw_settings_lease_").FullName;
        var path = Path.Combine(dir, "settings.json");
        try
        {
            var prior = "{\"Language\":\"el\"}";
            File.WriteAllText(path, prior);
            var baseline = System.Text.Json.JsonSerializer.Serialize(AppSettingsService.ParseSettings(prior));
            using (var lease = CoreProcessLease.TryAcquire(AppSettingsService.SettingsMutexName(path)))
            {
                Assert.NotNull(lease);
                // A dedicated thread: a pool task that is waited for can run inline on this thread, and a named mutex
                // is re-entrant for its owner, which would make the competing writer succeed.
                Exception? result = null;
                var competing = new System.Threading.Thread(() => result = Record.Exception(() => AppSettingsService.WriteSettingsWithBackup(
                    path, "{\"Language\":\"en\"}", baseline, expectedDocument: prior)));
                competing.Start();
                competing.Join();
                Assert.IsType<IOException>(result);
                Assert.Equal(prior, File.ReadAllText(path));
                Assert.False(File.Exists(path + ".bak"));
            }
            Assert.True(AppSettingsService.WriteSettingsWithBackup(path, "{\"Language\":\"en\"}", baseline, expectedDocument: prior));
            Assert.Equal(prior, File.ReadAllText(path + ".bak"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void PowerShellMutationUsesAbsoluteExecutableAndStopOnError()
    {
        const string query = "Write-Output 'fixture'";
        var start = BoundedProcessOutput.PowerShellMutationStart(query);
        Assert.Equal(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), start.FileName);
        var script = System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(start.Arguments.Split(' ')[^1]));
        Assert.Contains("$ErrorActionPreference='Stop'", script);
        Assert.Contains(query, script);
        Assert.Contains("-NonInteractive", start.Arguments);
        Assert.False(start.UseShellExecute);
        Assert.True(start.RedirectStandardOutput && start.RedirectStandardError);
    }

    [Theory]
    [InlineData(0, "", false, true)]
    [InlineData(0, "warning", false, false)]
    [InlineData(0, "", true, false)]
    [InlineData(1, "", false, false)]
    public void MutationCompletionRequiresCleanErrorEvidence(int exitCode, string error, bool exceeded, bool expected) =>
        Assert.Equal(expected, BoundedProcessOutput.MutationExitAccepted(exitCode, (error, exceeded)));

    [Theory]
    [InlineData("NetFx3", true, "Enable-WindowsOptionalFeature -Online -FeatureName 'NetFx3' -All -NoRestart")]
    [InlineData("Example'Name", false, "Disable-WindowsOptionalFeature -Online -FeatureName 'Example''Name' -NoRestart")]
    [InlineData("", true, null)]
    [InlineData("bad\nname", false, null)]
    public void FeatureNameIsAlwaysALiteralArgument(string name, bool enabled, string? expected) =>
        Assert.Equal(expected, AdvancedToolsService.FeatureMutationCommand(name, enabled));

    [Theory]
    [InlineData(true, false, @"C:\Windows\Sysnative\Dism.exe")]
    [InlineData(true, true, @"C:\Windows\System32\Dism.exe")]
    [InlineData(false, false, @"C:\Windows\System32\Dism.exe")]
    public void ServicingUsesNativeSystemDirectory(bool os64, bool process64, string expected) =>
        Assert.Equal(expected, HealthCleanupService.NativeServicingPath("Dism.exe", @"C:\Windows\System32", os64, process64));

    [Theory]
    [InlineData("Dism.exe", 0, true, false)]
    [InlineData("Dism.exe", 3010, false, true)]
    [InlineData("Dism.exe", 5, false, false)]
    [InlineData("sfc.exe", 3010, false, false)]
    public void ServicingExitDoesNotMisreportRebootAsFullyCompleted(string file, int code, bool success, bool reboot)
    {
        var result = HealthCleanupService.DescribeServicingExit(file, code, "output");
        Assert.Equal(success, result.Success);
        Assert.Contains("Exit code: " + code, result.Output);
        Assert.Equal(reboot, result.Outcome == ServicingOutcome.RestartRequired);
        Assert.Equal(reboot, result.Output.Contains("ERROR_SUCCESS_REBOOT_REQUIRED"));
        Assert.StartsWith("Exit code: " + code, result.Output);
    }

    [Theory]
    [InlineData(0, ServicingOutcome.Unconfirmed)]
    [InlineData(1, ServicingOutcome.Unconfirmed)]
    [InlineData(3, ServicingOutcome.Failed)]
    public void ChkdskExitAloneDoesNotProveOfflineRepair(int code, ServicingOutcome expected)
    {
        var result = HealthCleanupService.DescribeServicingExit("chkdsk.exe", code, new string('x', 32000));
        Assert.Equal(expected, result.Outcome);
        Assert.False(result.Success);
        Assert.StartsWith("Exit code: " + code, result.Output);
    }

    [Fact]
    public void ScheduledMaintenanceRequiresFreshExplicitPrimaryOptIn()
    {
        var dir = Directory.CreateTempSubdirectory("gw_scheduled_").FullName;
        var path = Path.Combine(dir, "AppSettings.json");
        try
        {
            File.WriteAllText(path + ".bak", "{\"ScheduledMaintenanceEnabled\":true}");
            Assert.False(AppSettingsService.ScheduledMaintenanceOptedIn(path));
            File.WriteAllText(path, "{\"ScheduledMaintenanceEnabled\":true}");
            Assert.True(AppSettingsService.ScheduledMaintenanceOptedIn(path));
            File.WriteAllText(path, "{\"ScheduledMaintenanceEnabled\":false}");
            Assert.False(AppSettingsService.ScheduledMaintenanceOptedIn(path));
            File.WriteAllText(path, "{\"ScheduledMaintenanceEnabled\":true,\"ScheduledMaintenanceEnabled\":false}");
            Assert.False(AppSettingsService.ScheduledMaintenanceOptedIn(path));
            File.WriteAllText(path, "{\"ScheduledMaintenanceEnabled\":true,\"scheduledmaintenanceenabled\":true}");
            Assert.False(AppSettingsService.ScheduledMaintenanceOptedIn(path));
            File.WriteAllText(path, "corrupt");
            Assert.False(AppSettingsService.ScheduledMaintenanceOptedIn(path));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData(false, true, true, 0)]
    [InlineData(true, false, false, 2)]
    [InlineData(true, false, true, 2)]
    [InlineData(true, true, false, 0)]
    [InlineData(true, true, true, 1)]
    public void ScheduledMaintenanceRequiresCompleteHealthAndStorageIssue(bool optedIn, bool complete, bool storage, int expected)
    {
        var issues = new System.Collections.Generic.List<HealthIssue>();
        if (!complete) issues.Add(new HealthIssue("unknown", "Unknown"));
        if (storage) issues.Add(new HealthIssue("disk", "Storage"));
        Assert.Equal(expected, AdvancedToolsService.ScheduledMaintenanceDecision(optedIn, new HealthResult(75, issues)));
    }

    public sealed record FixtureValue(int Value);
    public sealed record FixtureJournal(FixtureValue[] Items);

    [Theory]
    [InlineData("{\"Items\":[{\"Value\":1,\"Value\":2}]}")]
    [InlineData("{\"Items\":[],\"Items\":[{\"Value\":1}]}")]
    [InlineData("{\"Items\":[{\"Value\":1,\"Unknown\":2}]}")]
    [InlineData("{not-json}")]
    public void ProtectedJournalRejectsAmbiguousNestedData(string json)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        Assert.Throws<InvalidDataException>(() => ProtectedOperationJournal.Parse<FixtureJournal>(
            stream, v => v.Items != null && v.Items.Length == 1));
    }

    [Theory]
    [InlineData(65535, true)]
    [InlineData(65536, true)]
    [InlineData(65537, false)]
    [InlineData(131072, false)]
    public void ProtectedJournalBoundsActualBytesBeforeParsing(int size, bool accepted)
    {
        const string json = "{\"Items\":[{\"Value\":42}]}";
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json.PadRight(size)));
        if (accepted)
            Assert.Equal(42, Assert.Single(ProtectedOperationJournal.Parse<FixtureJournal>(
                stream, v => v.Items != null && v.Items.Length == 1).Items).Value);
        else
        {
            Assert.Throws<InvalidDataException>(() => ProtectedOperationJournal.Parse<FixtureJournal>(
                stream, v => v.Items != null && v.Items.Length == 1));
            Assert.Equal(65537L, stream.Position);
        }
    }

    [Fact]
    public void ProtectedJournalAcceptsValidNestedData()
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{\"Items\":[{\"Value\":42}]}"));
        Assert.Equal(42, Assert.Single(ProtectedOperationJournal.Parse<FixtureJournal>(
            stream, v => v.Items != null && v.Items.Length == 1).Items).Value);
    }
}
