using System;
using System.Linq;
using OptimizerWpf.Services;
using OptimizerWpf.Views;
using Xunit;

namespace OptimizerWpf.Tests;

public class UpdateSelectionTests
{
    private static WingetUpdateRow Row(string id, string source = "winget") => new(new WingetUpdate(id, id, "1", "2", source));

    [Fact]
    public void ASelectionIsRestoredExactlyByIdentity()
    {
        var rows = new[] { Row("A.One"), Row("two", "pip"), Row("three", "npm") };
        var driver = new UnifiedDriverRow { Title = "Vendor - Net - 1.0", VendorDownloadUrl = null };
        rows[0].IsSelected = true; rows[2].IsSelected = true; // npm rows cannot be selected
        var saved = UpdateSelection.Selected(rows, Array.Empty<UnifiedDriverRow>());
        Assert.Equal(new[] { "winget|A.One" }, saved.ToArray());

        rows[0].IsSelected = false; rows[1].IsSelected = true;
        var rescanned = new[] { Row("a.one"), rows[1], rows[2] };
        Assert.Equal(1, UpdateSelection.Matching(saved, rescanned, new[] { driver }));
        Assert.Equal(1, UpdateSelection.Apply(saved, rescanned, new[] { driver }));
        Assert.True(rescanned[0].IsSelected);
        Assert.False(rescanned[1].IsSelected);
        Assert.False(driver.IsSelected);
    }

    [Fact]
    public void AmbiguousPackageOffersAreNeverRestoredOrPersisted()
    {
        var rows = new[] { Row("A.One"), Row("a.one"), Row("A.One", "pip"), Row("B.Two") };
        var drivers = Array.Empty<UnifiedDriverRow>();
        rows[0].IsSelected = true;
        rows[3].IsSelected = true;
        Assert.Equal(new[] { "winget|B.Two" }, UpdateSelection.Selected(rows, drivers));
        var requested = new[] { "winget|A.One", "winget|B.Two" };
        Assert.Equal(1, UpdateSelection.Matching(requested, rows, drivers));
        Assert.Equal(1, UpdateSelection.Apply(requested, rows, drivers));
        Assert.False(rows[0].IsSelected);
        Assert.False(rows[1].IsSelected);
        Assert.True(rows[3].IsSelected);
        Assert.Equal(1, UpdateSelection.Apply(new[] { "winget|A.One" }, new[] { rows[0], rows[2] }, drivers));
        Assert.True(rows[0].IsSelected);
        Assert.False(rows[2].IsSelected);
    }

    [Fact]
    public void NothingMatchesAnEmptySelection() => Assert.Equal(0, UpdateSelection.Matching(Array.Empty<string>(), new[] { Row("x") }, Array.Empty<UnifiedDriverRow>()));
}
