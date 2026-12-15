using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using OptimizerWpf.Views;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class VisualClosureTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "OptimizerWpf");
    }

    [Theory]
    [InlineData("HomeView.xaml")]
    [InlineData("PcManagerHomeView.xaml")]
    [InlineData("HealthView.xaml")]
    [InlineData("HealthCheckWindow.xaml")]
    [InlineData("RecoveryCards.xaml")]
    [InlineData("ReportsCard.xaml")]
    [InlineData("SystemView.xaml")]
    [InlineData("PowerToolsCards.xaml")]
    [InlineData("OptimizationView.xaml")]
    [InlineData("BloatwareView.xaml")]
    [InlineData("GamesMediaView.xaml")]
    [InlineData("AppearanceSettingsWindow.xaml")]
    public void ExistingProgressBarsHaveSkinAwareTrackAndCrispLayout(string file)
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", file));
        var bars = doc.Descendants().Where(x => x.Name.LocalName == "ProgressBar").ToArray();
        Assert.NotEmpty(bars);
        foreach (var bar in bars)
        {
            Assert.Equal("{DynamicResource CardBorderBrush}", (string?)bar.Attribute("Background"));
            Assert.False(string.IsNullOrEmpty((string?)bar.Attribute("Foreground")));
            Assert.Equal("True", (string?)bar.Attribute("SnapsToDevicePixels"));
        }
    }

    [Theory]
    [InlineData(true, true, true, true, true, false, true)]
    [InlineData(false, true, true, true, true, false, false)]
    [InlineData(true, false, true, true, true, false, false)]
    [InlineData(true, true, false, true, true, false, false)]
    [InlineData(true, true, true, false, true, false, false)]
    [InlineData(true, true, true, true, false, false, false)]
    [InlineData(true, true, true, true, true, true, false)]
    public void IconFeedbackRespectsVisibilityAccessibilityAndMotionPolicy(bool active, bool loaded, bool visible,
        bool enabled, bool motion, bool highContrast, bool expected) =>
        Assert.Equal(expected, HeaderGlyphIcon.ShouldPulse(active, loaded, visible, enabled, motion, highContrast));

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    public void SharedMotionPolicyRespectsHighContrastAndSystemSettings(
        bool systemAnimation, bool profileAnimation, bool highContrast, bool expected) =>
        Assert.Equal(expected, VisualMotion.Allows(systemAnimation, profileAnimation, highContrast));

    [Theory]
    [InlineData(320, 1)]
    [InlineData(419, 1)]
    [InlineData(420, 2)]
    [InlineData(839, 2)]
    [InlineData(840, 4)]
    [InlineData(3840, 4)]
    public void HardwareCardsChooseReadableResponsiveColumns(double width, int expected) =>
        Assert.Equal(expected, HomeView.HardwareColumnsFor(width));

    [Theory]
    [InlineData(600, true)]
    [InlineData(899, true)]
    [InlineData(900, false)]
    [InlineData(1600, false)]
    public void HealthHeadersKeepActionsBelowLongLabelsAtCompactWidths(double width, bool expected) =>
        Assert.Equal(expected, HealthCheckWindow.CompactHeaderFor(width));

    [Fact]
    public void HardwareGridDeclaresAllResponsiveRowsAndColumns()
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", "HomeView.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var grid = Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Name") == "HardwareCardsGrid"));
        Assert.Equal(7, grid.Elements().Single(e => e.Name.LocalName == "Grid.RowDefinitions").Elements().Count());
        Assert.Equal(7, grid.Elements().Single(e => e.Name.LocalName == "Grid.ColumnDefinitions").Elements().Count());
        Assert.Equal(new[] { "CardCpu", "CardRam", "CardDisk", "CardGpu" },
            grid.Elements().Where(e => e.Name.LocalName == "Border").Select(e => (string?)e.Attribute(x + "Name")).ToArray());
    }

    [Fact]
    public void SharedSurfacesUseThemeTokensInsteadOfHardcodedRadius()
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Themes", "Styles.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        foreach (var key in new[] { "GearWinSectionGlyphStyle", "GearWinInsetPanelStyle" })
        {
            var style = Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Key") == key));
            Assert.Contains(style.Elements(), e => (string?)e.Attribute("Property") == "CornerRadius" &&
                (string?)e.Attribute("Value") == "{DynamicResource AppCornerRadius}");
        }
    }
}
