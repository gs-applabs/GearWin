using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using OptimizerWpf.Services;
using Wpf.Ui.Controls;
// NavItem/NavItems/SidebarShortcut/SidebarShortcuts ζουν στο ριζικό namespace OptimizerWpf (ίδιο με
// MainWindow.xaml.cs), όχι στο OptimizerWpf.Views - κανένα άλλο αρχείο στο Views/ τα είχε ξαναχρειαστεί.
using OptimizerWpf;

namespace OptimizerWpf.Views
{
    // Μία γραμμή της "Βαθμολογίας Υγείας" (Δίσκος/Ασφάλεια/Εκκίνηση/Οδηγοί) - βλ. σχόλιο στο XAML.
    public record HealthRowVm(string Label, string Status, Brush DotColor);

    // Ένα "καρφιτσωμένο" tweak σαν πλακίδιο - ίδια δεδομένα με το HomeView's LoadPinnedTweaks (TweakRowVm/
    // AppSettingsService.PinnedTweakKeys), όχι το "pin ένα εργαλείο/παράθυρο" του mockup (δεν υπάρχει
    // τέτοιο σύστημα ακόμα στην εφαρμογή) - SubLabel = Tweak.Description (πραγματικό κείμενο, όχι εικασία).
    public record PinnedShortcutVm(GlyphKind IconKind, string Label, string SubLabel);

    // ΝΕΟ (GEARWIN.MD, ρητό αίτημα χρήστη: "κάνε τον πίνακα ελέγχου που είναι το κύριο παράθυρο της
    // εφαρμογής & βλέπουμε") - πιλοτικό WPF-UI παράθυρο, βλ. πλήρες σχόλιο στο XAML. Ανοίγει μόνο με
    // "--dashboard-preview" (App.xaml.cs) - δεν αγγίζει το κανονικό MainWindow/startup με κανέναν τρόπο.
    public partial class DashboardPreviewWindow : FluentWindow
    {
        // Η ui:ThemesDictionary μέσα στο Resources.MergedDictionaries δεν παίρνει πεδίο code-behind
        // μέσω x:Name (δεν είναι FrameworkElement) - προσπελάσιμη μόνο ως το πρώτο στοιχείο της λίστας
        // (η σειρά στο XAML είναι σταθερή/ελεγχόμενη εδώ).
        private Wpf.Ui.Markup.ThemesDictionary WpfUiThemeDictionary => (Wpf.Ui.Markup.ThemesDictionary)Resources.MergedDictionaries[0];

        public DashboardPreviewWindow()
        {
            InitializeComponent();

            TxtSidebarVersion.Text = App.DisplayVersion;
            var wpfUiTheme = ThemeManager.IsDarkMode ? Wpf.Ui.Appearance.ApplicationTheme.Dark : Wpf.Ui.Appearance.ApplicationTheme.Light;
            WpfUiThemeDictionary.Theme = wpfUiTheme;
            // ΔΙΟΡΘΩΣΗ (χρήστης είδε screenshot: "φτιάξε τα χρώματα") - χωρίς αυτό, τα ui:Button
            // Appearance="Primary" κ.λπ. χρησιμοποιούν το ΔΙΚΟ ΤΟΥΣ προεπιλεγμένο accent (μπλε) του
            // WPF-UI αντί για το πραγματικό accent (π.χ. τιρκουάζ) του τρέχοντος θέματος της εφαρμογής -
            // ApplicationAccentColorManager είναι η δημόσια, τεκμηριωμένη μέθοδος του ίδιου του πακέτου
            // γι' αυτό ακριβώς (swap τα dynamic resources που διαβάζουν τα WPF-UI controls).
            Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(ThemeManager.CurrentTheme.Accent, wpfUiTheme, systemGlassColor: false, systemAccentColor: false);

            ListTabs.ItemsSource = NavItems.All;
            ListShortcuts.ItemsSource = SidebarShortcuts.All;
            LoadPinnedShortcuts();

            // ΔΙΟΡΘΩΣΗ (χρήστης είδε screenshot: "φτιάξε... το κινούμενο φόντο") - έλειπε η σύνδεση του
            // ThemedBackgroundControl με τον ThemeManager (ίδια κλήση με το SplashWindow_Loaded).
            Loaded += (_, _) => ThemeManager.AttachBackground(DashboardBackground);
            // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "ολοκλήρωσέ το") - καμία καρτέλα δεν εμφανιζόταν επιλεγμένη
            // στο screenshot (το ItemsControl δεν επιλέγει αυτόματα RadioButtons) - η "Αρχική" (πάντα
            // index 0 στο NavItems.All) επιλέγεται ρητά μόλις υλοποιηθούν τα containers (UpdateLayout
            // το εξασφαλίζει πριν την αναζήτηση στο visual tree).
            Loaded += (_, _) => SelectFirstTab();
            Loaded += async (_, _) => await RefreshAsync();
        }

        private void SelectFirstTab()
        {
            ListTabs.UpdateLayout();
            if (ListTabs.ItemContainerGenerator.ContainerFromIndex(0) is not DependencyObject container) return;
            if (FindVisualChild<System.Windows.Controls.RadioButton>(container) is { } radio) radio.IsChecked = true;
        }

        private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is T match) return match;
                if (FindVisualChild<T>(child) is { } nested) return nested;
            }
            return null;
        }

        // ── Πλευρικό μενού ────────────────────────────────────────────────────────────────

        // Απλοποιημένη σύμπτυξη (μόνο πλάτος στήλης + απόκρυψη ετικετών ομάδων/κεφαλίδας) - το
        // ΚΑΝΟΝΙΚΟ, ήδη δοκιμασμένο rail-collapse μηχανισμό της εφαρμογής (MainWindow.xaml's
        // RailCollapsed/MotionDesk-στυλ animation) δεν αντιγράφεται εδώ 1-προς-1, αφού αυτό είναι ένα
        // πιλοτικό/οπτικό πέρασμα - βλ. σχόλιο στο XAML.
        private bool _collapsed;
        private void BtnCollapseSidebar_Click(object sender, RoutedEventArgs e)
        {
            _collapsed = !_collapsed;
            SidebarColumn.Width = new GridLength(_collapsed ? 76 : 260);
            SidebarTitleBlock.Visibility = _collapsed ? Visibility.Collapsed : Visibility.Visible;
            TxtTabsGroupLabel.Visibility = _collapsed ? Visibility.Collapsed : Visibility.Visible;
            TxtShortcutsGroupLabel.Visibility = _collapsed ? Visibility.Collapsed : Visibility.Visible;
            BtnCollapseSidebar.Content = _collapsed ? "»" : LanguageService.T("Dash_CollapseMenu");
        }

        // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "ολοκλήρωσέ το και παράδωσέ το") - οι 6 συντομεύσεις ανοίγουν
        // πλέον τα ΠΡΑΓΜΑΤΙΚΑ, ήδη δοκιμασμένα δευτερεύοντα παράθυρά τους (ίδιο υποσύνολο περιπτώσεων
        // με το MainWindow.OpenDestination - καμία νέα λειτουργία, μόνο επαναχρησιμοποίηση). Οι άλλες
        // 8 καρτέλες (εκτός Αρχικής) δεν έχουν δικό τους περιεχόμενο μέσα σε ΑΥΤΟ το πιλοτικό παράθυρο
        // (θα απαιτούσε να ξαναχτιστεί ολόκληρη η εφαρμογή σε WPF-UI, εκτός σκοπού - "κάνε ΤΟΝ ΠΙΝΑΚΑ
        // ΕΛΕΓΧΟΥ") - ειλικρινές μήνυμα αντί για σιωπηλό τίποτα, ίδιο ήδη υπάρχον κείμενο/μοτίβο
        // ("Main_NotPorted...") με το κλασικό μενού.
        private void NavRow_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.RadioButton { Tag: { } tag } button) return;

            if (tag is NavItem navItem && navItem.Tag != "Home")
            {
                ThemedMessageBox.Show(
                    $"{LanguageService.T("Main_NotPortedPrefix")}{navItem.Label}{LanguageService.T("Main_NotPortedSuffix")}",
                    LanguageService.T("Main_NotPortedTitle"), System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
            }
            else if (tag is SidebarShortcut shortcut)
            {
                OpenShortcutDestination(shortcut.DestinationKey);
            }
        }

        private void OpenShortcutDestination(string key)
        {
            if (key == "Clipboard_Title") { new ClipboardHistoryWindow { Owner = this }.Show(); return; }

            Window? window = key switch
            {
                "Vive_Title" => new ViveToolWindow { Owner = this },
                "Uwp_Title" => new UwpAppManagerWindow { Owner = this },
                "Center_Title" => new MaintenanceCenterWindow { Owner = this },
                "AppearanceSettingsTitle" => new AppearanceSettingsWindow { Owner = this },
                "Help_Title" => new HelpWindow { Owner = this },
                "ActionLog_Title" => new ActionLogWindow { Owner = this },
                _ => null,
            };
            window?.ShowDialog();
        }

        private void BtnThemeToggle_Click(object sender, RoutedEventArgs e)
        {
            ThemeManager.ToggleLightDark();
            var wpfUiTheme = ThemeManager.IsDarkMode ? Wpf.Ui.Appearance.ApplicationTheme.Dark : Wpf.Ui.Appearance.ApplicationTheme.Light;
            WpfUiThemeDictionary.Theme = wpfUiTheme;
            Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(ThemeManager.CurrentTheme.Accent, wpfUiTheme, systemGlassColor: false, systemAccentColor: false);
        }

        // ── Κεφαλίδα / ενημερώσεις ────────────────────────────────────────────────────────

        private async Task RefreshAsync()
        {
            RenderUpdatesSummary();
            await RefreshHealthAsync();
        }

        private void RenderUpdatesSummary()
        {
            var app = UpdatesHubService.AppUpdatesAvailable;
            var drv = UpdatesHubService.DriverUpdatesAvailable;
            TxtAppUpdateCount.Text = app?.ToString() ?? "—";
            TxtDriverUpdateCount.Text = drv?.ToString() ?? "—";

            var total = (app ?? 0) + (drv ?? 0);
            if (app == null && drv == null)
            {
                TxtUpdatesPill.Text = LanguageService.T("Dash_CheckUpdates");
                UpdatesInfoBar.IsOpen = false;
            }
            else if (total == 0)
            {
                TxtUpdatesPill.Text = LanguageService.T("Dash_UpToDate");
                UpdatesInfoBar.IsOpen = false;
            }
            else
            {
                TxtUpdatesPill.Text = string.Format(LanguageService.T("Dash_UpdateCount"), total);
                UpdatesInfoBar.Severity = InfoBarSeverity.Informational;
                UpdatesInfoBar.Title = LanguageService.T("Dash_UpdatesFound");
                UpdatesInfoBar.Message = string.Format(LanguageService.T("Dash_UpdatesWaiting"), app ?? 0, drv ?? 0);
                UpdatesInfoBar.IsOpen = true;
            }
        }

        private void BtnUpdatesPill_Click(object sender, RoutedEventArgs e) => _ = BtnReviewUpgradeAsync();
        private void BtnReviewUpgrade_Click(object sender, RoutedEventArgs e) => _ = BtnReviewUpgradeAsync();
        private void BtnIgnoreOnce_Click(object sender, RoutedEventArgs e) => UpdatesInfoBar.IsOpen = false;

        // Πραγματική σάρωση winget (ίδια WingetService.ScanAsync() με την καρτέλα Βελτιστοποίηση) - τα
        // ονόματα εφαρμογών εδώ είναι πάντα πραγματικά, ποτέ παράδειγμα/εικασία (ίδιο ήθος με το
        // NetworkTrafficService/ImpactTrackingService αλλού στην εφαρμογή).
        private async Task BtnReviewUpgradeAsync()
        {
            BtnReviewUpgrade.IsEnabled = false;
            TxtUpdatesStatus.Text = LanguageService.T("Dash_ScanningWinget");
            try
            {
                var results = await WingetService.ScanAsync();
                UpdatesHubService.ReportAppScan(results.Count);
                TxtAppUpdateNames.Text = results.Count == 0 ? "" : string.Join(", ", results.Take(4).Select(r => r.Name)) + (results.Count > 4 ? $" +{results.Count - 4}" : "");
                TxtUpdatesStatus.Text = results.Count == 0 ? LanguageService.T("Dash_NoSoftwareUpdates") : string.Format(LanguageService.T("Dash_SoftwareUpdatesFound"), results.Count);
            }
            catch (Exception ex) { TxtUpdatesStatus.Text = UserError.Text(ex); }
            finally { BtnReviewUpgrade.IsEnabled = true; }
            RenderUpdatesSummary();
        }

        // ── Βαθμολογία Υγείας ─────────────────────────────────────────────────────────────

        private async Task RefreshHealthAsync()
        {
            var result = await HealthScoreService.ComputeAsync();
            TxtScore.Text = result.DisplayScore;
            var good = (Brush)FindResource("AccentBrush");
            var warn = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
            var bad = new SolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35));
            ScoreArc.Data = PcManagerHomeView.BuildArc(result.IsComplete ? result.Score / 100.0 : 0, 50, 45.5);
            TxtScore.ToolTip = result.ScoreExplanation;
            ScoreArc.Stroke = result.HasCriticalIssue ? bad : !result.IsComplete ? Brushes.Gray : result.Score >= 80 ? good : result.Score >= 50 ? warn : bad;

            bool Has(string fixType) => result.Issues.Any(i => i.FixType == fixType);

            var drv = UpdatesHubService.DriverUpdatesAvailable;
            var rows = new[]
            {
                new HealthRowVm(LanguageService.T("Dash_DiskStorage"), Has("Storage") ? LanguageService.T("Dash_Review") : LanguageService.T("Dash_Good"), Has("Storage") ? warn : good),
                new HealthRowVm(LanguageService.T("Dash_Security"), Has("Defender") ? LanguageService.T("Dash_Review") : Has("DefenderOtherAV") ? LanguageService.T("Dash_ThirdPartyAv") : LanguageService.T("Dash_Good"), Has("Defender") ? bad : good),
                new HealthRowVm(LanguageService.T("Dash_StartupServices"), Has("Startup") ? LanguageService.T("Dash_ManyItems") : LanguageService.T("Dash_Good"), Has("Startup") ? warn : good),
                new HealthRowVm(LanguageService.T("Dash_DeviceDrivers"), drv == null ? LanguageService.T("Dash_Unknown") : drv == 0 ? LanguageService.T("Dash_DriversUpToDate") : string.Format(LanguageService.T("Dash_DriversPending"), drv), drv is null or 0 ? good : warn),
            };
            // Preserve a confirmed critical finding when a different probe is unavailable.
            var visible = (result.IsComplete ? rows : rows.Select(row => new HealthRowVm(row.Label, LanguageService.T("Dash_RecheckNeeded"), warn))).ToList();
            if (result.HasCriticalIssue)
                foreach (var issue in result.Issues.Where(HealthScoreService.IsCritical))
                    visible.Add(new HealthRowVm(LanguageService.T(issue.FixType == "Defender" ? "HealthData_Antivirus" : "SMART"), issue.TitleFor(LanguageService.Current), bad));
            ListHealthRows.ItemsSource = visible;
        }

        // ── Καρφιτσωμένες συντομεύσεις ────────────────────────────────────────────────────

        private void LoadPinnedShortcuts()
        {
            var pins = AppSettingsService.Current.PinnedTweakKeys;
            var all = TweakService.AllMainTweaks().Select(t => new TweakRowVm(t, "Main"))
                .Concat(TweakService.AiCopilotTweaksSimple().Select(t => new TweakRowVm(t, "Ai")))
                .Concat(TweakService.PerfTweaksSimple().Select(t => new TweakRowVm(t, "Perf")))
                .Concat(TweakService.LighterWindowsTweaksSimple().Select(t => new TweakRowVm(t, "Lighter")))
                .Where(r => pins.Contains(r.PinKey) || pins.Contains(r.LegacyPinKey))
                .Select(r => new PinnedShortcutVm(GlyphKind.Wrench, r.Tweak.Label, r.Tweak.Description))
                .ToList();

            ListPinnedShortcuts.ItemsSource = all;
            TxtNoPinned.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
