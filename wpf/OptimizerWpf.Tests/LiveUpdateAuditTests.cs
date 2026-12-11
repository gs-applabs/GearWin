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
    public void ComEvidenceDoesNotInventTargetVersions()
    {
        var rows = WingetComInventory.Parse("[{\"Id\":\"Microsoft.Test\",\"Source\":\"winget\",\"Installed\":\"1.0\",\"Versions\":[\"2.0\"]}]");
        Assert.NotNull(rows);
        var result = WingetComInventory.Compare(new[] { new WingetUpdate("Test", "Microsoft.Test", "1.0", "3.0", "winget") }, rows!);
        Assert.Equal(1, result.Conflicts);
        Assert.Equal(0, result.Matched);
    }
}
