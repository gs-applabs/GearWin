using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace OptimizerWpf.Tests;

public sealed class LargeFileActionLayoutTests
{
    [Fact]
    public void DrilldownActionsReuseExistingReadOnlyHandlersAndWrap()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "wpf", "OptimizerWpf", "Views"))) root = root.Parent;
        Assert.NotNull(root);
        var doc = XDocument.Load(Path.Combine(root!.FullName, "wpf", "OptimizerWpf", "Views", "DiskDrilldownWindow.xaml"));
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace name = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement ByName(string value) => doc.Descendants().Single(e => (string?)e.Attribute(name + "Name") == value);
        var panel = ByName("FilterPanel");
        Assert.Equal(wpf + "WrapPanel", panel.Name);
        foreach (var (id, handler) in new[] { ("ExportButton", "Export_Click"), ("AnalyzeSelectedButton", "OpenFolder_Click"), ("CopySelectedButton", "CopyPath_Click") })
        {
            var action = ByName(id);
            Assert.Same(panel, action.Parent);
            Assert.Equal(handler, (string?)action.Attribute("Click"));
            Assert.Null(action.Attribute("Width"));
            Assert.Null(action.Attribute("Height"));
            Assert.NotNull(action.Attribute("AutomationProperties.AutomationId"));
        }
    }

    [Fact]
    public void StorageActionsCanWrapAndHaveNoFixedWidthOrHeight()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "wpf", "OptimizerWpf", "Views"))) root = root.Parent;
        Assert.NotNull(root);
        var doc = XDocument.Load(Path.Combine(root!.FullName, "wpf", "OptimizerWpf", "Views", "SystemView.xaml"));
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace name = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement ByName(string value) => doc.Descendants().Single(e => (string?)e.Attribute(name + "Name") == value);
        foreach (var panelName in new[] {"StorageSearchActions", "StorageRowActions"})
        {
            var panel = ByName(panelName);
            Assert.Equal(wpf + "WrapPanel", panel.Name);
            var actions = panel.Elements(wpf + "Button").ToArray();
            Assert.Equal(panelName == "StorageSearchActions" ? 4 : 2, actions.Length);
            foreach (var action in actions)
            {
                Assert.Null(action.Attribute("Width"));
                Assert.Null(action.Attribute("Height"));
                Assert.True(double.Parse(action.Attribute("MinHeight")!.Value, System.Globalization.CultureInfo.InvariantCulture) >= 34);
                Assert.NotNull(action.Attribute("AutomationProperties.AutomationId"));
            }
        }
        var recycle = ByName("RecycleResultButton");
        var shred = ByName("ShredResultButton");
        Assert.Equal("BtnRecycleFile_Click", (string?)recycle.Attribute("Click"));
        Assert.Equal("BtnShredFile_Click", (string?)shred.Attribute("Click"));
        Assert.Contains("DangerButtonStyle", (string?)shred.Attribute("Style") ?? "");
        Assert.Equal("Disabled", (string?)ByName("ListStorageResults").Attribute("ScrollViewer.HorizontalScrollBarVisibility"));
        Assert.Equal("Stretch", (string?)ByName("ListStorageResults").Attribute("HorizontalContentAlignment"));
    }
}
