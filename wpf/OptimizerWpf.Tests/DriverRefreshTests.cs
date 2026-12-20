using System;
using OptimizerWpf.Services;
using OptimizerWpf.Views;
using Xunit;

namespace OptimizerWpf.Tests;

public class DriverRefreshTests
{
    private const string PackageA = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
    private const string PackageB = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb";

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
        var chosen = Catalog("PCI\\1", PackageA);
        var wu = Wu(1);
        chosen.IsSelected = wu.IsSelected = true;
        var ticked = UpdateSelection.Ticked(new[] { chosen, Catalog("PCI\\2", PackageA), wu });

        var again = Catalog("PCI\\1", PackageA);
        var twin = Catalog("PCI\\2", PackageA);
        var newPackage = Catalog("PCI\\1", PackageB);
        var newRevision = Wu(2);
        UpdateSelection.Retick(ticked, new[] { again, twin, newPackage, newRevision });

        Assert.True(again.IsSelected);
        Assert.False(twin.IsSelected);
        Assert.False(newPackage.IsSelected);
        Assert.False(newRevision.IsSelected);
        Assert.Null(UpdateSelection.Offer(new UnifiedDriverRow { VendorDownloadUrl = "https://example.invalid" }));
        Assert.Null(UpdateSelection.Offer(Catalog("PCI\\1", "invalid-guid")));
    }

    [Fact]
    public void RescanClearsStaleDuplicateAndReviewOnlySelections()
    {
        var chosen = Catalog("PCI\\1", PackageA);
        chosen.IsSelected = true;
        var ticked = UpdateSelection.Ticked(new[] { chosen });
        var duplicate = Catalog("PCI\\1", PackageA);
        duplicate.IsSelected = true;
        var stale = Catalog("PCI\\1", PackageB);
        stale.IsSelected = true;
        var review = new UnifiedDriverRow
        {
            CatalogCandidate = chosen.CatalogCandidate! with { SecondaryIdReviewOnly = true },
            IsSelected = true
        };
        UpdateSelection.Retick(ticked, new[] { chosen, duplicate, stale, review });
        Assert.False(chosen.IsSelected);
        Assert.False(duplicate.IsSelected);
        Assert.False(stale.IsSelected);
        Assert.False(review.IsSelected);
        Assert.Null(UpdateSelection.Offer(review));
    }

    [Fact]
    public void AFailureLeadsWithTheCatalogSentenceAndKeepsTheDetail()
    {
        Assert.Equal("Δεν έγινε. (PnPUtil 5)", DriverService.InstallProblem("Drv_FailInstall", " PnPUtil 5 ", _ => "Δεν έγινε."));
        Assert.Equal("Δεν έγινε.", DriverService.InstallProblem("Drv_FailPackage", null, _ => "Δεν έγινε."));
    }
}
