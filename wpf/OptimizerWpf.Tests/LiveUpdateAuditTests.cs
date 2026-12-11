using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class LiveUpdateAuditTests
{
    [Fact]
    public async Task ActualWuaCombinedScanIsComplete()
    {
        if (Environment.GetEnvironmentVariable("GEARWIN_LIVE_UPDATE_AUDIT") != "1") return;
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var result = await WindowsUpdateService.ScanCombinedAsync(CorePriority.User, cts.Token);
        Assert.True(result.Windows.Success, result.Windows.Error);
        Assert.True(result.Drivers.ScanSucceeded || result.Drivers.PolicyBlocked, "Driver inventory unavailable");
        Assert.All(result.Windows.Updates, row => Assert.True(WindowsUpdateService.TryParseRowId(row.RowId, out _, out _)));
        Assert.Empty(result.Windows.Updates.Select(x => x.RowId).Intersect(result.Drivers.Updates.Select(x => x.RowId), StringComparer.OrdinalIgnoreCase));
        Console.WriteLine($"Real WUA Windows={result.Windows.Updates.Count}, drivers={result.Drivers.Updates.Count}, policy={result.Drivers.PolicyBlocked}; no install");
    }

    [Fact]
    public async Task ActualWingetComInventoryIsAvailable()
    {
        if (Environment.GetEnvironmentVariable("GEARWIN_LIVE_WINGET_AUDIT") != "1") return;
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var rows = await WingetComInventory.ReadAsync(cts.Token);
        Assert.NotNull(rows);
        Assert.NotEmpty(rows!);
        Assert.All(rows!, row => Assert.Equal("winget", row.Source));
        Console.WriteLine($"Real WinGet COM installed={rows!.Count}, updates={rows.Count(x => x.UpdateAvailable)}; no application mutation");
        var cli = await WingetService.ReadWingetCliEvidenceAsync(cts.Token);
        Assert.NotNull(cli);
        Assert.NotEmpty(cli!); // a zero-row comparison cannot certify shared identities
        var comparison = WingetComInventory.Compare(cli!, rows!);
        var reconciled = WingetComInventory.Reconcile(cli!, rows!);
        Assert.True(comparison.Matched > 0, "No actual shared update identity/version");
        Assert.Equal(comparison.ComOnly + comparison.Conflicts, reconciled.Count(r => r.ReviewOnly));
        Console.WriteLine($"Real hybrid CLI={cli!.Count}, matched={comparison.Matched}, CLI-only={comparison.CliOnly}, COM-only={comparison.ComOnly}, conflicts={comparison.Conflicts}; no application mutation");
    }

    [Fact]
    public void CurrentComInventoryDoesNotInventUpdates()
    {
        var rows = new[] { new WingetComRow("A.Test", "winget", "1.0", new[] { "1.0" }) { UpdateAvailable = false } };
        Assert.Empty(WingetComInventory.Reconcile(Array.Empty<WingetUpdate>(), rows));
        Assert.Equal(0, WingetComInventory.Compare(Array.Empty<WingetUpdate>(), rows).ComOnly);
        var cli = new[] { new WingetUpdate("A", "A.Test", "1.0", "2.0", "winget") };
        Assert.True(WingetComInventory.Reconcile(cli, rows)[0].ReviewOnly);
        Assert.Equal(1, WingetComInventory.Compare(cli, rows).Conflicts);
    }

    [Fact]
    public void OptionalWindowsMetadataSurvivesRowPublication()
    {
        var row = new OptimizerWpf.Views.WingetUpdateRow(new WingetUpdate("Preview", "id", "", "", "windowsupdate") { IsOptionalWindowsUpdate = true });
        Assert.True(row.Update.IsOptionalWindowsUpdate);
    }

    [Fact]
    public void ComFallbackIsVisibleButCannotMutate()
    {
        var com = new[] {
            new WingetComRow("A.Test", "winget", "1.0", new[] { "2.0" }),
            new WingetComRow("B.Test", "winget", "1.0", new[] { "2.0" })
        };
        var rows = WingetComInventory.Reconcile(new[] { new WingetUpdate("A", "A.Test", "1.0", "3.0", "winget") }, com);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, x => {
            var row = new OptimizerWpf.Views.WingetUpdateRow(x);
            row.IsSelected = true;
            Assert.False(row.CanSelect);
            Assert.False(row.IsSelected);
            Assert.False(row.ShowAppActions);
        });
        Assert.Equal("—", rows[1].AvailableVersion);
        Assert.False(WingetComInventory.Reconcile(new[] { new WingetUpdate("A", "A.Test", "1.0", "2.0", "winget") }, com)[0].ReviewOnly);
    }

    [Fact]
    public void ComEvidenceDoesNotInventTargetVersions()
    {
        var rows = WingetComInventory.Parse("[{\"Id\":\"Microsoft.Test\",\"Source\":\"winget\",\"Installed\":\"1.0\",\"Versions\":[\"2.0\"]}]");
        Assert.NotNull(rows);
        var result = WingetComInventory.Compare(new[] { new WingetUpdate("Test", "Microsoft.Test", "1.0", "3.0", "winget") }, rows!);
        Assert.Equal(1, result.Conflicts);
        Assert.Equal(0, result.Matched);
    }
}
