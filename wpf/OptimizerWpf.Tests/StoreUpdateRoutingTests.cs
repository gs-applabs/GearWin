using System;
using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class StoreUpdateRoutingTests
{
    [Theory]
    [InlineData("9NBLGGH4NNS1", "Example", "msstore", true)]
    [InlineData("XP9KHM4BK9FZ7Q", "Example", "msstore", true)]
    [InlineData("9NBLGGH4NNS1", "9NBLGGH4NNS1", "msstore", false)]
    [InlineData("Microsoft Photos", "Microsoft Photos", "msstore", false)]
    [InlineData("9NBLGGH4NNS1", "Example", "winget", false)]
    [InlineData("9NBLGGH4NN\"1", "Example", "msstore", false)]
    public void OnlyExactStoreProductIdsEnterDirectRoute(string id, string name, string source, bool expected)
    {
        var row = new WingetUpdate(name, id, "1.0", "2.0", source);
        Assert.Equal(expected, WingetService.HasStoreProductId(row));
        if (expected)
        {
            var command = WingetService.StoreUpgradeArguments(row);
            Assert.Contains("--exact --source msstore", command);
            Assert.DoesNotContain("start ms-windows-store", command);
        }
        else Assert.Throws<ArgumentException>(() => WingetService.StoreUpgradeArguments(row));
    }

    [Fact]
    public void StoreScanDoesNotDuplicateExactTitleAlreadyReportedByWinget()
    {
        var existing = new[] { new WingetUpdate("Example", "9NBLGGH4NNS1", "1.0", "2.0", "msstore") };
        var discovered = new[] { new WingetUpdate("example", "example", "?", "?", "msstore"),
            new WingetUpdate("Other", "Other", "?", "?", "msstore"),
            new WingetUpdate("OTHER", "OTHER", "?", "?", "msstore") };
        Assert.Equal("Other", Assert.Single(WingetService.AdditionalStoreRows(existing, discovered)).Name);
    }

    [Theory]
    [InlineData("2.0", "2.0", true)]
    [InlineData("2.1", "2.0", true)]
    [InlineData("1.9", "2.0", false)]
    [InlineData("Unknown", "2.0", false)]
    [InlineData("2.0", "Update available", false)]
    public void StoreVersionVerificationRequiresComparableVersions(string installed, string expected, bool result) =>
        Assert.Equal(result, WingetService.StoreVersionAtLeast(installed, expected));

    [Fact]
    public void StoreVersionReadbackRequiresOneExactRow()
    {
        string Row(string name, string id, string version) => name.PadRight(25) + id.PadRight(25) + version;
        var header = Row("Name", "Id", "Version");
        var sample = header + "\n" + new string('-', header.Length) + "\n" + Row("Example", "9NBLGGH4NNS1", "2.0");
        Assert.Equal("2.0", WingetService.ReadExactStoreVersion(sample, "9NBLGGH4NNS1"));
        Assert.Null(WingetService.ReadExactStoreVersion(sample, "9NBLGGH4NNS2"));
        Assert.Null(WingetService.ReadExactStoreVersion(sample + "\n" + Row("Example", "9NBLGGH4NNS1", "3.0"), "9NBLGGH4NNS1"));
    }

    [Fact]
    public void SourceScopedReadbackNeverOverridesExplicitSource()
    {
        string Row(string name, string id, string version, string source) =>
            name.PadRight(25) + id.PadRight(25) + version.PadRight(15) + source;
        var header = Row("Name", "Id", "Version", "Source");
        var prefix = header + "\n" + new string('-', header.Length) + "\n";
        const string id = "9NBLGGH4NNS1";
        Assert.Null(WingetService.ReadExactStoreVersion(prefix + Row("Example", id, "2.0", "winget"), id));
        Assert.Null(WingetService.ReadExactStoreVersion(prefix + Row("Example", id, "2.0", ""), id));
        Assert.Equal("2.0", WingetService.ReadExactStoreVersion(prefix + Row("Example", id, "2.0", "msstore"), id));
        var noSource = "Name".PadRight(25) + "Id".PadRight(25) + "Version";
        var sample = noSource + "\n" + new string('-', noSource.Length) + "\n" + Row("Example", id, "2.0", "");
        Assert.Empty(WingetService.ParseWingetTable(sample, requireExplicitSource: true));
    }

    [Fact]
    public void StoreUiRequiresUniqueExactTitleAndExplicitTransition()
    {
        Assert.Equal(0, StoreGuiUpdateService.SelectUniqueTitleIndex(new[] { "Photos", "Photos Legacy" }, "Photos"));
        Assert.Equal(-1, StoreGuiUpdateService.SelectUniqueTitleIndex(new[] { "Photos Legacy" }, "Photos"));
        Assert.Equal(-1, StoreGuiUpdateService.SelectUniqueTitleIndex(new[] { "Photos", "PHOTOS" }, "Photos"));
        var available = StoreGuiUpdateService.ClassifyRow("Photos, Update available");
        var active = StoreGuiUpdateService.ClassifyRow("Photos, Installing");
        var finished = StoreGuiUpdateService.ClassifyRow("Photos, Updated");
        Assert.Equal(StoreGuiUpdateService.RowState.Available, available);
        Assert.Equal(StoreGuiUpdateService.RowState.Active, active);
        Assert.Equal(StoreGuiUpdateService.RowState.Finished, finished);
        Assert.True(StoreGuiUpdateService.ConfirmedTransition(available, finished, "before", "after"));
        Assert.False(StoreGuiUpdateService.ConfirmedTransition(available, StoreGuiUpdateService.RowState.Unknown, "before", ""));
        Assert.False(StoreGuiUpdateService.ConfirmedTransition(finished, finished, "before", "after"));
        Assert.False(StoreGuiUpdateService.ConfirmedTransition(active, finished, "same", "same"));
    }

    [Fact]
    public void NameOnlyStoreRowResolvesOnlyOneInstalledExactProduct()
    {
        string Row(string name, string id, string version, string source) =>
            name.PadRight(25) + id.PadRight(25) + version.PadRight(15) + source;
        var header = Row("Name", "Id", "Version", "Source");
        var sample = header + "\n" + new string('-', header.Length) + "\n";
        var request = new WingetUpdate("Photos", "Photos", "?", "2.0", "msstore");
        var exact = Row("Photos", "9NBLGGH4NNS1", "1.0", "msstore");
        Assert.Equal("9NBLGGH4NNS1", WingetService.ResolveInstalledStoreRow(request, sample + exact)?.Id);
        Assert.Null(WingetService.ResolveInstalledStoreRow(request, sample + Row("Photos Legacy", "9NBLGGH4NNS1", "1.0", "msstore")));
        Assert.Null(WingetService.ResolveInstalledStoreRow(request, sample + exact + "\n" + Row("Photos", "9NBLGGH4NNS2", "1.0", "msstore")));
        Assert.Null(WingetService.ResolveInstalledStoreRow(request, sample + Row("Photos", "9NBLGGH4NNS1", "1.0", "winget")));
    }

    [Theory]
    [InlineData("Photos", true)]
    [InlineData("Photos\\", false)]
    [InlineData("Photos\" --id Other", false)]
    [InlineData("Photos\u202e", false)]
    public void ExactNameLookupRejectsUnsafeInput(string title, bool expected) =>
        Assert.Equal(expected, WingetService.SafeStoreLookupTitle(title));

    [Theory]
    [InlineData("1.0", "1.5", "2.0", false)]
    [InlineData("1.0", "2.0", "2.0", true)]
    [InlineData("1.0", "1.5", "Update available", true)]
    [InlineData("1.0", "1.0", "Update available", false)]
    [InlineData("Unknown", "2.0", "Update available", false)]
    public void KnownTargetRequiresTargetVersionNotJustAnyIncrease(string before, string after, string target, bool expected) =>
        Assert.Equal(expected, WingetService.StoreReadbackConfirmsUpdate(before, after, target));

    [Theory]
    [InlineData("ActionButton", "Update", true)]
    [InlineData("UpdateButton", "Ενημέρωση", true)]
    [InlineData("other", "Update", true)]
    [InlineData("ActionButton", "Open", false)]
    [InlineData("UpdateButton", "Update all", false)]
    [InlineData("ActionButton", "Pause", false)]
    [InlineData("other", "Other action", false)]
    public void StoreUpdateActionMustBeExplicitAndNotBulk(string id, string caption, bool expected) =>
        Assert.Equal(expected, StoreGuiUpdateService.IsExplicitUpdateAction(id, caption, StoreGuiUpdateService.RowState.Available));

    [Theory]
    [InlineData("Options: --apply", "9NBLGGH4NNS1", "Example", true)]
    [InlineData("Options: --apply-all", "9NBLGGH4NNS1", "Example", false)]
    [InlineData("No apply option", "9NBLGGH4NNS1", "Example", false)]
    [InlineData("Options: --apply", "Example", "Example", false)]
    public void NativeStoreMutationRequiresExactProductAndAdvertisedApply(string help, string id, string title, bool expected)
    {
        var command = WingetService.NativeStoreUpdateArguments(new WingetUpdate(title, id, "1.0", "2.0", "msstore"), help);
        if (expected) Assert.Equal("update " + id + " --apply", command);
        else Assert.Null(command);
    }

    [Fact]
    public void NativeStoreTableRetainsExplicitIdAndBlankColumns()
    {
        var rows = WingetService.ParseNativeStoreTable(
            "│ Name │ Product ID │ Current version │ Available version │\n" +
            "│ Example │ 9NBLGGH4NNS1 │ │ 2.0 │\n" +
            "│ Other │ │ 1.0 │ 2.0 │", true);
        Assert.Equal(2, rows.Count);
        Assert.Equal("9NBLGGH4NNS1", rows[0].Id);
        Assert.Equal("?", rows[0].CurrentVersion);
        Assert.Equal("2.0", rows[0].AvailableVersion);
        Assert.Equal("Other", rows[1].Id);
        Assert.False(WingetService.HasStoreProductId(rows[1]));
        Assert.Empty(WingetService.ParseNativeStoreTable("Unrelated  1.2.3", true));
    }

    [Fact]
    public void NativeInstalledReadbackRequiresExplicitUniqueProductId()
    {
        string header = "│ Name │ Product ID │ Version │\n";
        string entry = "│ Example │ 9NBLGGH4NNS1 │ 2.0 │";
        Assert.Equal("2.0", WingetService.ReadExactNativeStoreVersion(header + entry, "9NBLGGH4NNS1"));
        Assert.Null(WingetService.ReadExactNativeStoreVersion("│ Name │ Publisher │ Version │\n│ Example │ Vendor │ 2.0 │", "9NBLGGH4NNS1"));
        Assert.Null(WingetService.ReadExactNativeStoreVersion(header + entry + "\n" + entry, "9NBLGGH4NNS1"));
    }

    [Fact]
    public void StoreMergeRetainsDistinctExplicitProductsWithSameTitle()
    {
        var existing = new[] { new WingetUpdate("Example", "9NBLGGH4NNS1", "1.0", "2.0", "msstore") };
        var discovered = new[] { new WingetUpdate("Example", "Example", "?", "?", "msstore"),
            new WingetUpdate("Example", "9NBLGGH4NNS2", "1.0", "2.0", "msstore"),
            existing[0] };
        Assert.Equal("9NBLGGH4NNS2", Assert.Single(WingetService.AdditionalStoreRows(existing, discovered)).Id);
    }

    [Fact]
    public void NightlyUpdatesExcludeStore() => Assert.Contains("--source winget", WingetService.NightlyWingetArguments);

    [Theory]
    [InlineData(unchecked((int)0x8A150014), "1.0", "1.0", true)]
    [InlineData(unchecked((int)0x8A15002B), "1.0", "1.0", true)]
    [InlineData(unchecked((int)0x8A15001B), "1.0", "1.0", false)]
    [InlineData(unchecked((int)0x8A150011), "1.0", "1.0", false)]
    [InlineData(-1, "1.0", "1.0", false)]
    [InlineData(0, "1.0", "1.0", false)]
    [InlineData(unchecked((int)0x8A15002B), "1.0", "1.1", false)]
    [InlineData(unchecked((int)0x8A15002B), "Unknown", "1.0", false)]
    [InlineData(unchecked((int)0x8A15002B), "1.0", null, false)]
    public void FallbackOnlyFollowsDocumentedSelectionFailureAndUnchangedReadback(int code, string before, string? after, bool expected) =>
        Assert.Equal(expected, WingetService.CanUseStoreFallbackAfterWinGet(code, before, after));

    [Fact]
    public void AmbiguousInstalledTitleBlocksFallbackEvenWithOneExplicitId()
    {
        var a = new WingetUpdate("Example", "9NBLGGH4NNS1", "1.0", "2.0", "msstore");
        var b = new WingetUpdate(" example ", "Example", "1.0", "2.0", "msstore");
        Assert.True(WingetService.HasAmbiguousStoreTitle("Example", new[] { a, b }));
        Assert.False(WingetService.HasAmbiguousStoreTitle("Example", new[] { a }));
    }
}
