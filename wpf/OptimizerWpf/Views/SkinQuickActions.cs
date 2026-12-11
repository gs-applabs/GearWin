using System;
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

    public SkinQuickActions()
    {
        Visibility = Visibility.Collapsed;
        SetResourceReference(StyleProperty, "CardStyle");
        var panel = new StackPanel();
        var title = new TextBlock { Margin = new Thickness(4, 0, 4, 8), TextWrapping = TextWrapping.Wrap };
        title.SetResourceReference(StyleProperty, "CardTitleStyle");
        title.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("[Sub_Tools]") { Source = LanguageService.Instance });
        panel.Children.Add(title);
        panel.Children.Add(_actions);
        Child = panel;
        Loaded += (_, _) => Refresh();
        SizeChanged += (_, e) => { if (e.WidthChanged) UpdateColumns(e.NewSize.Width); };
    }

    internal int ActionCount => _actions.Children.Count;
    internal int Columns => _actions.Columns;
    internal static int ColumnsFor(double width, string? theme = null)
    {
        if (width < 360) return 1;
        if (theme == "Office Ribbon" && width >= 1120) return 6;
        if (theme is "Windows Classic" or "Windows 11 Settings") return 2;
        return width < 680 ? 2 : 3;
    }

    private void UpdateColumns(double width)
    {
        int columns = ColumnsFor(width, _theme);
        if (_actions.Columns != columns) _actions.Columns = columns;
    }

    internal void Refresh()
    {
        var theme = ThemeManager.CurrentSkin?.ThemeName;
        var language = LanguageService.Current;
        if (_theme == theme && _language == language) return;
        _theme = theme;
        _language = language;
        var actions = SkinCatalog.QuickActions(theme);
        _actions.Children.Clear();
        Visibility = actions.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (actions.Count == 0) return;
        foreach (var action in actions)
        {
            var label = LanguageService.T(action.TitleKey);
            bool horizontal = theme is "Windows Classic" or "Windows 11 Settings";
            var button = new Button
            {
                Tag = action.Route, Margin = new Thickness(4),
                MinHeight = 42, HorizontalContentAlignment = horizontal ? HorizontalAlignment.Stretch : HorizontalAlignment.Center,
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
                stack.Children.Add(detail);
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
            _actions.Children.Add(button);
        }
        UpdateColumns(ActualWidth);
    }
}
