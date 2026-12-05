using System;
using OptimizerWpf.Services;
using OptimizerWpf.Views;
using Xunit;

namespace OptimizerWpf.Tests;

public class DriverRefreshTests
{
    private static UnifiedDriverRow Catalog(string device, string update) => new()
    {
        Title = "Vendor - Net - 2.0",
        CatalogCandidate = new CatalogCandidate("Adapter", "PCI\\VEN_1", update, "Vendor - Net - 2.0", new Version(2, 0), DateTime.Today, false)
        { DeviceInstanceId = device },
    };

    private static UnifiedDriverRow Wu(int revision) => new()
    {
        Title = "Vendor - Display",
        WuUpdate = new DriverUpdate("11111111-1111-1111-1111-111111111111", "Vendor - Display", null, null, null, null) { Revision = revision },
    };

    [Fact]
    public void ARescanKeepsOnlyTheVeryOffersThatWereTicked()
    {
        var chosen = Catalog("PCI\\1", "a");
        var wu = Wu(1);
        chosen.IsSelected = wu.IsSelected = true;
        var ticked = UpdateSelection.Ticked(new[] { chosen, Catalog("PCI\\2", "a"), wu });

        var again = Catalog("PCI\\1", "a");
        var twin = Catalog("PCI\\2", "a");
        var newPackage = Catalog("PCI\\1", "b");
        var newRevision = Wu(2);
        UpdateSelection.Retick(ticked, new[] { again, twin, newPackage, newRevision });

        Assert.True(again.IsSelected);
        Assert.False(twin.IsSelected);
        Assert.False(newPackage.IsSelected);
        Assert.False(newRevision.IsSelected);
        Assert.Null(UpdateSelection.Offer(new UnifiedDriverRow { VendorDownloadUrl = "https://example.invalid" }));
    }

    [Fact]
    public void AFailureLeadsWithTheCatalogSentenceAndKeepsTheDetail()
    {
        Assert.Equal("Δεν έγινε. (PnPUtil 5)", DriverService.InstallProblem("Drv_FailInstall", " PnPUtil 5 ", _ => "Δεν έγινε."));
        Assert.Equal("Δεν έγινε.", DriverService.InstallProblem("Drv_FailPackage", null, _ => "Δεν έγινε."));
    }
}
