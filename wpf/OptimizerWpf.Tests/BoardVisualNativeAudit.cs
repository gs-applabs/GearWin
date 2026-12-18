using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests;

// Reuse the existing native sweep's STA, application, window owner and dispatcher.
// This fixture performs no real maintenance, hardware mutation or extra polling.
internal static class BoardVisualNativeAudit
{
    internal static void Run(Window owner, string output, List<string> failures, Action<int> pump)
    {
        var oldPair = ThemeManager.CurrentPair;
        var oldDark = ThemeManager.IsDarkMode;
        var oldForced = Environment.GetEnvironmentVariable("GEARWIN_FORCE_TIER");
        var oldDowngrade = (int)PerformanceProfileService.ConfiguredTier - (int)PerformanceProfileService.EffectiveTier;
        var board = new BoardScanVisual { Height = 300, FlowDirection = FlowDirection.LeftToRight };
        var plain = new Button { Content = "Refresh", Margin = new Thickness(4) };
        plain.SetResourceReference(FrameworkElement.StyleProperty, "FlatButtonStyle");
        HeaderGlyphIcon.SetActionKind(plain, GlyphKind.Refresh);
        var accent = new Button { Content = "Scan", Margin = new Thickness(4) };
        accent.SetResourceReference(FrameworkElement.StyleProperty, "AccentButtonStyle");
        HeaderGlyphIcon.SetActionKind(accent, GlyphKind.Scan);
        var danger = new Button { Content = "Reset", Margin = new Thickness(4) };
        danger.SetResourceReference(FrameworkElement.StyleProperty, "DangerButtonStyle");
        HeaderGlyphIcon.SetActionKind(danger, GlyphKind.Trash);
        // R4 dropdown contract: real controls on the existing disposable native host.
        var dropdown = new ComboBox { Margin = new Thickness(4), MaxDropDownHeight = 120 };
        dropdown.Items.Add("First choice");
        dropdown.Items.Add("Second choice");
        dropdown.SelectedIndex = 0;
        var editable = new ComboBox { IsEditable = true, Margin = new Thickness(4), Text = "Editable value" };
        var panel = new StackPanel();
        panel.Children.Add(board);
        panel.Children.Add(plain);
        panel.Children.Add(accent);
        panel.Children.Add(danger);
        panel.Children.Add(dropdown);
        panel.Children.Add(editable);
        var inset = new Border { Padding = new Thickness(8), Margin = new Thickness(4) };
        inset.SetResourceReference(FrameworkElement.StyleProperty, "GearWinInsetPanelStyle");
        var sample = new DockPanel();
        var glyphFrame = new Border { Child = new HeaderGlyphIcon { Kind = GlyphKind.Scan, Width = 16, Height = 16 } };
        glyphFrame.SetResourceReference(FrameworkElement.StyleProperty, "GearWinSectionGlyphStyle");
        DockPanel.SetDock(glyphFrame, Dock.Left);
        sample.Children.Add(glyphFrame);
        var meter = new ProgressBar { Height = 8, Minimum = 0, Maximum = 100, Value = 65,
            VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true };
        meter.SetResourceReference(Control.ForegroundProperty, "AccentBrush");
        meter.SetResourceReference(Control.BackgroundProperty, "CardBorderBrush");
        System.Windows.Automation.AutomationProperties.SetName(meter, "Visual sample progress");
        sample.Children.Add(meter);
        inset.Child = sample;
        panel.Children.Add(inset);
        var host = new Window
        {
            Owner = owner, Width = 620, Height = 620, Content = panel,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        host.SetResourceReference(Control.BackgroundProperty, "MainBgBrush");
        int palettes = 0, rasterCaptures = 0;
        try
        {
            Environment.SetEnvironmentVariable("GEARWIN_FORCE_TIER", "high");
            PerformanceProfileService.Reevaluate();
            PerformanceProfileService.SetDowngrade(0);
            host.Show();
            pump(100);
            VerifyGlyphPulseLifecycle((HeaderGlyphIcon)glyphFrame.Child, failures, pump);
            VerifyProgressMotionLifecycle(meter, failures, pump);
            VerifySharedTransitionLifecycle(failures, pump);
            VerifyHardwareCardReflow(failures);
            VerifyHealthHeaderReflow(failures);
            if (!SystemParameters.HighContrast && (!board.HasDrawing || !board.HasDecodedPhoto))
                failures.Add("MOBO: mandatory photo did not render in High profile");
            board.SetActive(BoardScanRegion.Gpu);
            foreach (var pair in ThemeCatalog.AllIncludingSkins)
            {
                ThemeManager.PreviewTheme(pair);
                for (int palette = 0; palette < 2; palette++)
                {
                    if (palette == 1) ThemeManager.ToggleLightDark();
                    host.FlowDirection = palette == 0 ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
                    host.Width = palette == 0 ? 620 : 430;
                    pump(35);
                    host.UpdateLayout();
                    palettes++;
                    if (glyphFrame.ActualWidth != 30 || glyphFrame.ActualHeight != 30 || glyphFrame.IsHitTestVisible ||
                        !Equals(glyphFrame.CornerRadius, glyphFrame.FindResource("AppCornerRadius")) ||
                        !Equals(inset.CornerRadius, inset.FindResource("AppCornerRadius")) ||
                        !Equals(meter.Background, meter.FindResource("CardBorderBrush")) ||
                        !Equals(meter.Foreground, meter.FindResource("AccentBrush")) || meter.ActualWidth <= 0)
                        failures.Add($"Shared visual surfaces {pair.DisplayName}/{ThemeManager.IsDarkMode}: resource or layout mismatch");
                    if (palettes <= 2)
                        SaveScaled(inset, Path.Combine(output, $"visual-closure-surface-{palettes}.png"), 96);
                    foreach (var button in new[] { plain, accent, danger })
                    {
                        var glyphs = Descendants(button).OfType<HeaderGlyphIcon>().ToArray();
                        var glyph = glyphs.Length == 1 ? glyphs[0] : null;
                        var label = button.Content as string;
                        if (glyph == null || glyph.ActualWidth <= 0 ||
                            glyph.Kind != HeaderGlyphIcon.GetActionKind(button) ||
                            !Equals(glyph.Foreground, button.Foreground))
                            failures.Add($"MOBO/action glyph {pair.DisplayName}/{ThemeManager.IsDarkMode}: count={glyphs.Length}, width={glyph?.ActualWidth}, kind={glyph?.Kind}, expected={HeaderGlyphIcon.GetActionKind(button)}, foreground={glyph?.Foreground}, button={button.Foreground}");
                        if (new ButtonAutomationPeer(button).GetName() != label || !button.Focusable)
                            failures.Add($"MOBO/action glyph {pair.DisplayName}: accessible label/focus lost");
                        if (button.ActualWidth + 0.1 < button.MinWidth)
                            failures.Add($"MOBO/action glyph {pair.DisplayName}: compact label width");
                    }
                    if (danger.Foreground is not SolidColorBrush dangerFg ||
                        danger.Background is not SolidColorBrush dangerBg ||
                        OpsisThemeBridge.ContrastRatio(dangerFg.Color, dangerBg.Color) < 4.5)
                        failures.Add($"Danger action {pair.DisplayName}/{ThemeManager.IsDarkMode}: text contrast below 4.5:1");
                    dropdown.ApplyTemplate();
                    editable.ApplyTemplate();
                    var context = $"{pair.DisplayName}/{ThemeManager.IsDarkMode}";
                    if (dropdown.Template.FindName("PART_Popup", dropdown) is not System.Windows.Controls.Primitives.Popup popup ||
                        dropdown.Template.FindName("FocusRing", dropdown) is not Border ring)
                        failures.Add($"Dropdown {context}: required template parts missing");
                    else
                    {
                        if (dropdown.Foreground is not SolidColorBrush fg ||
                            dropdown.Background is not SolidColorBrush bg ||
                            OpsisThemeBridge.ContrastRatio(fg.Color, bg.Color) < 4.5)
                            failures.Add($"Dropdown {context}: closed text contrast below 4.5:1");
                        try
                        {
                            dropdown.IsDropDownOpen = true;
                            pump(30);
                            if (!popup.IsOpen || ring.Visibility != Visibility.Visible)
                                failures.Add($"Dropdown {context}: popup or open focus ring missing");
                        }
                        finally { dropdown.IsDropDownOpen = false; pump(20); }
                    }
                    if (editable.Template.FindName("PART_EditableTextBox", editable) is not TextBox editor ||
                        editor.Text != "Editable value")
                        failures.Add($"Dropdown {context}: native editable text host missing");
                    if (!SystemParameters.HighContrast && (!board.HasDrawing || !board.HasDecodedPhoto))
                        failures.Add($"MOBO photo {pair.DisplayName}/{ThemeManager.IsDarkMode}: no photo");
                }
            }

            // Existing OS DPI is measured; off-screen 144/192 DPI outputs are
            // raster checks, not a claim of per-monitor DPI-change certification.
            var dpi = VisualTreeHelper.GetDpi(host);
            Console.WriteLine($"MOBO native monitor DPI={dpi.PixelsPerInchX:F0}x{dpi.PixelsPerInchY:F0}");
            foreach (var region in new[] { BoardScanRegion.Network, BoardScanRegion.Storage, BoardScanRegion.Memory, BoardScanRegion.Cpu, BoardScanRegion.Gpu })
            {
                board.SetActive(region);
                pump(20);
                foreach (var targetDpi in new[] { 96.0, 144.0, 192.0 })
                {
                    SaveScaled(board, Path.Combine(output, $"mobo-{region}-{targetDpi:F0}.png"), targetDpi);
                    rasterCaptures++;
                }
            }
            board.SetActive(BoardScanRegion.None);
            Environment.SetEnvironmentVariable("GEARWIN_FORCE_TIER", "low");
            PerformanceProfileService.Reevaluate();
            pump(100);
            if (board.HasDecodedPhoto || (!SystemParameters.HighContrast && !board.HasDrawing))
                failures.Add("MOBO Low profile: decoded image retained or vector fallback missing");
            Environment.SetEnvironmentVariable("GEARWIN_FORCE_TIER", "high");
            PerformanceProfileService.Reevaluate();
            PerformanceProfileService.SetDowngrade(0);
            pump(100);
            if (!SystemParameters.HighContrast && !board.HasDecodedPhoto)
                failures.Add("MOBO High profile: photo did not return");

            host.WindowState = WindowState.Minimized;
            pump(80);
            if (board.HasDrawing || board.HasDecodedPhoto || board.HasActiveSubscriptions || board.HasPendingRefresh)
                failures.Add("MOBO minimized window retained resources");
            host.WindowState = WindowState.Normal;
            pump(80);
            if (!board.HasActiveSubscriptions || (!SystemParameters.HighContrast && !board.HasDecodedPhoto))
                failures.Add("MOBO restored window did not redraw");

            using var process = Process.GetCurrentProcess();
            process.Refresh();
            var beforeCpu = process.TotalProcessorTime;
            var beforeBytes = process.PrivateMemorySize64;
            var beforeHandles = process.HandleCount;
            var beforeDecodes = BoardScanVisual.DecodeCount;
            var stopwatch = Stopwatch.StartNew();
            for (int cycle = 0; cycle < 12; cycle++)
            {
                board.Visibility = Visibility.Collapsed;
                pump(20);
                if (board.HasDrawing || board.HasDecodedPhoto || board.HasActiveSubscriptions || board.HasPendingRefresh)
                    failures.Add($"MOBO hidden lifecycle: retained resources at cycle {cycle}");
                board.Visibility = Visibility.Visible;
                pump(20);
                if (!board.HasActiveSubscriptions || (!SystemParameters.HighContrast && !board.HasDecodedPhoto))
                    failures.Add($"MOBO visible lifecycle: missing artwork at cycle {cycle}");
            }
            board.Visibility = Visibility.Collapsed;
            PerformanceProfileService.Reevaluate();
            pump(100);
            if (board.HasDrawing || board.HasDecodedPhoto || board.HasActiveSubscriptions || board.HasPendingRefresh)
                failures.Add("MOBO hidden policy refresh retained work");
            process.Refresh();
            Console.WriteLine($"MOBO process diagnostic (not isolated CPU/GPU/memory budget): cycles=12 elapsedMs={stopwatch.ElapsedMilliseconds}, cpuMs={(process.TotalProcessorTime - beforeCpu).TotalMilliseconds:F0}, privateBytesDelta={process.PrivateMemorySize64 - beforeBytes}, handlesDelta={process.HandleCount - beforeHandles}, newDecodesDuringCycles={BoardScanVisual.DecodeCount - beforeDecodes}, totalProcessDecodes={BoardScanVisual.DecodeCount}");
            panel.Children.Remove(board);
            pump(50);
            if (board.HasDrawing || board.HasDecodedPhoto || board.HasActiveSubscriptions || board.HasPendingRefresh)
                failures.Add("MOBO unloaded lifecycle retained resources");
            if (palettes != ThemeCatalog.AllIncludingSkins.Count * 2 || rasterCaptures != 15)
                failures.Add($"MOBO native matrix incomplete: palettes={palettes}, captures={rasterCaptures}");
            Console.WriteLine($"MOBO native palettes={palettes}, scaled raster captures={rasterCaptures}, highContrast={SystemParameters.HighContrast}");
        }
        finally
        {
            host.Close();
            Environment.SetEnvironmentVariable("GEARWIN_FORCE_TIER", oldForced);
            PerformanceProfileService.Reevaluate();
            PerformanceProfileService.SetDowngrade(oldDowngrade);
            ThemeManager.PreviewTheme(oldPair);
            if (ThemeManager.IsDarkMode != oldDark) ThemeManager.ToggleLightDark();
            owner.Activate();
        }
    }

    private static void VerifyHealthHeaderReflow(List<string> failures)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var label = new TextBlock { Text = new string('W', 48), TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var first = new Button { Content = "Export", Width = 150 };
        var second = new Button { Content = "Optimize", Width = 150 };
        actions.Children.Add(first);
        actions.Children.Add(second);
        grid.Children.Add(actions);
        foreach (var (width, compact) in new[] { (1100d, false), (650d, true), (1100d, false) })
        {
            HealthCheckWindow.ReflowHeader(actions, width);
            grid.Measure(new Size(width, double.PositiveInfinity));
            grid.Arrange(new Rect(0, 0, width, grid.DesiredSize.Height));
            grid.UpdateLayout();
            if (Grid.GetRow(actions) != (compact ? 1 : 0) ||
                Grid.GetColumnSpan(actions) != (compact ? 3 : 1) ||
                first.ActualWidth < 150 || second.ActualWidth < 150 || label.ActualWidth <= 0 ||
                !ReferenceEquals(actions.Children[0], first) || !ReferenceEquals(actions.Children[1], second))
                failures.Add($"Health header reflow {width}: action placement, text space or identity lost");
        }
    }

    private static void VerifyHardwareCardReflow(List<string> failures)
    {
        var grid = new Grid();
        for (int i = 0; i < 7; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition());
        }
        var cards = Enumerable.Range(0, 4).Select(_ => new Border { Height = 50 }).ToArray();
        foreach (var card in cards) grid.Children.Add(card);
        int[] order = { 0, 3, 1, 2 };
        foreach (var (width, columns) in new[] { (960d, 4), (600d, 2), (360d, 1), (960d, 4) })
        {
            HomeView.ReflowHardwareCards(grid, width);
            grid.Measure(new Size(width, double.PositiveInfinity));
            grid.Arrange(new Rect(0, 0, width, grid.DesiredSize.Height));
            grid.UpdateLayout();
            double expectedWidth = (width - (columns - 1) * 12) / columns;
            for (int i = 0; i < order.Length; i++)
            {
                var card = cards[order[i]];
                if (!ReferenceEquals(grid.Children[order[i]], card) ||
                    Grid.GetColumn(card) != (i % columns) * 2 || Grid.GetRow(card) != (i / columns) * 2 ||
                    Math.Abs(card.ActualWidth - expectedWidth) > 1)
                    failures.Add($"Hardware reflow {width}: card {i} lost identity, placement or width");
            }
            if (Math.Abs(grid.DesiredSize.Height - (4 / columns * 50 + (4 / columns - 1) * 12)) > 1)
                failures.Add($"Hardware reflow {width}: incorrect row height");
        }
    }

    private static void VerifySharedTransitionLifecycle(List<string> failures, Action<int> pump)
    {
        var border = new Border { Opacity = 0.3 };
        var translate = new TranslateTransform(0, 16);
        int completions = 0;
        VisualMotion.Transition(border, UIElement.OpacityProperty, 0.3, 0.9, 180, false, () => completions++);
        if (VisualMotion.HasTransition(border) || Math.Abs(border.Opacity - 0.9) > 0.01 || completions != 1)
            failures.Add("Shared transition: reduced motion must commit base value and complete synchronously");
        VisualMotion.Transition(translate, TranslateTransform.YProperty, 16, 0, 180, true);
        VisualMotion.StopTransition(translate, TranslateTransform.YProperty);
        pump(250);
        if (VisualMotion.HasTransition(translate) || Math.Abs(translate.Y) > 0.01)
            failures.Add("Shared transition: translate cancellation did not retain final value");
        VisualMotion.Transition(border, UIElement.OpacityProperty, 0.9, 0.2, 180, true);
        VisualMotion.Transition(border, UIElement.OpacityProperty, border.Opacity, 1, 180, false, () => completions++);
        pump(250);
        if (VisualMotion.HasTransition(border) || Math.Abs(border.Opacity - 1) > 0.01 || completions != 2)
            failures.Add("Shared transition: a retired clock changed the replacement value");
    }

    private static void VerifyProgressMotionLifecycle(ProgressBar meter, List<string> failures, Action<int> pump)
    {
        try
        {
            meter.Value = 10;
            HomeView.AnimateBar(meter, 70);
            if (HomeView.HasBarMotion(meter) != VisualMotion.IsAllowed)
                failures.Add("Progress motion: shared policy not respected");
            // Supersede an active transition before it has completed.
            pump(60);
            HomeView.AnimateBar(meter, 35);
            pump(300);
            if (HomeView.HasBarMotion(meter) || Math.Abs(meter.Value - 35) > 0.01)
                failures.Add("Progress motion: final value or retired clock incorrect");

            meter.IsEnabled = false;
            HomeView.AnimateBar(meter, 50);
            if (HomeView.HasBarMotion(meter) || Math.Abs(meter.Value - 50) > 0.01)
                failures.Add("Progress motion: disabled meter must update without animation");

            meter.IsEnabled = true;
            HomeView.AnimateBar(meter, 90);
            HomeView.StopBarMotion(meter);
            pump(250);
            if (HomeView.HasBarMotion(meter) || Math.Abs(meter.Value - 90) > 0.01)
                failures.Add("Progress motion: stop must preserve latest base value");
        }
        finally
        {
            HomeView.StopBarMotion(meter);
            meter.IsEnabled = true;
            meter.Value = 65;
        }
    }

    private static void VerifyGlyphPulseLifecycle(HeaderGlyphIcon glyph, List<string> failures, Action<int> pump)
    {
        if (glyph.FindName("GlyphPath") is not System.Windows.Shapes.Path path)
        {
            failures.Add("Visual glyph pulse: path missing");
            return;
        }
        bool IsAnimating() => path.RenderTransform is ScaleTransform scale && scale.HasAnimatedProperties;
        bool IsAtRest() => path.RenderTransform is not ScaleTransform scale ||
            (!scale.HasAnimatedProperties && scale.ScaleX == 1 && scale.ScaleY == 1);
        try
        {
            glyph.PulseActive = true;
            var allowed = VisualMotion.IsAllowed && !SystemParameters.HighContrast;
            if (IsAnimating() != allowed)
                failures.Add("Visual glyph pulse: start does not respect motion policy");
            pump(300);
            if (!IsAtRest()) failures.Add("Visual glyph pulse: completed animation retained clocks or scale");
            glyph.PulseActive = false;
            glyph.PulseActive = true;
            glyph.IsEnabled = false;
            pump(40);
            if (!IsAtRest()) failures.Add("Visual glyph pulse: disabled glyph retained animation");
            glyph.PulseActive = false;
            glyph.IsEnabled = true;
            glyph.PulseActive = true;
            glyph.Visibility = Visibility.Collapsed;
            pump(40);
            if (!IsAtRest()) failures.Add("Visual glyph pulse: collapsed glyph retained animation");
        }
        finally
        {
            glyph.PulseActive = false;
            glyph.IsEnabled = true;
            glyph.Visibility = Visibility.Visible;
            pump(40);
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var sub in Descendants(child)) yield return sub;
        }
    }

    private static void SaveScaled(FrameworkElement visual, string path, double dpi)
    {
        var bitmap = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(visual.ActualWidth * dpi / 96)),
            Math.Max(1, (int)Math.Ceiling(visual.ActualHeight * dpi / 96)),
            dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
