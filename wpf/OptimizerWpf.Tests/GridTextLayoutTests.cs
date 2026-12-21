using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace OptimizerWpf.Tests;

// Source-level guard against accidental text/control overlays in Grid layouts.
// This is complementary to the native UiSweepTests, not a rendering certification.
public sealed class GridTextLayoutTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    [Fact]
    public void TextControlsDoNotShareGridCellsWithUnrelatedSiblings()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "wpf", "OptimizerWpf", "Views")))
            root = root.Parent;
        Assert.NotNull(root);
        var source = Path.Combine(root!.FullName, "wpf", "OptimizerWpf");
        var files = Directory.GetFiles(source, "*.xaml", SearchOption.AllDirectories)
            .Where(p => !Path.GetRelativePath(source, p).Split(Path.DirectorySeparatorChar)
                .Any(part => part is "bin" or "obj" or "publish")).ToArray();
        Assert.NotEmpty(files);
        var failures = new List<string>();
        foreach (var file in files)
        {
            var doc = XDocument.Load(file, LoadOptions.SetLineInfo);
            foreach (var grid in doc.Descendants(Wpf + "Grid"))
            {
                var children = grid.Elements().Where(e => !e.Name.LocalName.Contains('.')).ToArray();
                for (int i = 0; i < children.Length; i++)
                for (int j = i + 1; j < children.Length; j++)
                {
                    var a = children[i]; var b = children[j];
                    if ((!IsText(a) && !IsText(b)) || !Overlaps(a, b)) continue;
                    if (IntentionalScanArtwork(file, a, b) || IntentionalScanArtwork(file, b, a)) continue;
                    failures.Add($"{Path.GetRelativePath(source, file)}:{((IXmlLineInfo)a).LineNumber}/{((IXmlLineInfo)b).LineNumber}: {a.Name.LocalName} overlaps {b.Name.LocalName}");
                }
            }
        }
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Theory]
    [InlineData("DriverScanButton.xaml")]
    [InlineData("AppUpdateScanButton.xaml")]
    public void CircularCaptionHasDedicatedLowerBand(string filename)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "wpf", "OptimizerWpf", "Views")))
            root = root.Parent;
        Assert.NotNull(root);
        var doc = XDocument.Load(Path.Combine(root!.FullName, "wpf", "OptimizerWpf", "Views", filename));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement Named(string name) => Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Name") == name));
        var band = Named("CaptionBand");
        Assert.Equal("38", (string?)band.Attribute("Height"));
        Assert.Equal("0,120,0,0", (string?)band.Attribute("Margin"));
        Assert.Equal("Top", (string?)band.Attribute("VerticalAlignment"));
        Assert.Same(band, Named("TxtCaption").Parent);
        Assert.Equal("Wrap", (string?)Named("TxtCaption").Attribute("TextWrapping"));
        Assert.Equal("190", (string?)Named("Root").Attribute("Height"));
        Assert.NotSame(band, Named("OutcomeBadge").Parent);
    }

    private static bool IsText(XElement e) => e.Name.Namespace == Wpf &&
        e.Name.LocalName is "TextBlock" or "Label" or "TextBox";

    private static int Cell(XElement e, string key, int fallback) =>
        int.TryParse((string?)e.Attribute("Grid." + key), out var value) ? value : fallback;

    private static bool Overlaps(XElement a, XElement b) =>
        Cell(a, "Row", 0) < Cell(b, "Row", 0) + Cell(b, "RowSpan", 1) &&
        Cell(b, "Row", 0) < Cell(a, "Row", 0) + Cell(a, "RowSpan", 1) &&
        Cell(a, "Column", 0) < Cell(b, "Column", 0) + Cell(b, "ColumnSpan", 1) &&
        Cell(b, "Column", 0) < Cell(a, "Column", 0) + Cell(a, "ColumnSpan", 1);

    // Only the two intentionally layered circular scan controls have decorative
    // rings/arcs and a caption occupying a shared Grid cell. No general exemption.
    private static bool IntentionalScanArtwork(string file, XElement caption, XElement other)
    {
        var name = Path.GetFileName(file);
        return (name is "AppUpdateScanButton.xaml" or "DriverScanButton.xaml") &&
            caption.Name == Wpf + "TextBlock" &&
            (string?)caption.Attribute("Text") == "{tr:Tr Opt_ScanCaps}" &&
            (string?)caption.Attribute("VerticalAlignment") == "Bottom" &&
            other.Name.LocalName is "Ellipse" or "Path" or "Grid" or "ThreeGearIcon";
    }
}
