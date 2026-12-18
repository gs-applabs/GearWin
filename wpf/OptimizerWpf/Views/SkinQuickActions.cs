using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views;

// Shared, skin-specific shortcut presentation. No background work or static
// event subscription. MainWindow's existing theme/language lifecycle owns refresh.
public sealed class SkinQuickActions : Border
{
    private readonly UniformGrid _actions = new() { Columns = 3 };
    private string? _theme;
    private string? _language;
    private string _orderSignature = "";
    private bool _compact;
    private readonly CheckBox _density = new() { Margin = new Thickness(4, 0, 4, 8) };
    private bool _refreshing;

    public SkinQuickActions()
    {
        Visibility = Visibility.Collapsed;
        SetResourceReference(StyleProperty, "CardStyle");
        var panel = new StackPanel();
        var title = new TextBlock { Margin = new Thickness(4, 0, 4, 8), TextWrapping = TextWrapping.Wrap };
        title.SetResourceReference(StyleProperty, "CardTitleStyle");
        title.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("[Sub_Tools]") { Source = LanguageService.Instance });
        panel.Children.Add(title);
        _density.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        _density.SetBinding(ContentControl.ContentProperty, new System.Windows.Data.Binding("[Home_QuickCompact]") { Source = LanguageService.Instance });
        _density.Click += (_, _) => { if (!_refreshing && _theme != null) SetCompact(_theme, _density.IsChecked == true); };
        panel.Children.Add(_density);
        panel.Children.Add(_actions);
        Child = panel;
        Loaded += (_, _) => Refresh();
        SizeChanged += (_, e) => { if (e.WidthChanged) UpdateColumns(e.NewSize.Width); };
    }

    internal int ActionCount => _actions.Children.Count;
    internal int Columns => _actions.Columns;
    internal static int ColumnsFor(double width, string? theme = null)
    {
        if (!double.IsFinite(width) || width < 360) return 1;
        if (theme == "Office Ribbon" && width >= 1120) return 6;
        if (theme is "Windows Classic" or "Windows 11 Settings") return 2;
        return width < 680 ? 2 : 3;
    }

    internal static int ColumnsForDensity(double width, string? theme, bool compact)
    {
        int columns = ColumnsFor(width, theme);
        return compact && double.IsFinite(width) && width >= 480 ? Math.Min(6, Math.Max(columns, (int)(Math.Min(width, 1050) / 175))) : columns;
    }

    private void UpdateColumns(double width)
    {
        int columns = ColumnsForDensity(width, _theme, _compact);
        if (_actions.Columns != columns) _actions.Columns = columns;
    }

    internal static IReadOnlyList<SkinQuickAction> OrderedActions(string? theme, IEnumerable<string>? saved)
    {
        var defaults = SkinCatalog.QuickActions(theme);
        var known = defaults.ToDictionary(a => a.Route, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<SkinQuickAction>();
        foreach (var route in saved?.Take(32) ?? Array.Empty<string>())
            if (route != null && known.TryGetValue(route, out var item) && seen.Add(route))
                result.Add(item);
        foreach (var item in defaults)
            if (seen.Add(item.Route)) result.Add(item);
        return result;
    }

    internal static IReadOnlyList<string> NormalizeHidden(string theme, IEnumerable<string>? routes)
    {
        var known = SkinCatalog.QuickActions(theme).Select(a => a.Route).ToArray();
        return (routes ?? Array.Empty<string>()).Take(32).Where(r => known.Contains(r, StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal).Take(Math.Max(0, known.Length - 1)).ToArray();
    }

    private void ChangeVisibility(string theme, string route, bool restore)
    {
        var settings = AppSettingsService.Current;
        var previous = settings.SkinQuickActionHidden;
        var next = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var skin in SkinCatalog.All)
            if (previous != null && previous.TryGetValue(skin.ThemeName, out var saved))
                next[skin.ThemeName] = NormalizeHidden(skin.ThemeName, saved).ToList();
        if (restore) next.Remove(theme);
        else
        {
            next.TryGetValue(theme, out var saved);
            next[theme] = NormalizeHidden(theme, (saved ?? new List<string>()).Append(route)).ToList();
        }
        settings.SkinQuickActionHidden = next;
        if (!AppSettingsService.TrySave())
        {
            settings.SkinQuickActionHidden = previous;
            StatusService.ReportKey("Adv_Failed");
            return;
        }
        Refresh();
        _actions.Children.OfType<Button>().FirstOrDefault()?.Focus();
    }

    private void ChangeOrder(string theme, string route, int direction, bool reset)
    {
        var settings = AppSettingsService.Current;
        var previous = settings.SkinQuickActionOrder;
        var next = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var skin in SkinCatalog.All)
            if (previous != null && previous.TryGetValue(skin.ThemeName, out var existing))
                next[skin.ThemeName] = OrderedActions(skin.ThemeName, existing).Select(a => a.Route).ToList();
        if (reset) next.Remove(theme);
        else
        {
            next.TryGetValue(theme, out var saved);
            var order = OrderedActions(theme, saved).Select(a => a.Route).ToList();
            List<string>? hidden = null;
            settings.SkinQuickActionHidden?.TryGetValue(theme, out hidden);
            var visible = order.Where(r => !NormalizeHidden(theme, hidden).Contains(r)).ToList();
            var index = visible.IndexOf(route);
            if (index < 0 || index + direction < 0 || index + direction >= visible.Count) return;
            var first = order.IndexOf(route);
            var second = order.IndexOf(visible[index + direction]);
            (order[first], order[second]) = (order[second], order[first]);
            next[theme] = order;
        }
        settings.SkinQuickActionOrder = next;
        if (!AppSettingsService.TrySave())
        {
            settings.SkinQuickActionOrder = previous;
            StatusService.ReportKey("Adv_Failed");
            return;
        }
        Refresh();
        foreach (var button in _actions.Children.OfType<Button>())
            if (Equals(button.Tag, route)) { button.Focus(); break; }
    }

    private void ResetLayout(string theme)
    {
        var settings = AppSettingsService.Current;
        var oldOrder = settings.SkinQuickActionOrder;
        var oldHidden = settings.SkinQuickActionHidden;
        var oldCompact = settings.SkinQuickActionCompact;
        settings.SkinQuickActionOrder = (oldOrder ?? new()).Where(p => p.Key != theme).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        settings.SkinQuickActionHidden = (oldHidden ?? new()).Where(p => p.Key != theme).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        settings.SkinQuickActionCompact = (oldCompact ?? new()).Where(p => p.Key != theme).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        if (!AppSettingsService.TrySave())
        {
            settings.SkinQuickActionOrder = oldOrder;
            settings.SkinQuickActionHidden = oldHidden;
            settings.SkinQuickActionCompact = oldCompact;
            StatusService.ReportKey("Adv_Failed");
            return;
        }
        Refresh();
        _density.Focus();
    }

    private void SetCompact(string theme, bool compact)
    {
        var settings = AppSettingsService.Current;
        var previous = settings.SkinQuickActionCompact;
        var next = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var skin in SkinCatalog.All)
            if (previous != null && previous.TryGetValue(skin.ThemeName, out var saved) && saved) next[skin.ThemeName] = true;
        if (compact) next[theme] = true; else next.Remove(theme);
        settings.SkinQuickActionCompact = next;
        if (!AppSettingsService.TrySave())
        {
            settings.SkinQuickActionCompact = previous;
            _density.IsChecked = _compact;
            StatusService.ReportKey("Adv_Failed");
            return;
        }
        Refresh();
    }

    internal void Refresh()
    {
        var theme = ThemeManager.CurrentSkin?.ThemeName;
        var language = LanguageService.Current;
        List<string>? saved = null;
        if (theme != null) AppSettingsService.Current.SkinQuickActionOrder?.TryGetValue(theme, out saved);
        List<string>? hidden = null;
        if (theme != null) AppSettingsService.Current.SkinQuickActionHidden?.TryGetValue(theme, out hidden);
        var excluded = theme == null ? Array.Empty<string>() : NormalizeHidden(theme, hidden);
        var actions = OrderedActions(theme, saved).Where(a => !excluded.Contains(a.Route)).ToList();
        bool compact = theme != null && AppSettingsService.Current.SkinQuickActionCompact is { } density && density.TryGetValue(theme, out var value) && value;
        var signature = string.Join("|", actions.Select(a => a.Route)) + (compact ? "|compact" : "|normal");
        if (_theme == theme && _language == language && _orderSignature == signature) return;
        _theme = theme;
        _language = language;
        _orderSignature = signature;
        _compact = compact;
        _refreshing = true;
        try { _density.IsChecked = compact; } finally { _refreshing = false; }
        _actions.Children.Clear();
        Visibility = actions.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (actions.Count == 0) return;
        foreach (var action in actions)
        {
            var label = LanguageService.T(action.TitleKey);
            bool horizontal = compact || theme is "Windows Classic" or "Windows 11 Settings";
            var button = new Button
            {
                Tag = action.Route, Margin = new Thickness(4),
                MinHeight = compact ? 34 : 42, HorizontalContentAlignment = horizontal ? HorizontalAlignment.Stretch : HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            button.SetResourceReference(StyleProperty, "FlatButtonStyle");
            button.SetResourceReference(PaddingProperty, "GearWinButtonPadding");
            var text = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
            // Inherit the button foreground, including hover/focus contrast.
            var stack = new StackPanel();
            var icon = new HeaderGlyphIcon { Kind = SkinCatalog.ActionGlyph(action.Route, action.TitleKey),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 5), IsHitTestVisible = false };
            icon.SetResourceReference(WidthProperty, "GearWinQuickGlyphSize");
            icon.SetResourceReference(HeightProperty, "GearWinQuickGlyphSize");
            if (!horizontal) stack.Children.Add(icon);
            stack.Children.Add(text);
            if (action.DetailKey != null)
            {
                var detail = new TextBlock { Text = LanguageService.T(action.DetailKey), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
                // Inherit the active button surface foreground.
                if (!compact) stack.Children.Add(detail);
                button.ToolTip = detail.Text;
            }
            if (horizontal)
            {
                var layout = new DockPanel { LastChildFill = true };
                icon.VerticalAlignment = VerticalAlignment.Center;
                icon.Margin = new Thickness(0, 0, 10, 0);
                DockPanel.SetDock(icon, Dock.Left);
                layout.Children.Add(icon);
                layout.Children.Add(stack);
                button.Content = layout;
            }
            else button.Content = stack;
            AutomationProperties.SetName(button, label);
            button.Click += (_, _) => (Window.GetWindow(button) as MainWindow)?.SelectTab(action.Route);
            if (theme != null)
            {
                var menu = new ContextMenu();
                var index = actions.ToList().IndexOf(action);
                void AddMenu(string key, int delta, bool enabled, bool reset = false)
                {
                    var item = new MenuItem { Header = LanguageService.T(key), IsEnabled = enabled };
                    item.Click += (_, _) => ChangeOrder(theme, action.Route, delta, reset);
                    menu.Items.Add(item);
                }
                AddMenu("Home_QuickEarlier", -1, index > 0);
                AddMenu("Home_QuickLater", 1, index + 1 < actions.Count);
                var resetLayout = new MenuItem { Header = LanguageService.T("Home_QuickResetLayout") };
                resetLayout.Click += (_, _) => ResetLayout(theme);
                menu.Items.Add(resetLayout);
                var hide = new MenuItem { Header = LanguageService.T("Home_QuickHide"), IsEnabled = actions.Count > 1 };
                hide.Click += (_, _) => ChangeVisibility(theme, action.Route, false);
                menu.Items.Add(hide);
                var restore = new MenuItem { Header = LanguageService.T("Home_QuickRestore"), IsEnabled = excluded.Count > 0 };
                restore.Click += (_, _) => ChangeVisibility(theme, action.Route, true);
                menu.Items.Add(restore);
                button.ContextMenu = menu;
            }
            _actions.Children.Add(button);
        }
        UpdateColumns(ActualWidth);
    }
}
