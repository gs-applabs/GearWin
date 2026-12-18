using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;

namespace OptimizerWpf;

// Contract extracted from exact public Unified 0.7.0 producer 86e34e326175d818b8e9de756c2bc2a84fe741b6.
// The local historical dictionary intentionally has only the common palette.
internal static class OpsisResourceContract
{
    internal sealed record Entry(string Key, Type Type, Type? StyleTarget = null);

    private static readonly Entry[] CommonPalette =
    {
        new("OpsisBackgroundColor", typeof(Color)),
        new("OpsisBackgroundBrush", typeof(SolidColorBrush)),
        new("OpsisSurfaceColor", typeof(Color)),
        new("OpsisSurfaceBrush", typeof(SolidColorBrush)),
        new("OpsisBorderColor", typeof(Color)),
        new("OpsisBorderBrush", typeof(SolidColorBrush)),
        new("OpsisTextColor", typeof(Color)),
        new("OpsisTextBrush", typeof(SolidColorBrush)),
        new("OpsisTextMutedColor", typeof(Color)),
        new("OpsisTextMutedBrush", typeof(SolidColorBrush)),
        new("OpsisAccentColor", typeof(Color)),
        new("OpsisAccentBrush", typeof(SolidColorBrush)),
        new("OpsisCardRadius", typeof(CornerRadius)),
        new("OpsisCardPadding", typeof(Thickness)),
        new("OpsisCardStyle", typeof(Style), typeof(Border)),
        new("OpsisTileStyle", typeof(Style), typeof(Border)),
        new("OpsisPrimaryButtonStyle", typeof(Style), typeof(Button)),
        new("OpsisDataGridStyle", typeof(Style), typeof(DataGrid)),
        new("OpsisNoticeStyle", typeof(Style), typeof(Border)),
    };

    private static readonly Entry[] SharedPaletteExtras =
    {
        new("OpsisOnAccentBrush", typeof(SolidColorBrush)),
        new("OpsisReadableMutedBrush", typeof(SolidColorBrush)),
        new("OpsisFocusBrush", typeof(SolidColorBrush)),
    };

    private static readonly Entry[] SharedControls =
    {
        new("OpsisWpfKeyboardFocus", typeof(Style), typeof(Control)),
        new("OpsisWpfButton", typeof(Style), typeof(Button)),
        new("OpsisWpfPrimaryButton", typeof(Style), typeof(Button)),
        new("OpsisWpfNavigationButton", typeof(Style), typeof(Button)),
        new("OpsisWpfTextBox", typeof(Style), typeof(TextBox)),
        new("OpsisWpfCheckBox", typeof(Style), typeof(CheckBox)),
        new("OpsisWpfRadioButton", typeof(Style), typeof(RadioButton)),
        new("OpsisWpfToggle", typeof(Style), typeof(ToggleButton)),
        new("OpsisWpfComboItem", typeof(Style), typeof(ComboBoxItem)),
        new("OpsisWpfComboBox", typeof(Style), typeof(ComboBox)),
        new("OpsisWpfListItem", typeof(Style), typeof(ListBoxItem)),
        new("OpsisWpfListBox", typeof(Style), typeof(ListBox)),
        new("OpsisWpfTabItem", typeof(Style), typeof(TabItem)),
        new("OpsisWpfTabControl", typeof(Style), typeof(TabControl)),
        new("OpsisWpfMenu", typeof(Style), typeof(Menu)),
        new("OpsisWpfSlider", typeof(Style), typeof(Slider)),
        new("OpsisWpfProgressBar", typeof(Style), typeof(ProgressBar)),
        new("OpsisWpfScrollBar", typeof(Style), typeof(ScrollBar)),
        new("OpsisWpfScrollViewer", typeof(Style), typeof(ScrollViewer)),
        new("OpsisWpfToolTip", typeof(Style), typeof(ToolTip)),
        new("OpsisWpfContextMenu", typeof(Style), typeof(ContextMenu)),
        new("OpsisWpfMenuItem", typeof(Style), typeof(MenuItem)),
        new("OpsisWpfPasswordBox", typeof(Style), typeof(PasswordBox)),
        new("OpsisWpfRichTextBox", typeof(Style), typeof(RichTextBox)),
        new("OpsisWpfDataGrid", typeof(Style), typeof(DataGrid)),
        new("OpsisWpfDataGridColumnHeader", typeof(Style), typeof(DataGridColumnHeader)),
        new("OpsisWpfTreeView", typeof(Style), typeof(TreeView)),
        new("OpsisWpfExpander", typeof(Style), typeof(Expander)),
        new("OpsisWpfGroupBox", typeof(Style), typeof(GroupBox)),
        new("OpsisWpfSeparator", typeof(Style), typeof(Separator)),
        new("OpsisWpfDialog", typeof(Style), typeof(Window)),
        new("OpsisWpfLabel", typeof(Style), typeof(Label)),
        new("OpsisWpfStatusBar", typeof(Style), typeof(StatusBar)),
        new("OpsisWpfTextBlock", typeof(Style), typeof(TextBlock)),
        new("OpsisWpfMutedText", typeof(Style), typeof(TextBlock)),
        new("OpsisWpfDatePicker", typeof(Style), typeof(DatePicker)),
        new("OpsisWpfHyperlink", typeof(Style), typeof(Hyperlink)),
    };

    internal static IEnumerable<Entry> RequiredPalette(bool shared)
    {
        foreach (var entry in CommonPalette) yield return entry;
        if (shared)
            foreach (var entry in SharedPaletteExtras) yield return entry;
    }

    internal static IEnumerable<Entry> RequiredControls()
    {
        foreach (var entry in SharedControls) yield return entry;
    }

    internal static void Validate(ResourceDictionary resources, IEnumerable<Entry> contract)
    {
        foreach (var entry in contract)
        {
            if (!resources.Contains(entry.Key) || !Matches(entry, resources[entry.Key]))
                throw new InvalidOperationException("Missing or incompatible OPSIS.UI resource: " + entry.Key);
        }
    }

    internal static bool Matches(Entry entry, object? value) =>
        value != null && entry.Type.IsInstanceOfType(value) &&
        (entry.StyleTarget == null || value is Style style && style.TargetType == entry.StyleTarget);
}
