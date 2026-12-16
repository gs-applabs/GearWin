using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests
{
    // Opt-in (GEARWIN_UI_SWEEP=<output folder>): shows the real main window on a disposable desktop and visits
    // every tab and sub-page in all 14 languages, dark and light. Nothing is clicked except navigation, so no
    // system change can start. Screenshots and a report of errors and untranslated text are written to the folder.
    public class UiSweepTests
    {
        private static readonly string[] Languages = { "el", "en", "de", "fr", "es", "ko", "zh", "it", "ru", "ja", "pt", "tr", "ar", "hi" };
        private static readonly string[] Tabs = { "Home", "Bloatware", "Health", "Network", "GamesMedia", "Tweaks", "System" };

        [Fact]
        public void EveryPageRendersInEveryLanguageAndTheme()
        {
            var output = Environment.GetEnvironmentVariable("GEARWIN_UI_SWEEP");
            if (string.IsNullOrWhiteSpace(output))
            {
                Console.WriteLine("SKIPPED (opt-in only - set GEARWIN_UI_SWEEP=<folder> on a disposable desktop).");
                return;
            }
            Directory.CreateDirectory(output);

            var failures = new List<string>();
            var greek = new SortedSet<string>(StringComparer.Ordinal);
            var bindings = new BindingListener();
            int pages = 0, pictures = 0, statusLayouts = 0;
            string uwpCoverage = "not executed";
            Exception? error = null;

            var thread = new Thread(() =>
            {
                try
                {
                    if (Application.Current == null) { var app = new OptimizerWpf.App(); app.InitializeComponent(); }
                    Application.Current!.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    ThemeManager.LoadPersisted();
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                    var where = "startup";
                    Dispatcher.CurrentDispatcher.UnhandledException += (_, e) =>
                    {
                        failures.Add($"{where}: {e.Exception.GetType().Name}: {e.Exception.Message}");
                        e.Handled = true;
                    };
                    PresentationTraceSources.Refresh();
                    PresentationTraceSources.DataBindingSource.Listeners.Add(bindings);
                    PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;

                    var dialogs = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(100) };
                    dialogs.Tick += (_, _) =>
                    {
                        foreach (var box in Application.Current!.Windows.OfType<OptimizerWpf.ThemedMessageBox>().Where(b => b.IsLoaded).ToList())
                        {
                            failures.Add($"{where}: dialog '{box.Title}': {box.TxtMessage.Text}");
                            box.Close();
                        }
                    };
                    dialogs.Start();

                    var window = new MainWindow { Width = 1400, Height = 850 };
                    window.Show();
                    Pump(1500);
                    bool startedDark = ThemeManager.IsDarkMode;

                    for (int theme = 0; theme < 2; theme++)
                    {
                        if (theme == 1) ThemeManager.ToggleLightDark();
                        var mode = ThemeManager.IsDarkMode ? "dark" : "light";
                        foreach (var language in Languages)
                        {
                            where = $"{language}/{mode}";
                            LanguageService.SetLanguage(language);
                            Pump(300);
                            foreach (var tag in Tabs)
                            {
                                int count = TabLayout.SubPages(tag)?.Count ?? 1;
                                for (int i = 0; i < count; i++)
                                {
                                    where = $"{language}/{mode}/{tag}#{i}";
                                    try
                                    {
                                        window.SelectTab(tag + "#" + i);
                                        Pump(500);
                                        window.UpdateLayout();
                                        pages++;
                                        if (window.FindName("ContentHost") is not ContentControl { Content: not null and not PlaceholderView })
                                            failures.Add($"{where}: no page content");
                                        if (language != "el") CollectGreek(window, $"{language}/{tag}#{i}", greek);
                                        // Every language once in dark mode; light mode for Greek, English and the right-to-left layout.
                                        if (theme == 0 || language is "el" or "en" or "ar")
                                        {
                                            Save(window, Path.Combine(output, $"{language}-{mode}-{tag}-{i}.png"));
                                            pictures++;
                                        }
                                    }
                                    catch (Exception ex) { failures.Add($"{where}: {ex.GetType().Name}: {ex.Message}"); }
                                }
                            }
                        }
                    }

                    // Complement the full 14-language page sweep with the actual
                    // status surface in every palette/skin and configured menu mode.
                    var settings = AppSettingsService.Current;
                    var oldMode = settings.MenuMode;
                    var oldPosition = settings.SidebarPosition;
                    var oldSidebar = settings.SidebarEnabled;
                    var oldPair = ThemeManager.CurrentPair;
                    int contrastChecks = 0, compactCaptures = 0, compactPageCaptures = 0, surfaceContrastChecks = 0, densityChecks = 0;
                    try
                    {
                        var toggle = (System.Windows.Controls.Primitives.ToggleButton)window.FindName("StatusDetailsToggle");
                        var scroll = (ScrollViewer)window.FindName("StatusScroll");
                        var details = (TextBox)window.FindName("TxtStatusDetails");
                        var statusText = (TextBlock)window.FindName("TxtStatus");
                        foreach (var pair in ThemeCatalog.AllIncludingSkins)
                        {
                            ThemeManager.PreviewTheme(pair);
                            for (int palette = 0; palette < 2; palette++)
                            {
                                if (palette == 1) ThemeManager.ToggleLightDark();
                                // Exercise every actual route in the compact viewport in
                                // each palette/skin. Existing status matrix covers RTL and
                                // all menu positions separately.
                                settings.MenuMode = "Classic";
                                settings.SidebarEnabled = false;
                                settings.SidebarPosition = "Left";
                                window.ApplyMenuModeVisibility();
                                LanguageService.SetLanguage("en");
                                window.Width = 960;
                                Pump(100);
                                foreach (var (fg, bg) in new[] {
                                    ("CardTitleTextBrush", "CardBgBrush"),
                                    ("ButtonSurfaceTextBrush", "BtnDefaultBrush"),
                                    ("HoverSurfaceTextBrush", "BtnHoverBrush"),
                                    ("SelectedSurfaceTextBrush", "TabSelectBrush"),
                                    ("AccentSurfaceTextBrush", "AccentBrush"),
                                    ("StatusTextBrush", "CardBgBrush") })
                                {
                                    surfaceContrastChecks++;
                                    if (window.TryFindResource(fg) is not SolidColorBrush f ||
                                        window.TryFindResource(bg) is not SolidColorBrush b ||
                                        OpsisThemeBridge.ContrastRatio(f.Color, b.Color) < 4.5)
                                        failures.Add($"{pair.DisplayName}/{ThemeManager.IsDarkMode}: {fg}/{bg} contrast below 4.5:1");
                                }
                                foreach (var tag in Tabs)
                                {
                                    int count = TabLayout.SubPages(tag)?.Count ?? 1;
                                    for (int page = 0; page < count; page++)
                                    {
                                        where = $"{pair.DisplayName}/{ThemeManager.IsDarkMode}/compact/{tag}#{page}";
                                        window.SelectTab(tag + "#" + page);
                                        Pump(150);
                                        window.UpdateLayout();
                                        if (window.FindName("ContentHost") is not ContentControl { Content: not null and not PlaceholderView } host ||
                                            !host.IsVisible || host.ActualWidth <= 0 || host.ActualHeight <= 0)
                                            failures.Add($"{where}: compact content unavailable");
                                        if (tag == "Home" && window.FindName("ContentHost") is ContentControl { Content: UserControl homePage })
                                        {
                                            var actions = homePage.FindName("SkinActions") as SkinQuickActions;
                                            var expected = SkinCatalog.QuickActions(SkinCatalog.For(pair.DisplayName)?.ThemeName).Count;
                                            var skinName = SkinCatalog.For(pair.DisplayName)?.ThemeName;
                                            if (actions == null || actions.ActionCount != expected ||
                                                (expected > 0 && (!actions.IsVisible || actions.Columns != SkinQuickActions.ColumnsForDensity(actions.ActualWidth, skinName,
                                                    skinName != null && settings.SkinQuickActionCompact is { } savedDensity && savedDensity.TryGetValue(skinName, out var savedCompact) && savedCompact))))
                                                failures.Add($"{where}: skin-specific quick action layout mismatch");
                                            if (actions != null && skinName != null && expected > 0)
                                            {
                                                var originalDensity = settings.SkinQuickActionCompact;
                                                try
                                                {
                                                    foreach (bool compact in new[] { false, true })
                                                    {
                                                        settings.SkinQuickActionCompact = new Dictionary<string, bool>(StringComparer.Ordinal) { [skinName] = compact };
                                                        actions.Refresh();
                                                        Pump(20);
                                                        window.UpdateLayout();
                                                        densityChecks++;
                                                        if (actions.ActionCount != expected || actions.Columns != SkinQuickActions.ColumnsForDensity(actions.ActualWidth, skinName, compact))
                                                            failures.Add($"{where}: native dashboard density mismatch ({compact})");
                                                    }
                                                }
                                                finally
                                                {
                                                    settings.SkinQuickActionCompact = originalDensity;
                                                    actions.Refresh();
                                                    window.UpdateLayout();
                                                }
                                            }
                                            if (homePage is HomeView && homePage.FindName("HardwareCardsGrid") is Grid hardware)
                                            {
                                                bool compact = hardware.ActualWidth < 840;
                                                if (hardware.Children.Count != 4 ||
                                                    Grid.GetColumn(hardware.Children[0]) != 0 ||
                                                    Grid.GetRow(hardware.Children[0]) != 0 ||
                                                    Grid.GetColumn(hardware.Children[3]) != 2 ||
                                                    Grid.GetRow(hardware.Children[3]) != 0 ||
                                                    Grid.GetColumn(hardware.Children[1]) != (compact ? 0 : 4) ||
                                                    Grid.GetRow(hardware.Children[1]) != (compact ? 2 : 0) ||
                                                    Grid.GetColumn(hardware.Children[2]) != (compact ? 2 : 6) ||
                                                    Grid.GetRow(hardware.Children[2]) != (compact ? 2 : 0))
                                                    failures.Add($"{where}: hardware cards responsive layout mismatch");
                                            }
                                            else if (homePage is HomeView)
                                                failures.Add($"{where}: hardware cards grid missing");
                                            if (homePage is HomeView or PcManagerHomeView)
                                            {
                                                foreach (var graphName in new[] { "TrendCpu", "TrendGpu", "TrendRam", "TrendDisk", "ThermalCpu", "ThermalGpu", "ThermalRam", "ThermalDisk" })
                                                {
                                                    if (homePage.FindName(graphName) is not HardwareSparkline graph ||
                                                        !graph.IsVisible || graph.ActualWidth <= 4 || graph.ActualHeight < 28 ||
                                                        graph.SampleCount > HardwareUsageHistory.Capacity ||
                                                        graph.IsTemperature != graphName.StartsWith("Thermal", StringComparison.Ordinal))
                                                        failures.Add($"{where}: hardware history graph missing or invalid ({graphName})");
                                                }
                                                foreach (var name in new[] { "TxtCpuTemp", "TxtGpuTemp", "TxtRamTemp", "TxtDiskTemp" })
                                                {
                                                    if (homePage.FindName(name) is not TextBlock temperature || !temperature.IsVisible ||
                                                        temperature.ActualWidth <= 0 || temperature.ActualHeight <= 0 || temperature.FontSize < 16)
                                                    {
                                                        failures.Add($"{where}: thermal field missing or clipped ({name})");
                                                        continue;
                                                    }
                                                    var reading = temperature.Text;
                                                    if (reading != "—" && (!reading.EndsWith("°C", StringComparison.Ordinal) ||
                                                        !int.TryParse(reading[..^2], out var degrees) || !SensorService.IsValidTemperature(degrees)))
                                                        failures.Add($"{where}: invalid temperature presentation ({name})");
                                                }
                                            }
                                            if (homePage is PcManagerHomeView hero &&
                                                hero.FindName("HeroLayout") is Grid heroLayout &&
                                                hero.IsCompactHero != PcManagerHomeView.UseCompactHero(heroLayout.ActualWidth))
                                                failures.Add($"{where}: PC Manager hero responsive layout mismatch");
                                        }
                                        CollectGreek(window, where, greek);
                                        Save(window, Path.Combine(output, $"compact-page-{compactPageCaptures:D4}.png"));
                                        compactPageCaptures++;
                                    }
                                }
                                foreach (var (menu, position) in new[] {
                                    ("Classic", "Left"), ("Sidebar", "Left"),
                                    ("Sidebar", "Right"), ("HorizontalModern", "Right") })
                                {
                                    settings.MenuMode = menu;
                                    settings.SidebarPosition = position;
                                    settings.SidebarEnabled = menu != "Classic";
                                    window.ApplyMenuModeVisibility();
                                    foreach (var language in new[] { "en", "ar" })
                                    {
                                        LanguageService.SetLanguage(language);
                                        window.SelectTab("Home");
                                        foreach (var width in new[] { 960.0, 1440.0 })
                                        {
                                            where = $"{pair.DisplayName}/{ThemeManager.IsDarkMode}/{menu}/{position}/{language}/{width}/status";
                                            window.Width = width;
                                            var message = "gearwin-status-fixture " + string.Join(" ", Enumerable.Repeat("long diagnostic result", 40));
                                            using (var scope = StatusService.BeginScope(message))
                                            {
                                                toggle.IsChecked = true;
                                                Pump(20);
                                                window.UpdateLayout();
                                                statusLayouts++;
                                                contrastChecks++;
                                                if (statusText.Foreground is not SolidColorBrush statusBrush ||
                                                    window.TryFindResource("CardBgBrush") is not SolidColorBrush cardBrush ||
                                                    OpsisThemeBridge.ContrastRatio(statusBrush.Color, cardBrush.Color) < 4.5)
                                                    failures.Add($"{where}: status contrast below 4.5:1");
                                                if (width == 960 && language == "en" && menu == "Classic")
                                                {
                                                    Save(window, Path.Combine(output, $"compact-{compactCaptures:D2}.png"));
                                                    compactCaptures++;
                                                }
                                                if (!toggle.IsVisible || !details.IsVisible || details.ActualWidth <= 0 ||
                                                    !details.Text.Contains(message, StringComparison.Ordinal) ||
                                                    scroll.ScrollableWidth <= 0)
                                                    failures.Add($"{where}: full status details not reachable");
                                                toggle.IsChecked = false;
                                                window.UpdateLayout();
                                                if (details.Visibility != Visibility.Collapsed)
                                                    failures.Add($"{where}: collapse did not hide details");
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        settings.MenuMode = oldMode;
                        settings.SidebarPosition = oldPosition;
                        settings.SidebarEnabled = oldSidebar;
                        ThemeManager.PreviewTheme(oldPair);
                        if (ThemeManager.IsDarkMode != startedDark) ThemeManager.ToggleLightDark();
                        window.ApplyMenuModeVisibility();
                    }

                    Console.WriteLine($"Native status contrast cases: {contrastChecks}; compact theme screenshots: {compactCaptures}");
                    Console.WriteLine($"Native semantic surface contrast cases: {surfaceContrastChecks}; compact page screenshots: {compactPageCaptures}");
                    if (contrastChecks != ThemeCatalog.AllIncludingSkins.Count * 2 * 4 * 2 * 2 ||
                        compactCaptures != ThemeCatalog.AllIncludingSkins.Count * 2 ||
                        surfaceContrastChecks != ThemeCatalog.AllIncludingSkins.Count * 2 * 6 ||
                        compactPageCaptures != ThemeCatalog.AllIncludingSkins.Count * 2 * Tabs.Sum(tag => TabLayout.SubPages(tag)?.Count ?? 1))
                        failures.Add("Native status/semantic surface contrast/compact matrix incomplete");

                    where = "navigation focus restoration";
                    try
                    {
                        ThemeManager.PreviewTheme(ThemeCatalog.Windows11Fluent);
                        var sidebar = (SidebarNav)window.FindName("Sidebar");
                        var horizontal = (Border)window.FindName("HorizModernStrip");
                        var tabs = (StackPanel)window.FindName("TabStrip");
                        var hamburger = (Button)window.FindName("BtnHamburger");
                        var search = (TextBox)window.FindName("TxtSearch");
                        window.Activate();
                        foreach (var (menu, position) in new[] { ("Sidebar", "Left"), ("Sidebar", "Right"), ("HorizontalModern", "Right") })
                        {
                            where = $"navigation focus restoration/{menu}/{position}";
                            settings.MenuMode = menu;
                            settings.SidebarEnabled = true;
                            settings.SidebarPosition = position;
                            window.ApplyMenuModeVisibility();
                            if (menu == "HorizontalModern") hamburger.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            Pump(500);
                            FrameworkElement surface = menu == "Sidebar" ? sidebar : horizontal;
                            var shortcut = Descendants(surface).OfType<Button>().FirstOrDefault(b => b.IsVisible && b.IsEnabled && b.Focusable);
                            if (shortcut == null || !shortcut.Focus() || !surface.IsKeyboardFocusWithin)
                                failures.Add($"{where}: could not establish navigation keyboard focus");
                            else
                            {
                                settings.MenuMode = "Classic";
                                settings.SidebarEnabled = false;
                                window.ApplyMenuModeVisibility();
                                Pump(50);
                                if (!tabs.IsKeyboardFocusWithin && !hamburger.IsKeyboardFocused)
                                    failures.Add($"{where}: hidden surface stranded navigation focus; actual={System.Windows.Input.Keyboard.FocusedElement}");
                            }
                        }
                        if (!search.Focus() || !search.IsKeyboardFocused)
                            failures.Add($"{where}: could not establish search focus");
                        else
                        {
                            settings.MenuMode = "Sidebar";
                            settings.SidebarEnabled = true;
                            window.ApplyMenuModeVisibility();
                            Pump(50);
                            if (!search.IsKeyboardFocused) failures.Add($"{where}: navigation transition stole editor focus");
                        }
                        var folder = Path.Combine(output, "navigation-settings-fixture");
                        Directory.CreateDirectory(folder);
                        var file = Path.Combine(folder, "settings.json");
                        string? prior = null;
                        try
                        {
                            foreach (var (menu, position) in new[] { ("Classic", "Left"), ("Sidebar", "Left"), ("Sidebar", "Right"), ("HorizontalModern", "Right") })
                            {
                                settings.MenuMode = menu;
                                settings.SidebarPosition = position;
                                settings.SidebarEnabled = menu != "Classic";
                                var json = System.Text.Json.JsonSerializer.Serialize(settings);
                                AppSettingsService.WriteSettingsWithBackup(file, json, prior);
                                var restored = AppSettingsService.ParseSettings(AppSettingsService.ReadSettingsFile(file));
                                if (restored.MenuMode != menu || restored.SidebarPosition != position || restored.SidebarEnabled != settings.SidebarEnabled)
                                    failures.Add($"{where}: disk roundtrip lost {menu}/{position}");
                                prior = System.Text.Json.JsonSerializer.Serialize(restored);
                            }
                        }
                        finally { Directory.Delete(folder, true); }
                    }
                    finally
                    {
                        settings.MenuMode = oldMode;
                        settings.SidebarPosition = oldPosition;
                        settings.SidebarEnabled = oldSidebar;
                        ThemeManager.PreviewTheme(oldPair);
                        if (ThemeManager.IsDarkMode != startedDark) ThemeManager.ToggleLightDark();
                        window.ApplyMenuModeVisibility();
                    }

                    where = "hardware scene native lifecycle";
                    var scene = new HardwareSnapshotScene(HardwareSceneTests.Snapshot(true, "Fixture CPU"));
                    var sceneHost = new Window { Owner = window, Width = 480, Height = 400, Content = scene, ShowInTaskbar = false };
                    try
                    {
                        sceneHost.Show();
                        Pump(150);
                        var selectors = scene.Children.OfType<RadioButton>().ToArray();
                        var expected3D = HardwareSnapshotScene.CanRender3D(RenderCapability.Tier >> 16, SystemParameters.HighContrast);
                        if (selectors.Length != 4 || !selectors.Any(t => t.Content is TextBlock line && line.Text.Contains("Fixture CPU", StringComparison.Ordinal)) ||
                            selectors.Any(t => t.Content is not TextBlock line || System.Windows.Automation.AutomationProperties.GetName(t) != line.Text))
                            failures.Add($"{where}: accessible inventory missing");
                        if (selectors.Length == 4)
                        {
                            selectors[0].IsChecked = true;
                            if (scene.SelectedComponent != 0 || !selectors[0].IsChecked.GetValueOrDefault() ||
                                selectors[2].IsEnabled || scene.SelectComponent(2))
                                failures.Add($"{where}: observed selection or unavailable component guard failed");
                            selectors[1].IsChecked = true;
                            if (scene.SelectedComponent != 1 || selectors[0].IsChecked.GetValueOrDefault() ||
                                !selectors[1].IsChecked.GetValueOrDefault())
                                failures.Add($"{where}: exclusive component selection failed");
                        }
                        if (scene.Children.OfType<Viewport3D>().Count() != (expected3D ? 1 : 0))
                            failures.Add($"{where}: render-tier fallback mismatch");
                        Save(sceneHost, Path.Combine(output, "hardware-scene-native.png"));
                        scene.Visibility = Visibility.Collapsed;
                        Pump(80);
                        if (scene.Children.Count != 0) failures.Add($"{where}: hidden scene retained children");
                        LanguageService.SetLanguage("de");
                        Pump(80);
                        if (scene.Children.Count != 0 || scene.HasActiveSubscriptions || scene.HasPendingRefresh)
                            failures.Add($"{where}: hidden scene retained activity");
                        scene.Visibility = Visibility.Visible;
                        Pump(80);
                        if (scene.Children.OfType<RadioButton>().Count() != 4 || !scene.HasActiveSubscriptions)
                            failures.Add($"{where}: visible scene failed to restore inventory/subscriptions");
                        // Repeated visibility transitions must release the viewport and
                        // preserve exactly one visible scene, not accumulate children.
                        using (var process = Process.GetCurrentProcess())
                        {
                            process.Refresh();
                            var cpuBefore = process.TotalProcessorTime;
                            var memoryBefore = process.PrivateMemorySize64;
                            var elapsed = Stopwatch.StartNew();
                            for (int cycle = 0; cycle < 12; cycle++)
                            {
                                scene.Visibility = Visibility.Collapsed;
                                Pump(20);
                                if (scene.Children.Count != 0 || scene.HasActiveSubscriptions || scene.HasPendingRefresh)
                                    failures.Add($"{where}: cycle {cycle} retained hidden activity");
                                scene.Visibility = Visibility.Visible;
                                Pump(20);
                                if (scene.Children.OfType<RadioButton>().Count() != 4 ||
                                    scene.Children.OfType<Viewport3D>().Count() != (expected3D ? 1 : 0))
                                    failures.Add($"{where}: cycle {cycle} did not restore exactly one scene");
                            }
                            process.Refresh();
                            Console.WriteLine($"Hardware scene process diagnostic (not isolated GPU/CPU budget): cycles=12 elapsedMs={elapsed.ElapsedMilliseconds}, cpuMs={(process.TotalProcessorTime - cpuBefore).TotalMilliseconds:F0}, privateBytesDelta={process.PrivateMemorySize64 - memoryBefore}");
                        }
                        sceneHost.Content = null;
                        Pump(80);
                        if (scene.Children.Count != 0 || scene.HasActiveSubscriptions || scene.HasPendingRefresh)
                            failures.Add($"{where}: unloaded scene retained activity");
                        Console.WriteLine($"Hardware scene native tier={RenderCapability.Tier >> 16}, contrast={SystemParameters.HighContrast}, expected3D={expected3D}");
                    }
                    finally { sceneHost.Close(); window.Activate(); }

                    where = "MOBO artwork and semantic action native matrix";
                    BoardVisualNativeAudit.Run(window, output, failures, Pump);
                    where = "Native skin selection cards and password dialogs";
                    var dialogStartDark = ThemeManager.IsDarkMode;
                    try
                    {
                        for (int palette = 0; palette < 2; palette++)
                        {
                            if (palette == 1) ThemeManager.ToggleLightDark();
                            var mode = ThemeManager.IsDarkMode ? "dark" : "light";
                            var appearance = new AppearanceSettingsWindow(1) { Owner = window, Width = 560, Height = 680, ShowInTaskbar = false };
                            try
                            {
                                appearance.Show();
                                Pump(100);
                                var names = new[] { "RadioSkinClassic", "RadioSkinPcManager", "RadioSkinWindowsClassic", "RadioSkinSettings11", "RadioSkinGamingHub", "RadioSkinOfficeRibbon" };
                                var cards = names.Select(n => appearance.FindName(n) as RadioButton).ToArray();
                                if (cards.Any(c => c == null) || cards.Count(c => c?.IsChecked == true) != 1)
                                    failures.Add($"Skin cards {mode}: missing choices or invalid selected state");
                                if (cards[0] != null)
                                {
                                    cards[0]!.BringIntoView();
                                    Pump(80);
                                }
                                appearance.UpdateLayout();
                                foreach (var card in cards)
                                {
                                    if (card == null) continue;
                                    card.ApplyTemplate();
                                    if (card.Template.FindName("Chrome", card) is not Border ||
                                        card.Template.FindName("SelectedDot", card) is not System.Windows.Shapes.Ellipse dot ||
                                        (dot.Visibility == Visibility.Visible) != (card.IsChecked == true) ||
                                        card.ActualHeight < 42)
                                        failures.Add($"Skin card {mode}: {card.Name} has incorrect visual state or size");
                                }
                                Save(appearance, Path.Combine(output, $"r4-skin-cards-{mode}.png"));
                            }
                            finally { appearance.Close(); }
                            // Modeless, empty dummy fields; do not invoke validation or persistence.
                            var password = new PasswordPromptDialog("GearWin", "Password", _ => "Fixture", "Confirm password")
                                { Owner = window, ShowInTaskbar = false };
                            try
                            {
                                password.Show();
                                Pump(80);
                                password.UpdateLayout();
                                foreach (var (field, label) in new[] { ("Pwd1", "TxtPrompt"), ("Pwd2", "TxtPrompt2") })
                                {
                                    if (password.FindName(field) is not PasswordBox box || box.ActualHeight < 38 ||
                                        System.Windows.Automation.AutomationProperties.GetLabeledBy(box) != password.FindName(label) ||
                                        box.Password.Length != 0)
                                        failures.Add($"Password dialog {mode}: invalid empty field layout or accessible label ({field})");
                                }
                                Save(password, Path.Combine(output, $"r4-password-dialog-{mode}.png"));
                            }
                            finally { password.Close(); window.Activate(); }
                        }
                    }
                    finally
                    {
                        if (ThemeManager.IsDarkMode != dialogStartDark) ThemeManager.ToggleLightDark();
                        window.Activate();
                    }

                    where = "Cleanup receipt native visual acceptance (synthetic, no scan or delete)";
                    var cleanupStartDark = ThemeManager.IsDarkMode;
                    try
                    {
                        for (int palette = 0; palette < 2; palette++)
                        {
                            if (palette == 1) ThemeManager.ToggleLightDark();
                            var mode = ThemeManager.IsDarkMode ? "dark" : "light";
                            foreach (var complete in new[] { true, false })
                            {
                                var receiptWindow = new HealthCheckWindow(autoScan: false)
                                    { Owner = window, ShowInTaskbar = false, Width = 820, Height = 700 };
                                try
                                {
                                    receiptWindow.Show();
                                    ((FrameworkElement)receiptWindow.FindName("ScanPanel")).Visibility = Visibility.Collapsed;
                                    ((FrameworkElement)receiptWindow.FindName("ResultPanel")).Visibility = Visibility.Visible;
                                    receiptWindow.InvalidateResultReview();
                                    var receipt = new HealthCheckWindow.CleanupReceiptState(
                                        3200000000L, complete ? 2280000000L : 450000000L,
                                        complete ? 920000000L : null, complete);
                                    receiptWindow.ShowCleanupReceipt(receipt);
                                    if (complete)
                                        ((TextBlock)receiptWindow.FindName("TxtResultHeadline")).Text = LanguageService.T("Sys_Completed");
                                    Pump(80);
                                    receiptWindow.UpdateLayout();
                                    var before = (ProgressBar)receiptWindow.FindName("BarReceiptBefore");
                                    var after = (ProgressBar)receiptWindow.FindName("BarReceiptAfter");
                                    if (complete ? (!before.IsVisible || !after.IsVisible || Math.Abs(after.Value - 28.75) > 0.01)
                                                 : (before.IsVisible || after.IsVisible))
                                        failures.Add($"Cleanup receipt {mode}/{complete}: invalid comparison rails");
                                    if (((Button)receiptWindow.FindName("BtnOptimizeNow")).IsEnabled ||
                                        ((TextBlock)receiptWindow.FindName("TxtReceiptStatus")).Text !=
                                            LanguageService.T(complete ? "Sys_Completed" : "Check_Incomplete"))
                                        failures.Add($"Cleanup receipt {mode}/{complete}: invalid action or outcome state");
                                    Save(receiptWindow, Path.Combine(output, $"r4-cleanup-receipt-{mode}-{(complete ? "complete" : "partial")}.png"));
                                }
                                finally { receiptWindow.Close(); window.Activate(); }
                            }
                        }
                    }
                    finally
                    {
                        if (ThemeManager.IsDarkMode != cleanupStartDark) ThemeManager.ToggleLightDark();
                        window.Activate();
                    }

                    Console.WriteLine($"Native dashboard density checks={densityChecks}");
                    if (densityChecks < SkinCatalog.All.Count * 2 * 2) failures.Add("Incomplete native dashboard density coverage");
                    where = "UWP read-only inventory and selection";
                    uwpCoverage = UwpNativeAudit.Run(window, failures, Pump);

                    where = "status completion language switch";
                    LanguageService.SetLanguage("en");
                    using (var scope = StatusService.BeginScope("fixture"))
                        scope.EndKey("Err_Cancelled");
                    LanguageService.SetLanguage("de");
                    Pump(50);
                    var status = (TextBlock)window.FindName("TxtStatus");
                    if (!status.Text.Contains(LanguageService.T("Err_Cancelled"), StringComparison.Ordinal))
                        failures.Add($"{where}: catalog completion replaced or stale; actual='{status.Text}', active={string.Join("|", StatusService.Capture().Active)}, foreground={StatusService.Capture().ForegroundCount}, completion={StatusService.Capture().Completion}");
                    using (var scope = StatusService.BeginScope("fixture"))
                        scope.End("gearwin-literal-result");
                    LanguageService.SetLanguage("ar");
                    Pump(50);
                    if (!status.Text.Contains("gearwin-literal-result", StringComparison.Ordinal))
                        failures.Add($"{where}: literal completion replaced; actual='{status.Text}', active={string.Join("|", StatusService.Capture().Active)}, foreground={StatusService.Capture().ForegroundCount}, completion={StatusService.Capture().Completion}");
                    using (var scope = StatusService.BeginScope("fixture"))
                        scope.EndFormat("Opt_UninstallDone", "driver-fixture");
                    LanguageService.SetLanguage("fr");
                    Pump(50);
                    if (!status.Text.Contains(string.Format(LanguageService.T("Opt_UninstallDone"), "driver-fixture"), StringComparison.Ordinal))
                        failures.Add($"{where}: formatted completion replaced or stale");
                    LanguageService.SetLanguage("el");
                    dialogs.Stop();
                    window.Close();
                }
                catch (Exception ex) { error = ex; }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            bool finished = thread.Join(TimeSpan.FromMinutes(25));

            var report = new StringBuilder()
                .AppendLine($"pages visited: {pages}").AppendLine($"screenshots: {pictures}").AppendLine($"status layouts: {statusLayouts}")
                .AppendLine($"failures: {failures.Count}");
            report.AppendLine($"UWP coverage: {uwpCoverage}");
            foreach (var line in failures) report.AppendLine("  " + line);
            report.AppendLine($"binding errors (distinct): {bindings.Messages.Count}");
            foreach (var line in bindings.Messages.Take(200)) report.AppendLine("  " + line);
            report.AppendLine($"Greek text outside the Greek language (distinct): {greek.Count}");
            foreach (var line in greek) report.AppendLine("  " + line);
            File.WriteAllText(Path.Combine(output, "ui-sweep-report.txt"), report.ToString(), Encoding.UTF8);
            Console.WriteLine(report.ToString());

            Assert.True(finished, "UI sweep timed out");
            if (error != null) throw new Exception("UI sweep failed", error);
            Assert.Equal(ThemeCatalog.AllIncludingSkins.Count * 2 * 4 * 2 * 2, statusLayouts);
            Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures.Take(50)));
            Assert.True(greek.Count == 0, "Greek text in another language: " + string.Join(Environment.NewLine, greek.Take(50)));
            Assert.True(bindings.Messages.Count == 0, "WPF binding errors: " + string.Join(Environment.NewLine, bindings.Messages.Take(50)));
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (var nested in Descendants(child)) yield return nested;
            }
        }

        private static void CollectGreek(DependencyObject root, string page, SortedSet<string> found)
        {
            if (root is UIElement { Visibility: not Visibility.Visible }) return;
            if (root is TextBlock block && block.Text.Any(c => c is >= 'Ά' and <= 'ώ' && c != 'μ'))
            {
                var text = block.Text.Replace('\n', ' ').Trim();
                if (text != "Ελληνικά") found.Add($"{page}: {(text.Length > 120 ? text[..120] : text)}");
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                CollectGreek(VisualTreeHelper.GetChild(root, i), page, found);
        }

        private static void Pump(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        private static void Save(Window window, string path)
        {
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(window);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(path);
            png.Save(stream);
        }

        private sealed class BindingListener : TraceListener
        {
            public SortedSet<string> Messages { get; } = new(StringComparer.Ordinal);
            public override void Write(string? message) { }
            public override void WriteLine(string? message)
            {
                if (!string.IsNullOrWhiteSpace(message)) Messages.Add(message.Length > 300 ? message[..300] : message);
            }
        }
    }
}
