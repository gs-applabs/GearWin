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
        int columns = Math.Min(HardwareColumnsFor(width), HardwareCardKeys.Length - excluded.Count);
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
        if (!AppSettingsService.TrySave())
        {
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
        Add("Home_QuickEarlier", HardwareLayoutAction.Earlier, index > 0);
        Add("Home_QuickLater", HardwareLayoutAction.Later, index >= 0 && index < visible.Count - 1);
        Add("Home_QuickHide", HardwareLayoutAction.Hide, index >= 0 && visible.Count > 1);
        if (includeReset)
        {
            parent.Items.Add(new Separator());
            Add("Home_QuickRestore", HardwareLayoutAction.Restore, layout.Hidden.Count > 0);
            Add("Home_QuickResetLayout", HardwareLayoutAction.Reset,
                layout.Wide.Count > 0 || layout.FullWidth.Count > 0 || layout.Hidden.Count > 0 || !layout.Order.SequenceEqual(HardwareCardKeys));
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
            IsEnabled = layout.Wide.Count > 0 || layout.FullWidth.Count > 0 || layout.Hidden.Count > 0 || !layout.Order.SequenceEqual(HardwareCardKeys) };
        reset.Click += (_, _) => ChangeHardwareLayout("", HardwareLayoutAction.Reset);
        menu.Items.Add(restore); menu.Items.Add(reset);
        _button.ContextMenu = menu;
        menu.IsOpen = true;
    }

}
