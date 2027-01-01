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
    [InlineData(true, true, false, 800, 600, true)]
    [InlineData(false, true, false, 800, 600, false)]
    [InlineData(true, false, false, 800, 600, false)]
    [InlineData(true, true, true, 800, 600, false)]
    [InlineData(true, true, false, 0, 600, false)]
    [InlineData(true, true, false, 800, double.NaN, false)]
    public void SplashLandingRequiresMotionAndVisibleMeasuredTarget(bool motion, bool visible,
        bool minimized, double width, double height, bool expected) =>
        Assert.Equal(expected, SplashWindow.CanLand(motion, visible, minimized, width, height));

    [Fact]
    public void SplashRetainsOriginalGearAndDoesNotStealFocusOrOverrideMotionPolicy()
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", "SplashWindow.xaml"));
        Assert.Equal("False", (string?)doc.Root!.Attribute("Topmost"));
        Assert.Equal("False", (string?)doc.Root.Attribute("ShowActivated"));
        Assert.Single(doc.Descendants().Where(e => e.Name.LocalName == "ThreeGearIcon"));
        var code = File.ReadAllText(Path.Combine(Root(), "Views", "SplashWindow.xaml.cs"));
        Assert.Contains("_delay.Stop();", code);
        Assert.Contains("PerformanceProfileService.Changed -= OnMotionPolicyChanged", code);
        Assert.Contains("SystemParameters.StaticPropertyChanged -= OnSystemMotionChanged", code);
        Assert.Contains("if (_landing || !CanLand", code);
        var startup = File.ReadAllText(Path.Combine(Root(), "App.xaml.cs"));
        Assert.Contains("if (Services.VisualMotion.IsAllowed)", startup);
        Assert.Contains("else ContinueStartup();", startup);
        Assert.Contains("ShowActivated = main.IsActive", startup);
    }

    [Fact]
    public void BloatwareActionsDoNotConsumeTheIdentityColumn()
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", "BloatwareView.xaml"));
        XElement Action(string handler) => Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute("Click") == handler));
        var install = Action("BtnBuiltinInstall_Click");
        Assert.Same(install.Parent, Action("BtnBuiltinRemove_Click").Parent);
        Assert.Equal("WrapPanel", install.Parent!.Name.LocalName);
        var recommended = Action("BtnRecommendedToggle_Click");
        Assert.Equal("1", (string?)recommended.Attribute("Grid.Row"));
        Assert.Equal("2", (string?)recommended.Attribute("Grid.ColumnSpan"));
        Assert.Equal("{Binding CanToggle}", (string?)recommended.Attribute("IsEnabled"));
        var remove = Action("BtnDeepUninstall_Click");
        Assert.Equal("1", (string?)remove.Attribute("Grid.Row"));
        Assert.Equal("{Binding CanRemove}", (string?)remove.Attribute("IsEnabled"));
        Assert.Equal("{Binding App.DisplayName}", (string?)remove.Attribute("AutomationProperties.HelpText"));
        Assert.Contains(doc.Descendants(), e => (string?)e.Attribute("Text") == "{Binding App.WingetId}" &&
            (string?)e.Attribute("TextWrapping") == "Wrap");
    }

    [Fact]
    public void UwpIdentityGetsProportionalSpaceAndKeepsGuardedSelection()
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", "UwpAppManagerWindow.xaml"));
        var columnGroups = doc.Descendants().Where(e => e.Name.LocalName == "Grid.ColumnDefinitions" &&
            e.Elements().Any(c => (string?)c.Attribute("Width") == "3*")).ToArray();
        Assert.Equal(2, columnGroups.Length);
        Assert.All(columnGroups, columns => Assert.Equal(2, columns.Elements().Count(c => (string?)c.Attribute("Width") == "1.25*")));
        Assert.Contains(doc.Descendants(), e => (string?)e.Attribute("Text") == "{Binding PackageName, Mode=OneTime}" &&
            (string?)e.Attribute("TextWrapping") == "Wrap");
        var selection = Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute("IsEnabled") == "{Binding CanSelect, Mode=OneTime}"));
        Assert.Equal("{Binding Selected, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}", (string?)selection.Attribute("IsChecked"));
        Assert.DoesNotContain(doc.Descendants(), e => (string?)e.Attribute("AutomationProperties.Name") == "{tr:Tr Sys_BatteryStatus}");
    }

    [Fact]
    public void UpdateActionStripWrapsBelowExistingFilters()
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", "OptimizationView.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement Named(string name) => Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Name") == name));
        var filters = Named("PanelUpdateFilters");
        var upgrade = Named("BtnUpgradeSelected");
        var store = Named("BtnCheckMsStore");
        Assert.Same(upgrade.Parent, store.Parent);
        Assert.Equal("WrapPanel", upgrade.Parent!.Name.LocalName);
        Assert.Equal("1", (string?)upgrade.Parent.Attribute("Grid.Row"));
        Assert.Same(filters.Parent, upgrade.Parent.Parent);
        Assert.Equal("BtnUpgradeSelected_Click", (string?)upgrade.Attribute("Click"));
        Assert.Equal("BtnCheckMsStore_Click", (string?)store.Attribute("Click"));
        Assert.Equal("218", (string?)Named("UpdateDialHost").Attribute("Width"));
    }

    [Fact]
    public void GameGalleryLabelsUseThemeForegroundAndBoundedHeaderWrapping()
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", "GamesMediaView.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        foreach (var name in new[] { "PinGame", "ChkFavoriteGames", "ChkGameGrid", "ChkPendingGames" })
        {
            var check = Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Name") == name));
            Assert.Equal("{DynamicResource TextBrush}", (string?)check.Attribute("Foreground"));
            var label = Assert.Single(check.Elements().Where(e => e.Name.LocalName == "TextBlock"));
            Assert.Equal("{DynamicResource TextBrush}", (string?)label.Attribute("Foreground"));
        }
        var header = Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Key") == "GameWrapHeader"));
        var text = Assert.Single(header.Elements());
        Assert.Equal("Wrap", (string?)text.Attribute("TextWrapping"));
        Assert.Equal("154", (string?)text.Attribute("MaxWidth"));
        Assert.Equal(6, doc.Descendants().Count(e => (string?)e.Attribute("HeaderTemplate") == "{StaticResource GameWrapHeader}"));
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

    [Theory]
    [InlineData(0, true)]
    [InlineData(320, true)]
    [InlineData(519, true)]
    [InlineData(520, false)]
    [InlineData(1200, false)]
    public void MaintenanceActionsUseCompactRowsAtNarrowWidths(double width, bool expected) =>
        Assert.Equal(expected, HealthView.CompactMaintenanceActionFor(width));

    [Fact]
    public void MaintenanceRowsRetainEveryActionAndWrapItsDescription()
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", "HealthView.xaml"));
        var rows = doc.Descendants().Where(e => (string?)e.Attribute("SizeChanged") ==
            "MaintenanceActionRow_SizeChanged").ToArray();
        Assert.Equal(8, rows.Length);
        var handlers = rows.Select(row =>
        {
            var action = Assert.Single(row.Elements().Where(e => e.Name.LocalName == "Button"));
            var description = Assert.Single(row.Elements().Where(e => e.Name.LocalName == "TextBlock"));
            Assert.Equal("{StaticResource GearWinWrappedActionGlyphTemplate}", (string?)action.Attribute("ContentTemplate"));
            Assert.Equal("Wrap", (string?)description.Attribute("TextWrapping"));
            Assert.Equal(2, row.Elements().Single(e => e.Name.LocalName == "Grid.RowDefinitions").Elements().Count());
            return (string?)action.Attribute("Click");
        }).ToArray();
        Assert.Equal(new[] { "BtnSfc_Click", "BtnDismCheckHealth_Click", "BtnDismRestoreHealth_Click",
            "BtnChkdsk_Click", "BtnRetrim_Click", "BtnFixShortcuts_Click", "BtnWinSxsCleanup_Click",
            "BtnDotNetVersion_Click" }, handlers);
    }

    [Fact]
    public void HealthCheckPreservesOneBoardAndPlacesCurrentDetailsBeforeOrderedChecklist()
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", "HealthCheckWindow.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement Named(string name) => Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Name") == name));
        var board = Named("BoardScan");
        Assert.Equal("BoardScanVisual", board.Name.LocalName);
        Assert.Single(doc.Descendants().Where(e => e.Name.LocalName == "BoardScanVisual"));
        Assert.Equal("False", (string?)board.Attribute("IsHitTestVisible"));
        var title = Named("TxtStageDetailTitle");
        var state = Named("TxtStageDetailState");
        var detail = Named("TxtStageDetailValue");
        Assert.Equal(title.Parent, state.Parent);
        Assert.Equal(title.Parent, detail.Parent);
        var list = Named("ListScanChecklist");
        var rightScroll = Assert.Single(list.Ancestors().Where(e => e.Name.LocalName == "ScrollViewer"));
        Assert.Contains(rightScroll.Descendants(), e => e == title);
        Assert.Equal("1", (string?)rightScroll.Attribute("Grid.Column"));
        Assert.True(title.IsBefore(list));
        Assert.Contains(list.Descendants(), e => (string?)e.Attribute("Text") == "{Binding StatusText}");
        Assert.Contains(list.Descendants(), e => (string?)e.Attribute("Text") == "{Binding Detail}");
    }

    [Fact]
    public void HardwareCardSizingPacksWideCardsWithoutOverlapOrExtraRows()
    {
        foreach (int columns in new[] { 1, 2, 4 })
        for (int mask = 0; mask < 16; mask++)
        {
            var keys = new[] { "cpu", "gpu", "ram", "disk" };
            var wide = keys.Where((key, index) => (mask & (1 << index)) != 0).ToArray();
            var plan = HomeView.PlanHardwareCards(columns, wide);
            var occupied = new System.Collections.Generic.HashSet<(int, int)>();
            Assert.Equal(4, plan.Count);
            foreach (var position in plan)
            {
                Assert.InRange(position.Row, 0, 3);
                Assert.InRange(position.Column + position.Span, 1, columns);
                for (int column = position.Column; column < position.Column + position.Span; column++)
                    Assert.True(occupied.Add((position.Row, column)));
            }
        }
        Assert.Equal(new[] { "cpu", "disk" }, HomeView.NormalizeWideCards(new[] { "disk", "unknown", "cpu", "cpu" }));
    }

    [Theory]
    [InlineData(-5, 24)]
    [InlineData(28, 28)]
    [InlineData(36, 36)]
    [InlineData(80, 80)]
    [InlineData(250, 160)]
    [InlineData(double.NaN, 36)]
    public void HardwareChartResizeIsBounded(double requested, int expected) =>
        Assert.Equal(expected, HardwareDashboardLayout.ClampChartHeight(requested));

    [Fact]
    public void ChartHeightSettingsAreScopedToKnownCardsAndThemes()
    {
        var normalized = HardwareDashboardLayout.NormalizeChartHeights(new System.Collections.Generic.Dictionary<string, int>
        { ["cpu"] = 80, ["gpu"] = 999, ["disk"] = -1, ["unknown"] = 42 });
        Assert.Equal(2, normalized.Count);
        Assert.Equal(80, normalized["cpu"]);
        Assert.Equal(160, normalized["gpu"]);
        var settings = new AppSettings();
        settings.HardwareChartHeights["Windows 11 Settings"] = normalized;
        var restored = AppSettingsService.ParseSettings(System.Text.Json.JsonSerializer.Serialize(settings));
        Assert.Equal(80, restored.HardwareChartHeights["Windows 11 Settings"]["cpu"]);
        Assert.False(restored.HardwareChartHeights.ContainsKey("Windows Classic"));
        Assert.Empty(new AppSettings().HardwareChartHeights);
    }

    [Theory]
    [InlineData("HomeView.xaml")]
    [InlineData("PcManagerHomeView.xaml")]
    public void OriginalHardwareChartsHaveOneSharedResizeOwner(string file)
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", file));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        foreach (var key in new[] { "Cpu", "Gpu", "Ram", "Disk" })
        {
            var usage = Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Name") == "Trend" + key));
            var temp = Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Name") == "Thermal" + key));
            Assert.Same(usage.Parent, temp.Parent);
            Assert.Equal(2, usage.Parent!.Elements().Single(e => e.Name.LocalName == "Grid.RowDefinitions").Elements().Count());
        }
        var style = XDocument.Load(Path.Combine(Root(), "Themes", "Styles.xaml"));
        Assert.Single(style.Descendants().Where(e => (string?)e.Attribute(x + "Key") == "HardwareChartResizeGripStyle"));
    }

    [Theory]
    [InlineData(4, 200, 200, 1, 1)]
    [InlineData(4, 200, 412, 1, 2)]
    [InlineData(4, 200, 836, 2, 4)]
    [InlineData(4, 200, 306, 1, 1)]
    [InlineData(4, 200, 306, 2, 2)]
    [InlineData(2, 200, 836, 1, 2)]
    [InlineData(1, 200, 836, 1, 1)]
    [InlineData(4, 0, 836, 2, 2)]
    [InlineData(4, 200, double.NaN, 2, 2)]
    public void HorizontalCardResizeSnapsToExistingTracks(int columns, double trackWidth,
        double requestedWidth, int currentSpan, int expected) =>
        Assert.Equal(expected, HardwareDashboardLayout.SnapHardwareSpan(columns, trackWidth, requestedWidth, currentSpan));

    [Fact]
    public void HiddenCardsReduceAvailableTracksWithoutReintroducingHiddenCards()
    {
        Assert.Equal(4, HardwareDashboardLayout.EffectiveHardwareColumns(1200, null));
        Assert.Equal(3, HardwareDashboardLayout.EffectiveHardwareColumns(1200, new[] { "cpu" }));
        Assert.Equal(1, HardwareDashboardLayout.EffectiveHardwareColumns(1200, new[] { "cpu", "gpu", "ram" }));
        var plan = HardwareDashboardLayout.PlanHardwareCards(3, null, hidden: new[] { "cpu" }, fullWidth: new[] { "gpu" });
        Assert.Equal(3, plan[0].Span);
        Assert.DoesNotContain(plan, item => item.Key == "cpu");
    }

    [Fact]
    public void FullWidthHardwareCardsPackWithoutOverlapAndRetainLegacyWideSize()
    {
        var keys = new[] { "cpu", "gpu", "ram", "disk" };
        foreach (int columns in new[] { 1, 2, 4 })
        for (int mask = 0; mask < 16; mask++)
        for (int wideMask = 0; wideMask < 16; wideMask++)
        {
            var full = keys.Where((key, index) => (mask & (1 << index)) != 0).ToArray();
            var wide = keys.Where((key, index) => (wideMask & (1 << index)) != 0).ToArray();
            var plan = HardwareDashboardLayout.PlanHardwareCards(columns, wide, fullWidth: full);
            var occupied = new System.Collections.Generic.HashSet<(int, int)>();
            Assert.Equal(4, plan.Count);
            foreach (var item in plan)
            {
                Assert.InRange(item.Row, 0, 3);
                Assert.InRange(item.Column + item.Span, 1, columns);
                Assert.Equal(full.Contains(item.Key) ? columns : wide.Contains(item.Key) ? Math.Min(2, columns) : 1, item.Span);
                if (full.Contains(item.Key)) Assert.Equal(0, item.Column);
                for (int column = item.Column; column < item.Column + item.Span; column++)
                    Assert.True(occupied.Add((item.Row, column)));
            }
        }
        var settings = new AppSettings();
        settings.HardwareFullWidthCards["Windows 11 Settings"] = new() { "gpu" };
        var restored = AppSettingsService.ParseSettings(System.Text.Json.JsonSerializer.Serialize(settings));
        Assert.Equal(new[] { "gpu" }, restored.HardwareFullWidthCards["Windows 11 Settings"]);
        Assert.False(restored.HardwareFullWidthCards.ContainsKey("Windows Classic"));
        Assert.Empty(new AppSettings().HardwareFullWidthCards);
    }

    [Fact]
    public void HardwareLayoutRetainsUserOrderAndAlwaysLeavesOneVisibleCard()
    {
        Assert.Equal(new[] { "disk", "gpu", "cpu", "ram" },
            HomeView.NormalizeHardwareOrder(new[] { "disk", "unknown", "gpu", "disk" }));
        Assert.Equal(3, HomeView.NormalizeHardwareHidden(new[] { "cpu", "gpu", "ram", "disk" }).Count);
        var plan = HomeView.PlanHardwareCards(2, new[] { "disk" },
            new[] { "disk", "ram", "cpu", "gpu" }, new[] { "gpu" });
        Assert.Equal(new[] { "disk", "ram", "cpu" }, plan.Select(item => item.Key));
        Assert.Equal((0, 0, 2), (plan[0].Row, plan[0].Column, plan[0].Span));
        Assert.Equal((1, 0, 1), (plan[1].Row, plan[1].Column, plan[1].Span));
        Assert.Equal((1, 1, 1), (plan[2].Row, plan[2].Column, plan[2].Span));
        var settings = new AppSettings();
        settings.HardwareWideCards["Windows 11 Settings"] = new() { "disk" };
        settings.HardwareCardOrder["Windows 11 Settings"] = new() { "disk", "ram" };
        settings.HardwareHiddenCards["Windows 11 Settings"] = new() { "gpu" };
        var restored = AppSettingsService.ParseSettings(System.Text.Json.JsonSerializer.Serialize(settings));
        Assert.Equal(new[] { "disk" }, restored.HardwareWideCards["Windows 11 Settings"]);
        Assert.Equal(new[] { "disk", "ram" }, restored.HardwareCardOrder["Windows 11 Settings"]);
        Assert.Equal(new[] { "gpu" }, restored.HardwareHiddenCards["Windows 11 Settings"]);
        Assert.False(restored.HardwareWideCards.ContainsKey("Windows Classic"));
    }

    [Fact]
    public void RestoringOneHiddenCardPreservesOtherHiddenCardsAndUserOrder()
    {
        var hidden = new[] { "cpu", "gpu", "ram" };
        var restored = HardwareDashboardLayout.RestoreHardwareCard(hidden, "gpu");
        Assert.Equal(new[] { "cpu", "ram" }, restored);
        Assert.Equal(hidden, HardwareDashboardLayout.RestoreHardwareCard(hidden, "unknown"));
        var plan = HomeView.PlanHardwareCards(2, new[] { "gpu" },
            new[] { "disk", "gpu", "ram", "cpu" }, restored);
        Assert.Equal(new[] { "disk", "gpu" }, plan.Select(x => x.Key));
        Assert.Equal(2, plan[1].Span);
        Assert.Equal(1, plan[1].Row);
    }

    [Theory]
    [InlineData("HomeView.xaml", false)]
    [InlineData("PcManagerHomeView.xaml", true)]
    public void HardwareGridDeclaresAllResponsiveRowsAndColumns(string fileName, bool hero)
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", fileName));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var grid = Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Name") == "HardwareCardsGrid"));
        Assert.Equal(7, grid.Elements().Single(e => e.Name.LocalName == "Grid.RowDefinitions").Elements().Count());
        Assert.Equal(7, grid.Elements().Single(e => e.Name.LocalName == "Grid.ColumnDefinitions").Elements().Count());
        var expected = hero ? new[] { "CardCpu", "CardGpu", "CardRam", "CardDisk" }
            : new[] { "CardCpu", "CardRam", "CardDisk", "CardGpu" };
        Assert.Equal(expected, grid.Elements().Where(e => e.Name.LocalName == "Border").Select(e => (string?)e.Attribute(x + "Name")).ToArray());
        Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Name") == "BtnHardwareLayout"));
        Assert.Null(grid.Attribute("SizeChanged")); // one shared controller owns reflow
        var code = File.ReadAllText(Path.Combine(Root(), "Views", fileName + ".cs"));
        Assert.Contains("new HardwareDashboardLayout(HardwareCardsGrid, BtnHardwareLayout)", code);
    }

    [Fact]
    public void UpdateCardsUseWrappingActionsAndPaletteContrast()
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", "OptimizationView.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var app = Assert.Single(doc.Descendants().Where(e => e.Name.LocalName == "DataTemplate" &&
            ((string?)e.Attribute("DataType"))?.Contains("WingetUpdateRow", StringComparison.Ordinal) == true));
        var wrap = Assert.Single(app.Descendants().Where(e => e.Name.LocalName == "WrapPanel"));
        Assert.Equal("1", (string?)wrap.Attribute("Grid.Row"));
        Assert.Equal(3, wrap.Elements().Count(e => e.Name.LocalName == "Button"));
        Assert.Contains(wrap.Elements(), e => (string?)e.Attribute("Style") == "{StaticResource DangerButtonStyle}");
        Assert.All(doc.Descendants().Where(e => (string?)e.Attribute("Text") == "{Binding SourceBadge}"),
            e => Assert.Equal("{DynamicResource AccentSurfaceTextBrush}", (string?)e.Attribute("Foreground")));
    }

    [Theory]
    [InlineData(25L, 100d, 0.25)]
    [InlineData(1L, 1000d, 0.001)]
    [InlineData(0L, 100d, 0)]
    [InlineData(-1L, 100d, 0)]
    [InlineData(101L, 100d, 0)]
    [InlineData(1L, 0d, 0)]
    public void StorageMapUsesExactDisplayedByteShares(long bytes, double total, double expected) =>
        Assert.Equal(expected, DiskDrilldownWindow.DisplayedShare(bytes, total), 9);

    [Theory]
    [InlineData(24, 24, true)]
    [InlineData(80, 40, true)]
    [InlineData(23, 80, false)]
    [InlineData(80, 23, false)]
    [InlineData(double.NaN, 30, false)]
    [InlineData(30, double.PositiveInfinity, false)]
    public void StorageMapKeyboardAdmissionKeepsTinyAreasInTheList(double width, double height, bool expected) =>
        Assert.Equal(expected, DiskDrilldownWindow.MapTileKeyboardReachable(width, height));

    [Fact]
    public void StorageMapUsesNativeButtonTemplateAndAccessibleFocusRing()
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", "DiskDrilldownWindow.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var style = Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Key") == "DiskMapTileStyle"));
        Assert.Equal("Button", (string?)style.Attribute("TargetType"));
        Assert.Contains(style.Descendants(), e => (string?)e.Attribute("Property") == "IsKeyboardFocused");
        Assert.Contains(style.Descendants(), e => (string?)e.Attribute(x + "Name") == "FocusRing");
        var code = File.ReadAllText(Path.Combine(Root(), "Views", "DiskDrilldownWindow.xaml.cs"));
        Assert.Contains("block.Click +=", code);
        Assert.Contains("AutomationProperties.SetName(block, tooltip)", code);
        Assert.DoesNotContain("block.MouseLeftButtonUp +=", code);
    }

    [Fact]
    public void StorageMapTextRemainsReadableAcrossAllThemeVariants()
    {
        foreach (var pair in ThemeCatalog.AllIncludingSkins)
        foreach (bool dark in new[] { false, true })
        {
            var palette = pair.Get(dark);
            for (int i = 0; i < 4; i++)
            {
                var fill = DiskDrilldownWindow.MapFill(palette.CardBg, palette.Accent, i);
                var foreground = OpsisThemeBridge.ReadableText(palette.Text, fill);
                Assert.Equal(255, fill.A);
                Assert.True(OpsisThemeBridge.ContrastRatio(foreground, fill) >= 4.5,
                    pair.DisplayName + "/" + dark + "/" + i);
            }
        }
    }

    [Theory]
    [InlineData(true, true, true, false, false, true, false, true)]
    [InlineData(false, true, true, false, false, true, false, false)]
    [InlineData(true, false, true, false, false, true, false, false)]
    [InlineData(true, true, false, false, false, true, false, false)]
    [InlineData(true, true, true, true, false, true, false, false)]
    [InlineData(true, true, true, false, true, true, false, false)]
    [InlineData(true, true, true, false, false, false, false, false)]
    [InlineData(true, true, true, false, false, true, true, false)]
    public void SignatureGlassNativeAdmissionRequiresAnIndependentCompatibleSurface(
        bool enabled, bool windows11, bool x64, bool layered, bool highContrast,
        bool active, bool lowTier, bool expected) =>
        Assert.Equal(expected, SignatureGlassSurface.NativeAllowed(enabled, windows11, x64, layered,
            highContrast, active, lowTier));

    [Fact]
    public void SignatureGlassIsOptInAndHasItsOwnShellRow()
    {
        Assert.False(new AppSettings().SignatureGlassEnabled);
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var doc = XDocument.Load(Path.Combine(Root(), "MainWindow.xaml"));
        var glass = Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Name") == "SignatureGlassAccent"));
        var content = Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute(x + "Name") == "ContentRow"));
        Assert.Equal("Collapsed", (string?)glass.Attribute("Visibility"));
        Assert.NotEqual((string?)content.Attribute("Grid.Row"), (string?)glass.Attribute("Grid.Row"));
        Assert.Equal(glass.Parent, content.Parent);
        var appearance = XDocument.Load(Path.Combine(Root(), "Views", "AppearanceSettingsWindow.xaml"));
        Assert.Single(appearance.Descendants().Where(e => (string?)e.Attribute(x + "Name") == "ChkSignatureGlass"));
    }

    [Theory]
    [InlineData("AdvancedView.xaml", "BtnWslShutdownAll_Click", "BtnWslUpdate_Click")]
    [InlineData("AdvancedView.xaml", "BtnEnableAutologon_Click", "BtnDisableAutologon_Click")]
    [InlineData("GamesMediaView.xaml", "BtnCleanShader_Click", "BtnCleanLauncherCache_Click")]
    [InlineData("GamesMediaView.xaml", "BtnOpenSound_Click", "BtnOpenMixer_Click")]
    [InlineData("GamesMediaView.xaml", "BtnOpenCameraPrivacy_Click", "BtnOpenMicPrivacy_Click")]
    [InlineData("GamesMediaView.xaml", "BtnTestCamera_Click", "BtnTestMic_Click")]
    public void ActionPairsWrapWithoutChangingOriginalHandlers(string file, string first, string second)
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", file));
        XElement Find(string handler) => Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute("Click") == handler));
        var a = Find(first); var b = Find(second);
        Assert.Same(a.Parent, b.Parent);
        Assert.Equal("WrapPanel", a.Parent!.Name.LocalName);
        Assert.Null(a.Attribute("Width"));
        Assert.Null(b.Attribute("Width"));
    }

    [Fact]
    public void FirewallRuleIdentityIsReadableBeforeToggling()
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", "NetworkView.xaml"));
        var run = Assert.Single(doc.Descendants().Where(e => (string?)e.Attribute("Text") == "{Binding Rule.DisplayName, Mode=OneWay}"));
        var label = run.Parent!;
        Assert.Equal("Wrap", (string?)label.Attribute("TextWrapping"));
        Assert.NotNull(label.Attribute("ToolTip"));
        Assert.Contains(label.Parent!.Elements(), e => (string?)e.Attribute("Click") == "ToggleFirewallRule_Click");
    }

    [Theory]
    [InlineData("AdvancedView.xaml", "{Binding FriendlyName}")]
    [InlineData("GamesMediaView.xaml", "{Binding Name}")]
    public void TrimmedInventoryNamesExposeFullLabel(string file, string binding)
    {
        var doc = XDocument.Load(Path.Combine(Root(), "Views", file));
        Assert.Contains(doc.Descendants(), e => (string?)e.Attribute("Text") == binding &&
            (string?)e.Attribute("TextTrimming") == "CharacterEllipsis" &&
            (string?)e.Attribute("ToolTip") == binding);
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
