using System;
using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class RecoveryMetadataProbeTests
{
    [Theory]
    [InlineData("c:", "C:")]
    [InlineData("D:", "D:")]
    public void CatalogUsesOnlyReadOnlyAbsoluteSystemCommand(string input, string expected)
    {
        var info = RecoveryMetadataProbe.CatalogStart(input);
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "wbadmin.exe"), info.FileName);
        Assert.Equal(new[] { "get", "versions", "-backupTarget:" + expected }, info.ArgumentList);
        Assert.False(info.UseShellExecute);
        Assert.True(info.RedirectStandardOutput && info.RedirectStandardError);
    }

    [Theory]
    [InlineData("C:\\")]
    [InlineData("C: -quiet")]
    [InlineData("start backup")]
    public void CatalogRejectsNonDriveArguments(string input) =>
        Assert.Throws<ArgumentException>(() => RecoveryMetadataProbe.CatalogStart(input));

    [Fact]
    public void RestorePointInventoryUsesReadOnlyAbsolutePowerShell()
    {
        var info = RecoveryMetadataProbe.RestorePointsStart();
        Assert.Equal(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), info.FileName);
        var encoded = info.Arguments.Split(' ')[^1];
        string script = System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(encoded));
        Assert.Contains("Get-ComputerRestorePoint", script);
        Assert.DoesNotContain("Checkpoint-Computer", script);
        Assert.DoesNotContain("Restore-Computer", script);
        Assert.False(info.UseShellExecute);
        Assert.True(info.RedirectStandardOutput && info.RedirectStandardError);
    }

    [Theory]
    [InlineData(false, false, 0, "", false, true)]
    [InlineData(false, false, 0, "", true, true)]
    [InlineData(true, false, 0, "", false, false)]
    [InlineData(false, true, 0, "", true, false)]
    [InlineData(false, false, 1, "", false, false)]
    [InlineData(false, false, 0, "warning", true, false)]
    [InlineData(false, false, 0, "warning", false, false)]
    [InlineData(false, false, 0, "  ", true, true)]
    public void MetadataUsesExplicitOverflowExitAndErrorEvidence(bool outExceeded, bool errExceeded,
        int exitCode, string error, bool stdoutOnly, bool expected)
    {
        const string literal = "Record [Output truncated]";
        var result = RecoveryMetadataProbe.EvaluateOutput(exitCode, (literal, outExceeded),
            (error, errExceeded), stdoutOnly);
        Assert.Equal(expected, result.Success);
        if (expected) Assert.Equal(literal, result.Output);
        if (outExceeded || errExceeded)
        {
            Assert.Equal(OptimizerWpf.Services.LanguageService.T("Rec_Truncated"), result.Output);
            Assert.DoesNotContain(literal, result.Output);
        }
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public async System.Threading.Tasks.Task SharedReaderDistinguishesExactLimitFromOverflow(int length, bool exceeded)
    {
        using var reader = new StringReader(new string('x', length));
        var result = await BoundedProcessOutput.ReadAsync(reader, 4, System.Threading.CancellationToken.None);
        Assert.Equal(exceeded, result.Exceeded);
        Assert.True(result.Text.Length <= 4);
    }

    [Fact]
    public async System.Threading.Tasks.Task SharedReaderHonorsPreCancelledRead()
    {
        using var reader = new StringReader("metadata");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await BoundedProcessOutput.ReadAsync(reader, 32, new System.Threading.CancellationToken(true));
        });
    }

    [Theory]
    [InlineData(true, "Windows RE status: Enabled", true, true)]
    [InlineData(true, "  Windows RE status:   Disabled\r\nWindows RE location: ", true, false)]
    [InlineData(false, "Windows RE status: Enabled", false, false)]
    [InlineData(true, "", false, false)]
    [InlineData(true, "Windows RE status: Enabled pending", false, false)]
    [InlineData(true, "Windows RE status: Enabled\nWindows RE status: Disabled", false, false)]
    [InlineData(true, "Windows RE status: Enabled\nWindows RE status: Enabled", false, false)]
    [InlineData(true, "Windows RE-Status: Aktiviert", false, false)]
    public void HealthWinReStatusRequiresRecognizedSuccessfulEvidence(bool success, string output,
        bool known, bool enabled)
    {
        var result = HealthCleanupService.ParseWinREStatus(success, output);
        Assert.Equal(known, result.Success);
        Assert.Equal(enabled, result.Enabled);
    }

    [Theory]
    [InlineData(true, "0", 0)]
    [InlineData(true, " 23\r\n", 23)]
    [InlineData(false, "0", null)]
    [InlineData(true, "", null)]
    [InlineData(true, "-1", null)]
    [InlineData(true, "2147483648", null)]
    [InlineData(true, "2\n3", null)]
    [InlineData(true, "warning", null)]
    public void ShortcutCountDoesNotConvertFailureToZero(bool success, string output, int? expected)
        => Assert.Equal(expected, HealthCleanupService.ParseShortcutCount(success, output));

    [Fact]
    public void DeviceMetadataUsesAbsoluteReadOnlyCommands()
    {
        var activation = RecoveryMetadataProbe.ActivationStart();
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "cscript.exe"), activation.FileName);
        Assert.Equal(new[] { "//nologo", Path.Combine(Environment.SystemDirectory, "slmgr.vbs"), "/xpr" }, activation.ArgumentList);
        var plan = RecoveryMetadataProbe.ActivePowerPlanStart();
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), plan.FileName);
        Assert.Equal(new[] { "/getactivescheme" }, plan.ArgumentList);
        foreach (var info in new[] { activation, plan })
        {
            Assert.False(info.UseShellExecute);
            Assert.True(info.RedirectStandardOutput && info.RedirectStandardError);
        }
    }

    [Theory]
    [InlineData(true, "The machine is permanently activated.", true)]
    [InlineData(false, "The machine is permanently activated.", false)]
    [InlineData(true, "Windows is unlicensed.", false)]
    [InlineData(true, "Not permanently activated.", false)]
    public void ActivationRequiresPositiveEvidence(bool success, string output, bool expected) =>
        Assert.Equal(expected, MyDeviceService.IsConfirmedActivation(success, output));

    [Theory]
    [InlineData(true, "Power Scheme GUID: abc (Custom (quiet))", "Custom (quiet)")]
    [InlineData(false, "Power Scheme GUID: abc (Balanced)", null)]
    [InlineData(true, "Unknown", null)]
    public void PowerPlanNameRequiresSuccessfulOutput(bool success, string output, string? expected) =>
        Assert.Equal(expected, MyDeviceService.ParseActivePowerPlan(success, output));

    [Fact]
    public async System.Threading.Tasks.Task CancelledDeviceConsumerDoesNotStartInventory()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            MyDeviceService.GetSummaryAsync(new System.Threading.CancellationToken(true)));
    }

    [Fact]
    public void AdvancedInventorySharesAbsoluteUtf8ReadOnlyRunner()
    {
        const string query = "Get-WindowsOptionalFeature -Online";
        var info = RecoveryMetadataProbe.PowerShellInventoryStart(query);
        Assert.Equal(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), info.FileName);
        var script = System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(info.Arguments.Split(' ')[^1]));
        Assert.Contains(query, script);
        Assert.Contains("[Console]::OutputEncoding", script);
        Assert.Contains("-NonInteractive", info.Arguments);
        Assert.False(info.UseShellExecute);
        Assert.True(info.RedirectStandardOutput && info.RedirectStandardError);
        Assert.Equal("utf-8", info.StandardOutputEncoding!.WebName);
        Assert.Equal("utf-8", info.StandardErrorEncoding!.WebName);
    }

    [Fact]
    public void FailedInventoryReturnsDiagnosticNotPartialStdout()
    {
        var result = RecoveryMetadataProbe.EvaluateOutput(1, ("partial JSON", false),
            ("provider error", false), stdoutOnly: true, includeError: true);
        Assert.False(result.Success);
        Assert.Equal("provider error", result.Output);
        var noError = RecoveryMetadataProbe.EvaluateOutput(2, ("partial JSON", false),
            ("", false), stdoutOnly: true, includeError: true);
        Assert.False(noError.Success);
        Assert.Contains("exit code 2", noError.Output);
        Assert.DoesNotContain("partial JSON", noError.Output);
    }

    [Theory]
    [InlineData(0L, null, true)]
    [InlineData(119999L, 0L, false)]
    [InlineData(120000L, 0L, true)]
    public void AutomaticFeatureReadDoesNotRetryOnEveryNavigation(long now, long? previous, bool due) =>
        Assert.Equal(due, OptimizerWpf.Views.BloatwareView.AutomaticFeatureReadDue(now, previous));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SchedulerQueryUsesAbsoluteExecutableAndOnlyReadArguments(bool xml)
    {
        const string name = @"\GearWin\Example task";
        var info = RecoveryMetadataProbe.TaskQueryStart(name, xml);
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), info.FileName);
        Assert.Equal(xml ? new[] { "/Query", "/TN", name, "/XML" } : new[] { "/Query", "/TN", name }, info.ArgumentList);
        Assert.False(info.UseShellExecute);
        Assert.True(info.RedirectStandardOutput && info.RedirectStandardError);
    }

    [Fact]
    public void WinReOnlyReadsInfo()
    {
        var info = RecoveryMetadataProbe.WinReStart();
        Assert.Equal(Path.Combine(Environment.SystemDirectory, "reagentc.exe"), info.FileName);
        Assert.Equal(new[] { "/info" }, info.ArgumentList);
        Assert.False(info.UseShellExecute);
        Assert.True(info.RedirectStandardOutput && info.RedirectStandardError);
    }

    [Fact]
    public async System.Threading.Tasks.Task CanceledMetadataQueryNeverStartsNativeClient()
    {
        var canceled = new System.Threading.CancellationToken(true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            RecoveryMetadataProbe.ReadPowerShellQueryAsync("Get-Date", TimeSpan.FromSeconds(1), 1024, canceled));
    }

}
