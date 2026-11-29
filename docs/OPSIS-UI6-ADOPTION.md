# Opsis.UI 6 integration (WPF)

The merged `Themes/OpsisUI6Midnight.xaml` has **only uniquely keyed** resources, such as `OpsisCardStyle`, `OpsisDataGridStyle`, `OpsisNoticeStyle`, and `OpsisPrimaryButtonStyle`. Existing `CardStyle`, `TextBrush`, `CardBgBrush`, ThemeManager and 21 themes are **not modified**.

To opt a new GearWin view in, use `Style="{StaticResource OpsisCardStyle}"` for a Border. The default GearWin UI stays as-is. Do not replace existing implicit styles, DataGrid templates or theme dictionaries until a screen-by-screen visual and keyboard test succeeds.

For themes other than Midnight, copy the matching `design/wpf/opsis-ui6-<theme>.xaml` from `gs-applabs/Opsis.UI` and select it only when the view opts into an Opsis.UI theme. All files must be synchronized from the single upstream exporter.


## FINAL GIGA PASS 16
The generated dictionary remains unchanged; OpsisThemeBridge applies active GearWin palette values at application resource scope, using existing ThemeManager and SkinCatalog. RecoveryCards uses the existing OpsisCardStyle for its three cards and a scoped primary button derived from the established GearWin template, retaining the existing button sizing and keyboard behavior. Classic skin radius remains zero; light/dark palette follows the active selection. No global replacement of GearWin implicit styles. The contrast helper chooses black or white for the accent background; actual hover, disabled, focus, contrast and DPI behavior still requires visual/keyboard tests. Upstream synchronization of additional OpsisUI6 resource sets remains open; this is a GearWin runtime adapter, not a claim of full upstream integration.
