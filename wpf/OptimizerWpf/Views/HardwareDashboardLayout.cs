using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views;

// Shared presentation controller for both Home variants; no global subscriptions,
// new telemetry providers or duplicated layout settings.
internal sealed class HardwareDashboardLayout
{
    private readonly Grid _grid;
    private readonly Button _button;
    private readonly Dictionary<string, (FrameworkElement Usage, FrameworkElement Temperature, int DefaultHeight)> _charts = new(StringComparer.Ordinal);

    internal HardwareDashboardLayout(Grid grid, Button button)
    {
        _grid = grid;
        _button = button;
        ConfigureHardwareCardMenus();
        _grid.SizeChanged += HardwareCards_SizeChanged;
        _grid.Loaded += (_, _) => RefreshHardwareLayout();
        _button.Click += HardwareLayout_Click;
    }

    // Responsive layout reuses the same card instances, bindings and sensor subscriptions.
    internal static int HardwareColumnsFor(double width) =>
        !double.IsFinite(width) || width < 420 ? 1 : width < 840 ? 2 : 4;

    internal static int EffectiveHardwareColumns(double width, IEnumerable<string>? hidden) =>
        Math.Min(HardwareColumnsFor(width), 4 - NormalizeHardwareHidden(hidden).Count);

    // Width changes snap to the existing responsive tracks; they never create a second layout.
    internal static int SnapHardwareSpan(int columns, double trackWidth, double requestedWidth, int currentSpan)
    {
        columns = Math.Clamp(columns, 1, 4);
        currentSpan = Math.Clamp(currentSpan, 1, columns);
        if (!double.IsFinite(trackWidth) || trackWidth <= 0 || !double.IsFinite(requestedWidth))
            return currentSpan;
        return new[] { 1, Math.Min(2, columns), columns }.Distinct()
            .OrderBy(span => Math.Abs(requestedWidth - (span * trackWidth + (span - 1) * 12)))
            .ThenBy(span => span == currentSpan ? 0 : 1).First();
    }

    private static readonly string[] HardwareCardKeys = { "cpu", "gpu", "ram", "disk" };

    internal static IReadOnlyList<string> NormalizeWideCards(IEnumerable<string>? saved)
    {
        var known = (saved ?? Array.Empty<string>()).Take(32).ToHashSet(StringComparer.Ordinal);
        return HardwareCardKeys.Where(known.Contains).ToArray();
    }

    internal static IReadOnlyList<string> NormalizeHardwareOrder(IEnumerable<string>? saved) =>
        (saved ?? Array.Empty<string>()).Take(32).Where(key => HardwareCardKeys.Contains(key, StringComparer.Ordinal))
            .Concat(HardwareCardKeys).Distinct(StringComparer.Ordinal).ToArray();

    internal static IReadOnlyList<string> NormalizeHardwareHidden(IEnumerable<string>? saved) =>
        (saved ?? Array.Empty<string>()).Take(32).Where(key => HardwareCardKeys.Contains(key, StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal).Take(HardwareCardKeys.Length - 1).ToArray();

    internal static IReadOnlyList<(string Key, int Row, int Column, int Span)> PlanHardwareCards(
        int columns, IEnumerable<string>? wide, IEnumerable<string>? order = null, IEnumerable<string>? hidden = null,
        IEnumerable<string>? fullWidth = null)
    {
        columns = Math.Clamp(columns, 1, 4);
        var expanded = NormalizeWideCards(wide);
        var full = NormalizeWideCards(fullWidth);
        var excluded = NormalizeHardwareHidden(hidden);
        var visible = NormalizeHardwareOrder(order).Where(key => !excluded.Contains(key)).ToArray();
        var positions = new List<(string Key, int Row, int Column, int Span)>();
        int row = 0, column = 0;
        foreach (var key in visible)
        {
            int span = full.Contains(key) ? columns : columns > 1 && expanded.Contains(key) ? 2 : 1;
            if (column + span > columns) { row++; column = 0; }
            positions.Add((key, row, column, span));
            column += span;
            if (column == columns) { row++; column = 0; }
        }
        return positions;
    }

    private sealed record HardwareLayout(IReadOnlyList<string> Wide, IReadOnlyList<string> Order,
        IReadOnlyList<string> Hidden, IReadOnlyList<string> FullWidth);

    private static HardwareLayout SavedHardwareLayout()
    {
        var settings = AppSettingsService.Current;
        var theme = ThemeManager.CurrentPair.DisplayName;
        List<string>? Get(Dictionary<string, List<string>>? map) =>
            map != null && map.TryGetValue(theme, out var saved) ? saved : null;
        var full = NormalizeWideCards(Get(settings.HardwareFullWidthCards));
        return new(NormalizeWideCards(Get(settings.HardwareWideCards)).Except(full, StringComparer.Ordinal).ToArray(),
            NormalizeHardwareOrder(Get(settings.HardwareCardOrder)), NormalizeHardwareHidden(Get(settings.HardwareHiddenCards)), full);
    }

    internal static void ReflowHardwareCards(Grid grid, double width, IEnumerable<string>? wide = null,
        IEnumerable<string>? order = null, IEnumerable<string>? hidden = null, IEnumerable<string>? fullWidth = null)
    {
        if (!double.IsFinite(width) || width <= 0 || grid.Children.Count != 4 ||
            grid.ColumnDefinitions.Count != 7 || grid.RowDefinitions.Count != 7) return;
        var excluded = NormalizeHardwareHidden(hidden);
        int columns = EffectiveHardwareColumns(width, excluded);
        var positions = PlanHardwareCards(columns, wide, order, excluded, fullWidth);
        int rows = positions.Max(p => p.Row) + 1;
        var star = new GridLength(1, GridUnitType.Star);
        var zero = new GridLength(0);
        var gap = new GridLength(12);
        for (int i = 0; i < 7; i++)
        {
            var column = i >= columns * 2 - 1 ? zero : i % 2 == 0 ? star : gap;
            var row = i >= rows * 2 - 1 ? zero : i % 2 == 0 ? GridLength.Auto : gap;
            if (grid.ColumnDefinitions[i].Width != column) grid.ColumnDefinitions[i].Width = column;
            if (grid.RowDefinitions[i].Height != row) grid.RowDefinitions[i].Height = row;
        }
        // Keep the original UI instances and hardware bindings intact.
        // Both actual views name their cards; synthetic regression grids retain legacy ordering.
        var visualOrder = new[] { "CardCpu", "CardGpu", "CardRam", "CardDisk" }
            .Select(name => grid.Children.Cast<UIElement>().FirstOrDefault(child => child is FrameworkElement element && element.Name == name))
            .ToArray();
        if (visualOrder.Any(card => card == null))
            visualOrder = new[] { grid.Children[0], grid.Children[3], grid.Children[1], grid.Children[2] };
        for (int i = 0; i < visualOrder.Length; i++)
        {
            var card = visualOrder[i]!;
            var key = HardwareCardKeys[i];
            var placement = positions.FirstOrDefault(p => p.Key == key);
            card.Visibility = placement.Key == null ? Visibility.Collapsed : Visibility.Visible;
            // Tab order follows the user-visible order, not the XAML declaration order.
            if (placement.Key == null) continue;
            KeyboardNavigation.SetTabIndex(card, placement.Row * 4 + placement.Column);
            int column = placement.Column * 2, row = placement.Row * 2;
            int span = placement.Span * 2 - 1;
            if (Grid.GetColumnSpan(card) != span) Grid.SetColumnSpan(card, span);
            if (Grid.GetColumn(card) != column) Grid.SetColumn(card, column);
            if (Grid.GetRow(card) != row) Grid.SetRow(card, row);
        }
    }

    private void HardwareCards_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is Grid grid && e.WidthChanged)
        {
            var layout = SavedHardwareLayout();
            ReflowHardwareCards(grid, e.NewSize.Width, layout.Wide, layout.Order, layout.Hidden, layout.FullWidth);
        }
    }

    internal void RefreshHardwareLayout()
    {
        var layout = SavedHardwareLayout();
        ReflowHardwareCards(_grid, _grid.ActualWidth, layout.Wide, layout.Order, layout.Hidden, layout.FullWidth);
        var heights = SavedChartHeights();
        foreach (var (key, charts) in _charts)
            ApplyChartHeight(key, heights.TryGetValue(key, out int height) ? height : charts.DefaultHeight);
    }

    internal static int ClampChartHeight(double height, int fallback = 36) =>
        (int)Math.Round(Math.Clamp(double.IsFinite(height) ? height : fallback, 24, 160));

    internal static Dictionary<string, int> NormalizeChartHeights(IReadOnlyDictionary<string, int>? heights)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (heights != null)
            foreach (var key in HardwareCardKeys)
                if (heights.TryGetValue(key, out int height) && height > 0)
                    result[key] = ClampChartHeight(height);
        return result;
    }

    private static Dictionary<string, int> SavedChartHeights()
    {
        var map = AppSettingsService.Current.HardwareChartHeights;
        return NormalizeChartHeights(map != null && map.TryGetValue(ThemeManager.CurrentPair.DisplayName, out var saved) ? saved : null);
    }

    private void ApplyChartHeight(string key, int height)
    {
        if (!_charts.TryGetValue(key, out var charts)) return;
        height = ClampChartHeight(height, charts.DefaultHeight);
        if (charts.Usage.Height != height) charts.Usage.Height = height;
        if (charts.Temperature.Height != height) charts.Temperature.Height = height;
    }

    private void SaveChartHeight(string key, int? height)
    {
        if (!_charts.ContainsKey(key)) return;
        var settings = AppSettingsService.Current;
        var previous = settings.HardwareChartHeights;
        var theme = ThemeManager.CurrentPair.DisplayName;
        var next = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        foreach (var pair in ThemeCatalog.AllIncludingSkins)
            if (previous != null && previous.TryGetValue(pair.DisplayName, out var saved))
                next[pair.DisplayName] = NormalizeChartHeights(saved);
        var current = SavedChartHeights();
        if (height.HasValue) current[key] = ClampChartHeight(height.Value);
        else current.Remove(key);
        if (current.Count == 0) next.Remove(theme); else next[theme] = current;
        settings.HardwareChartHeights = next;
        if (!AppSettingsService.TrySave())
        {
            settings.HardwareChartHeights = previous;
            StatusService.ReportKey("Adv_Failed");
        }
        RefreshHardwareLayout();
    }

    private static IEnumerable<FrameworkElement> NamedDescendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is FrameworkElement element) yield return element;
            foreach (var nested in NamedDescendants(child)) yield return nested;
        }
    }

    private void ConfigureChartResize(FrameworkElement card, string key)
    {
        var suffix = char.ToUpperInvariant(key[0]) + key.Substring(1);
        var elements = NamedDescendants(card).ToArray();
        var usage = elements.FirstOrDefault(e => e.Name == "Trend" + suffix);
        var thermal = elements.FirstOrDefault(e => e.Name == "Thermal" + suffix);
        if (usage == null || thermal == null || LogicalTreeHelper.GetParent(usage) is not Grid chartGrid ||
            LogicalTreeHelper.GetParent(thermal) != chartGrid || chartGrid.RowDefinitions.Count != 2 ||
            chartGrid.ColumnDefinitions.Count != 3) return;
        _charts[key] = (usage, thermal, ClampChartHeight(usage.Height));
        var grip = new Thumb { Height = 14, Cursor = Cursors.SizeNS, Focusable = true };
        grip.SetResourceReference(FrameworkElement.StyleProperty, "HardwareChartResizeGripStyle");
        void Label()
        {
            string label = HardwareCardTitle(key) + " · " + LanguageService.T("Visual_ChartResize");
            grip.ToolTip = label;
            System.Windows.Automation.AutomationProperties.SetName(grip, label);
        }
        Label();
        grip.GotKeyboardFocus += (_, _) => Label();
        grip.MouseEnter += (_, _) => Label();
        chartGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(grip, 2); Grid.SetColumnSpan(grip, 2);
        chartGrid.Children.Add(grip);
        double dragHeight = 0;
        int originalHeight = 0;
        string? dragTheme = null;
        grip.DragStarted += (_, _) =>
        {
            originalHeight = ClampChartHeight(usage.Height);
            dragHeight = originalHeight;
            dragTheme = ThemeManager.CurrentPair.DisplayName;
        };
        grip.DragDelta += (_, e) =>
        {
            if (dragTheme != ThemeManager.CurrentPair.DisplayName) { grip.CancelDrag(); return; }
            dragHeight = Math.Clamp(dragHeight + e.VerticalChange, 24, 160);
            ApplyChartHeight(key, ClampChartHeight(dragHeight));
        };
        grip.DragCompleted += (_, e) =>
        {
            bool commit = !e.Canceled && dragTheme == ThemeManager.CurrentPair.DisplayName &&
                ClampChartHeight(dragHeight) != originalHeight;
            dragTheme = null;
            if (commit) SaveChartHeight(key, ClampChartHeight(dragHeight));
            else RefreshHardwareLayout();
        };
        grip.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && grip.IsDragging) { grip.CancelDrag(); e.Handled = true; return; }
            if (grip.IsDragging) return;
            if (e.Key == Key.Up || e.Key == Key.Down)
            {
                SaveChartHeight(key, ClampChartHeight(usage.Height + (e.Key == Key.Down ? 8 : -8)));
                e.Handled = true;
            }
            else if (e.Key == Key.Home)
            {
                SaveChartHeight(key, null);
                e.Handled = true;
            }
        };
        grip.Unloaded += (_, _) => { if (grip.IsDragging) grip.CancelDrag(); };
        ConfigureWidthResize(card, key, chartGrid);
    }

    private void ConfigureWidthResize(FrameworkElement card, string key, Grid chartGrid)
    {
        var grip = new Thumb { Height = 14, Cursor = Cursors.SizeWE, Focusable = true };
        grip.SetResourceReference(FrameworkElement.StyleProperty, "HardwareWidthResizeGripStyle");
        void Label()
        {
            string label = HardwareCardTitle(key) + " · " + LanguageService.T("Visual_WidthResize");
            grip.ToolTip = label;
            System.Windows.Automation.AutomationProperties.SetName(grip, label);
        }
        Label();
        grip.GotKeyboardFocus += (_, _) => Label();
        grip.MouseEnter += (_, _) => Label();
        Grid.SetRow(grip, 2); Grid.SetColumn(grip, 2);
        chartGrid.Children.Add(grip);

        HardwareLayout? initial = null;
        string? theme = null;
        double gridWidth = 0, pointerX = 0, trackWidth = 0;
        int originalSpan = 1, previewSpan = 1, columns = 1;
        HardwareLayoutAction ActionFor(int span, int count) =>
            span <= 1 ? HardwareLayoutAction.Standard :
            span == count && count > 2 ? HardwareLayoutAction.FullWidth : HardwareLayoutAction.Wide;
        void Preview(int span)
        {
            if (initial == null) return;
            var wide = initial.Wide.Where(k => k != key).ToList();
            var full = initial.FullWidth.Where(k => k != key).ToList();
            if (span == originalSpan) { wide = initial.Wide.ToList(); full = initial.FullWidth.ToList(); }
            else if (ActionFor(span, columns) == HardwareLayoutAction.FullWidth) full.Add(key);
            else if (span > 1) wide.Add(key);
            ReflowHardwareCards(_grid, gridWidth, wide, initial.Order, initial.Hidden, full);
        }
        grip.DragStarted += (_, _) =>
        {
            initial = SavedHardwareLayout();
            theme = ThemeManager.CurrentPair.DisplayName;
            gridWidth = _grid.ActualWidth;
            columns = EffectiveHardwareColumns(gridWidth, initial.Hidden);
            trackWidth = (gridWidth - (columns - 1) * 12) / columns;
            originalSpan = previewSpan = (Grid.GetColumnSpan(card) + 1) / 2;
            pointerX = Mouse.GetPosition(_grid).X;
            if (columns <= 1 || trackWidth <= 0) grip.CancelDrag();
        };
        grip.DragDelta += (_, _) =>
        {
            if (initial == null || theme != ThemeManager.CurrentPair.DisplayName ||
                Math.Abs(_grid.ActualWidth - gridWidth) > 1 || !card.IsVisible)
            { grip.CancelDrag(); return; }
            double requested = originalSpan * trackWidth + (originalSpan - 1) * 12 +
                Mouse.GetPosition(_grid).X - pointerX;
            int next = SnapHardwareSpan(columns, trackWidth, requested, previewSpan);
            if (next != previewSpan) { previewSpan = next; Preview(next); }
        };
        grip.DragCompleted += (_, e) =>
        {
            bool commit = !e.Canceled && initial != null && theme == ThemeManager.CurrentPair.DisplayName &&
                Math.Abs(_grid.ActualWidth - gridWidth) <= 1 && card.IsVisible && previewSpan != originalSpan;
            initial = null; theme = null;
            if (commit) ChangeHardwareLayout(key, ActionFor(previewSpan, columns));
            // Restore persisted layout after cancellation or save failure.
            RefreshHardwareLayout();
        };
        grip.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && grip.IsDragging) { grip.CancelDrag(); e.Handled = true; return; }
            if (grip.IsDragging) return;
            if (e.Key == Key.Home)
            {
                ChangeHardwareLayout(key, HardwareLayoutAction.Standard);
                e.Handled = true; return;
            }
            if (e.Key != Key.Left && e.Key != Key.Right) return;
            var layout = SavedHardwareLayout();
            int available = EffectiveHardwareColumns(_grid.ActualWidth, layout.Hidden);
            int span = (Grid.GetColumnSpan(card) + 1) / 2;
            var choices = new[] { 1, Math.Min(2, available), available }.Distinct().ToArray();
            int index = Array.IndexOf(choices, span);
            if (index >= 0)
            {
                int next = Math.Clamp(index + (e.Key == Key.Right ? 1 : -1), 0, choices.Length - 1);
                if (next != index) ChangeHardwareLayout(key, ActionFor(choices[next], available));
            }
            e.Handled = true;
        };
        grip.Unloaded += (_, _) => { if (grip.IsDragging) grip.CancelDrag(); };
    }

    private enum HardwareLayoutAction { Wide, FullWidth, Standard, Earlier, Later, Hide, RestoreOne, Restore, Reset }

    // Restore only the requested card; retain other hidden cards and the user's order.
    internal static IReadOnlyList<string> RestoreHardwareCard(IEnumerable<string>? hidden, string key) =>
        NormalizeHardwareHidden(hidden).Where(item => !string.Equals(item, key, StringComparison.Ordinal)).ToArray();

    private void ChangeHardwareLayout(string key, HardwareLayoutAction action)
    {
        var settings = AppSettingsService.Current;
        var current = SavedHardwareLayout();
        var wide = current.Wide.ToList();
        var full = current.FullWidth.ToList();
        var order = current.Order.ToList();
        var hidden = current.Hidden.ToList();
        var visible = order.Where(item => !hidden.Contains(item)).ToList();
        int index = visible.IndexOf(key);
        if (action is not (HardwareLayoutAction.Reset or HardwareLayoutAction.Restore or HardwareLayoutAction.RestoreOne) && index < 0) return;
        if (action == HardwareLayoutAction.RestoreOne && !hidden.Contains(key)) return;
        switch (action)
        {
            case HardwareLayoutAction.Wide:
                full.Remove(key);
                if (!wide.Contains(key)) wide.Add(key);
                break;
            case HardwareLayoutAction.FullWidth:
                wide.Remove(key);
                if (!full.Contains(key)) full.Add(key);
                break;
            case HardwareLayoutAction.Standard:
                wide.Remove(key); full.Remove(key);
                break;
            case HardwareLayoutAction.Earlier:
            case HardwareLayoutAction.Later:
                int other = index + (action == HardwareLayoutAction.Earlier ? -1 : 1);
                if (other < 0 || other >= visible.Count) return;
                int first = order.IndexOf(key), second = order.IndexOf(visible[other]);
                (order[first], order[second]) = (order[second], order[first]);
                break;
            case HardwareLayoutAction.Hide:
                if (visible.Count <= 1) return;
                hidden.Add(key);
                break;
            case HardwareLayoutAction.RestoreOne:
                hidden = RestoreHardwareCard(hidden, key).ToList();
                break;
            case HardwareLayoutAction.Restore:
                hidden.Clear();
                break;
            case HardwareLayoutAction.Reset:
                wide.Clear(); full.Clear(); hidden.Clear();
                order = HardwareCardKeys.ToList();
                break;
        }
        var previousWide = settings.HardwareWideCards;
        var previousFull = settings.HardwareFullWidthCards;
        var previousOrder = settings.HardwareCardOrder;
        var previousHidden = settings.HardwareHiddenCards;
        var previousCharts = settings.HardwareChartHeights;
        var theme = ThemeManager.CurrentPair.DisplayName;
        Dictionary<string, List<string>> Update(Dictionary<string, List<string>>? previous,
            Func<IEnumerable<string>?, IReadOnlyList<string>> normalize, List<string> values, bool remove)
        {
            var next = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var pair in ThemeCatalog.AllIncludingSkins)
                if (previous != null && previous.TryGetValue(pair.DisplayName, out var saved))
                    next[pair.DisplayName] = normalize(saved).ToList();
            if (remove) next.Remove(theme); else next[theme] = normalize(values).ToList();
            return next;
        }
        settings.HardwareWideCards = Update(previousWide, NormalizeWideCards, wide, wide.Count == 0);
        settings.HardwareFullWidthCards = Update(previousFull, NormalizeWideCards, full, full.Count == 0);
        settings.HardwareCardOrder = Update(previousOrder, NormalizeHardwareOrder, order, order.SequenceEqual(HardwareCardKeys));
        settings.HardwareHiddenCards = Update(previousHidden, NormalizeHardwareHidden, hidden, hidden.Count == 0);
        if (action == HardwareLayoutAction.Reset)
        {
            var nextCharts = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
            foreach (var pair in ThemeCatalog.AllIncludingSkins)
                if (pair.DisplayName != theme && previousCharts != null && previousCharts.TryGetValue(pair.DisplayName, out var saved))
                    nextCharts[pair.DisplayName] = NormalizeChartHeights(saved);
            settings.HardwareChartHeights = nextCharts;
        }
        if (!AppSettingsService.TrySave())
        {
            settings.HardwareChartHeights = previousCharts;
            settings.HardwareWideCards = previousWide;
            settings.HardwareFullWidthCards = previousFull;
            settings.HardwareCardOrder = previousOrder;
            settings.HardwareHiddenCards = previousHidden;
            StatusService.ReportKey("Adv_Failed");
            return;
        }
        RefreshHardwareLayout();
        if (action == HardwareLayoutAction.Hide) _button.Focus();
    }

    private void AddHardwareMenuItems(ItemsControl parent, string key, HardwareLayout layout, bool includeReset)
    {
        var visible = layout.Order.Where(item => !layout.Hidden.Contains(item)).ToList();
        int index = visible.IndexOf(key);
        void Add(string label, HardwareLayoutAction action, bool enabled)
        {
            var item = new MenuItem { Header = LanguageService.T(label), IsEnabled = enabled };
            item.Click += (_, _) => ChangeHardwareLayout(key, action);
            parent.Items.Add(item);
        }
        Add("Visual_CardWide", HardwareLayoutAction.Wide, index >= 0 && !layout.Wide.Contains(key));
        Add("Visual_CardFullWidth", HardwareLayoutAction.FullWidth, index >= 0 && !layout.FullWidth.Contains(key));
        Add("Visual_CardStandard", HardwareLayoutAction.Standard, index >= 0 && (layout.Wide.Contains(key) || layout.FullWidth.Contains(key)));
        if (_charts.ContainsKey(key))
        {
            var resetChart = new MenuItem { Header = LanguageService.T("Visual_ChartReset"), IsEnabled = SavedChartHeights().ContainsKey(key) };
            resetChart.Click += (_, _) => SaveChartHeight(key, null);
            parent.Items.Add(resetChart);
        }
        Add("Home_QuickEarlier", HardwareLayoutAction.Earlier, index > 0);
        Add("Home_QuickLater", HardwareLayoutAction.Later, index >= 0 && index < visible.Count - 1);
        Add("Home_QuickHide", HardwareLayoutAction.Hide, index >= 0 && visible.Count > 1);
        if (includeReset)
        {
            parent.Items.Add(new Separator());
            Add("Home_QuickRestore", HardwareLayoutAction.Restore, layout.Hidden.Count > 0);
            Add("Home_QuickResetLayout", HardwareLayoutAction.Reset,
                layout.Wide.Count > 0 || layout.FullWidth.Count > 0 || SavedChartHeights().Count > 0 || layout.Hidden.Count > 0 || !layout.Order.SequenceEqual(HardwareCardKeys));
        }
    }

    private static string HardwareCardTitle(string key) => LanguageService.T(key switch
    {
        "cpu" => "Sys_CpuTitle", "gpu" => "Sys_GpuTitle", "ram" => "Sys_RamTitle", _ => "Sys_DrivesTitle"
    });

    private void ConfigureHardwareCardMenus()
    {
        var cards = new[] { "CardCpu", "CardGpu", "CardRam", "CardDisk" }
            .Select(name => _grid.Children.OfType<FrameworkElement>().Single(card => card.Name == name)).ToArray();
        for (int i = 0; i < cards.Length; i++)
        {
            var card = cards[i];
            var key = HardwareCardKeys[i];
            card.Focusable = true;
            var menu = new ContextMenu();
            menu.Opened += (_, _) =>
            {
                menu.Items.Clear();
                AddHardwareMenuItems(menu, key, SavedHardwareLayout(), includeReset: true);
            };
            card.ContextMenu = menu;
            ConfigureChartResize(card, key);
            System.Windows.Automation.AutomationProperties.SetName(card, HardwareCardTitle(key));
        }
    }

    private void HardwareLayout_Click(object sender, RoutedEventArgs e)
    {
        var layout = SavedHardwareLayout();
        var menu = new ContextMenu { PlacementTarget = _button, Placement = PlacementMode.Bottom };
        foreach (var key in layout.Order.Where(item => !layout.Hidden.Contains(item)))
        {
            var submenu = new MenuItem { Header = HardwareCardTitle(key) };
            AddHardwareMenuItems(submenu, key, layout, includeReset: false);
            menu.Items.Add(submenu);
        }
        // Hidden cards remain discoverable by name in the same layout menu.
        // This is a separate action from resetting or restoring the full layout.
        foreach (var key in layout.Order.Where(layout.Hidden.Contains))
        {
            var submenu = new MenuItem { Header = HardwareCardTitle(key) };
            var restoreOne = new MenuItem { Header = LanguageService.T("Home_QuickRestore") };
            restoreOne.Click += (_, _) => ChangeHardwareLayout(key, HardwareLayoutAction.RestoreOne);
            submenu.Items.Add(restoreOne);
            menu.Items.Add(submenu);
        }
        menu.Items.Add(new Separator());
        var restore = new MenuItem { Header = LanguageService.T("Home_QuickRestore"), IsEnabled = layout.Hidden.Count > 0 };
        restore.Click += (_, _) => ChangeHardwareLayout("", HardwareLayoutAction.Restore);
        var reset = new MenuItem { Header = LanguageService.T("Home_QuickResetLayout"),
            IsEnabled = layout.Wide.Count > 0 || layout.FullWidth.Count > 0 || SavedChartHeights().Count > 0 || layout.Hidden.Count > 0 || !layout.Order.SequenceEqual(HardwareCardKeys) };
        reset.Click += (_, _) => ChangeHardwareLayout("", HardwareLayoutAction.Reset);
        menu.Items.Add(restore); menu.Items.Add(reset);
        _button.ContextMenu = menu;
        menu.IsOpen = true;
    }

}
