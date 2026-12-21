using System;
using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class SdioReadbackTests
{
    private static PnpDeviceInfo Row(string id, int version, string hw = "PCI\\VEN_1234") =>
        new("Fixture", hw, new Version(version, 0, 0, 0), DateTime.MinValue) { DeviceInstanceId = id };

    [Fact]
    public void MatchesInstanceAndHardwareCaseInsensitivelyAndDistinguishesDirections()
    {
        var before = new[] { Row("A", 1), Row("B", 2), Row("C", 2) };
        var after = new[] { Row("a", 2, "pci\\ven_1234"), Row("B", 1), Row("C", 2) };
        var result = SdioReadback.Compare(before, after);
        Assert.True(result.Available);
        Assert.Equal(1, result.Higher); Assert.Equal(1, result.Lower); Assert.Equal(1, result.Same);
        Assert.Equal(0, result.Unknown); Assert.Equal(2, result.Changes.Count);
    }

    [Fact]
    public void NoOpIsNotAnObservedVersionChange()
    {
        var rows = new[] { Row("A", 1) };
        var result = SdioReadback.Compare(rows, rows);
        Assert.Equal(0, result.Higher); Assert.Equal(0, result.Lower);
        Assert.Equal(1, result.Same); Assert.Empty(result.Changes);
    }

    [Fact]
    public void MissingNewDuplicateUnknownOrMismatchedHardwareCannotCountAsUpgrade()
    {
        var before = new[] { Row("A", 1), Row("B", 1), Row("C", 0), Row("D", 1), Row("D", 1) };
        var after = new[] { Row("A", 2, "OTHER"), Row("C", 2), Row("D", 2), Row("E", 2) };
        var result = SdioReadback.Compare(before, after);
        Assert.Equal(0, result.Higher); Assert.Equal(0, result.Lower); Assert.Equal(5, result.Unknown);
    }

    [Fact]
    public void ReadbackPreviewIsBoundedAndUsesObservedBeforeAfterPairs()
    {
        var before = System.Linq.Enumerable.Range(1, 40).Select(i => Row("DEV" + i, 1)).ToArray();
        var after = System.Linq.Enumerable.Range(1, 40).Select(i => Row("DEV" + i, 2)).ToArray();
        var result = SdioReadback.Compare(before, after);
        Assert.Equal(40, result.Changes.Count);
        var preview = result.PreviewChanges();
        Assert.Equal(SdioReadback.PreviewLimit, preview.Count);
        Assert.All(preview, row => { Assert.Equal("1.0.0.0", row.Before); Assert.Equal("2.0.0.0", row.After); });
    }

    [Fact]
    public void UnavailableReadbackNeverOffersChangeRows()
    {
        Assert.Empty(SdioReadback.Compare(null, new[] { Row("A", 1) }).PreviewChanges());
        var rows = new[] { Row("A", 1) };
        Assert.Empty(SdioReadback.Compare(rows, rows).PreviewChanges());
    }

    [Fact]
    public void FailedOrEmptyInventoryRemainsUnavailable()
    {
        Assert.False(SdioReadback.Compare(null, new[] { Row("A", 1) }).Available);
        Assert.False(SdioReadback.Compare(new[] { Row("A", 1) }, Array.Empty<PnpDeviceInfo>()).Available);
    }
}
