using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class OptimizationView : UserControl
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        // ΔΙΟΡΘΩΣΗ (bug εντοπίστηκε - χρήστης ανέφερε: "τα αποτελέσματα των σαρώσεων χάνονται όταν
        // αλλάζω καρτέλα") - κάθε αλλαγή καρτέλας δημιουργεί ΝΕΟ OptimizationView (βλ.
        // MainWindow.ShowTabContent, σκόπιμο για να μη μένουν timers ζωντανοί στο παρασκήνιο - βλ.
        // ίδιο σχόλιο στο HomeView) - οι instance ObservableCollection ξεκινούσαν πάντα άδειες, άρα
        // τα αποτελέσματα μιας (συχνά αργής) σάρωσης χάνονταν αμέσως μόλις ο χρήστης άλλαζε καρτέλα
        // και ξαναγύριζε. Οι τρεις λίστες είναι πλέον static - ΤΟ ΙΔΙΟ session-lifetime αντικείμενο
        // επαναχρησιμοποιείται από κάθε νέο instance (ίδιο μοτίβο με το BloatwareView's
        // s_recommendedInstalledCache) - καμία αλλαγή χρειάζεται στον υπόλοιπο κώδικα του αρχείου,
        // αφού το Add/Remove/Clear στην ΙΔΙΑ συλλογή παραμένει ορατό στο επόμενο instance.
        private static readonly ObservableCollection<WingetUpdateRow> _updates = new();
        private readonly ObservableCollection<object> _unified = new();
        private static string _updateFilter = "all";

        /// <summary>Καθαρή λογική (χωρίς UI): η ενιαία λίστα για ένα φίλτρο (all/apps/windows/drivers).</summary>
        /// <summary>Καθαρή λογική: οι πραγματικοί κατασκευαστές όλων των αποτελεσμάτων (εφαρμογές winget: πρόθεμα του id· οδηγοί: κατασκευαστής/τίτλος).</summary>
        internal static List<string> VendorsOf(IEnumerable<WingetUpdateRow> apps, IEnumerable<WingetUpdateRow> windows, IEnumerable<UnifiedDriverRow> drivers) =>
            apps.Concat(windows).Select(r => r.Vendor).Concat(drivers.Select(d => d.Vendor))
                .Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v, StringComparer.OrdinalIgnoreCase).ToList();

        internal static List<object> BuildUnified(IEnumerable<WingetUpdateRow> apps, IEnumerable<WingetUpdateRow> windows, IEnumerable<UnifiedDriverRow> drivers, string filter, bool showPreview = true, string? vendor = null)
        {
            var list = new List<object>();
            void Group(string key, System.Collections.IEnumerable rows)
            {
                var items = rows.Cast<object>().ToList();
                if (items.Count == 0) return;
                list.Add(new UpdateGroupHeader(key, items.Count));   // διαχωριστής ανά κατηγορία μέσα στην ίδια λίστα
                list.AddRange(items);
            }
            bool V(string? v) => vendor == null || string.Equals(v, vendor, StringComparison.OrdinalIgnoreCase);
            if (filter is "all" or "apps") Group("Opt_FilterApps", apps.Where(a => V(a.Vendor)));
            if (filter is "all" or "windows") Group("Opt_FilterWindows", windows.Where(w => V(w.Vendor)));
            if (filter is "all" or "drivers") Group("Opt_FilterDrivers", drivers.Where(d => (showPreview || !d.IsPreview) && (vendor == null || string.Equals(d.Vendor, vendor, StringComparison.OrdinalIgnoreCase))));
            return list;
        }

        private void RebuildUnified()
        {
            if (_rebuilding) return;   // η αλλαγή των στοιχείων του ComboBox πυροδοτεί SelectionChanged
            _rebuilding = true;
            try { RebuildUnifiedCore(); } finally { _rebuilding = false; }
        }

        private void RebuildUnifiedCore()
        {
            _unified.Clear();
            var vendors = VendorsOf(_updates, _windowsUpdates, _driverUpdates);
            var selected = ComboVendor.SelectedIndex > 0 ? ComboVendor.SelectedItem as string : null;
            ComboVendor.Items.Clear();
            ComboVendor.Items.Add(LanguageService.T("Opt_AllVendors"));
            foreach (var v in vendors) ComboVendor.Items.Add(v!);
            ComboVendor.SelectedIndex = selected != null && vendors.Contains(selected) ? vendors.IndexOf(selected) + 1 : 0;
            var vendorFilter = ComboVendor.SelectedIndex > 0 ? ComboVendor.SelectedItem as string : null;
            foreach (var o in BuildUnified(_updates, _windowsUpdates, _driverUpdates, _updateFilter, ChkShowPreview.IsChecked == true, vendorFilter)) _unified.Add(o);
            var total = _updates.Count + _windowsUpdates.Count + _driverUpdates.Count;
            ApplyGearUi();
            ChkSelectAll.Visibility = total > 0 ? Visibility.Visible : Visibility.Collapsed;
            ChipAll.Content = $"{LanguageService.T("Opt_FilterAll")} ({_updates.Count + _windowsUpdates.Count + _driverUpdates.Count})";
            ChipApps.Content = $"{LanguageService.T("Opt_FilterApps")} ({_updates.Count})";
            ChipWindows.Content = $"{LanguageService.T("Opt_FilterWindows")} ({_windowsUpdates.Count})";
            ChipDrivers.Content = $"{LanguageService.T("Opt_FilterDrivers")} ({_driverUpdates.Count})";
        }

        private bool _rebuilding;
        private void DriverFilter_Changed(object sender, RoutedEventArgs e) { if (ComboVendor != null && ChkShowPreview != null) RebuildUnified(); }

        private void UpdateFilter_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioButton { Tag: string tag }) return;
            _updateFilter = tag;
            if (_unified != null && ChipDrivers != null) RebuildUnified();
        }
        // 6.9.1: οι ενημερώσεις Windows (πηγή "windowsupdate") σε δικό τους πλαίσιο
        private static readonly ObservableCollection<WingetUpdateRow> _windowsUpdates = new();
        private static bool _appScanConfirmed, _windowsScanConfirmed;
        private static bool s_batchAppsConfirmed, s_batchDriversConfirmed;
        private static UpdateDeckOutcome s_deckOutcome;
        private static bool IsWindowsSource(WingetUpdate u) => string.Equals(u.Source, "windowsupdate", StringComparison.OrdinalIgnoreCase);
        private static readonly ObservableCollection<UnifiedDriverRow> _driverUpdates = new();
        private static readonly ObservableCollection<DriverStoreEntry> _driverStoreEntries = new();

        // Μικρά πεδία κατάστασης (κείμενο γραμμής κατάστασης, ορατότητα, κάρτες κατασκευαστή) που ΔΕΝ
        // ζουν μέσα σε κάποια από τις παραπάνω συλλογές, αλλά χάνονταν με τον ίδιο ακριβώς τρόπο - ίδιο
        // static-cache μοτίβο, αποκαθίστανται ρητά στον constructor.
        private static VendorScanResult? s_vendorCache;
        private static string? s_driverStoreStatusCache;

        // 6.5.3: ΜΙΑ σάρωση τη φορά και κατάσταση που επιβιώνει της αλλαγής καρτέλας (βλ. ScanState). Πριν, ένα νέο View έδειχνε το κουμπί
        // "ελεύθερο" ενώ η σάρωση του παλιού έτρεχε ακόμα: ο χρήστης "ξεκινούσε από την αρχή" και τα αποτελέσματα διπλασιάζονταν.
        internal static readonly ScanState AppScan = new();
        internal static readonly ScanState DriverScan = new();
        internal static readonly ScanState CombinedScan = new();
        internal static readonly ScanState SdioState = new();
        private static string? s_sdioPath, s_sdioLogDir;
        private static bool s_sdioDiscoveryComplete;
        private static System.Threading.CancellationTokenSource? s_sdioCts;
        private static SdioReadback? s_sdioReadback;
        private static System.Threading.CancellationTokenSource? s_combinedCts;
        private bool _driverWasBusy;

        // Δημόσια πρόσβαση μόνο-για-ανάγνωση στο ήδη υπάρχον cache (όχι νέο σκανάρισμα) - το
        // GamesMediaView το διαβάζει για το "ο οδηγός της κάρτας γραφικών είναι παλιός" hint, ΧΩΡΙΣ
        // να πυροδοτεί τη δική του (αργή, δικτυακή) σάρωση οδηγών κατασκευαστή σε άλλη καρτέλα.
        public static VendorScanResult? CachedVendorScan => s_vendorCache;

        public OptimizationView()
        {
            InitializeComponent();
            UpdateCommandDeck.SizeChanged += (_, _) => ApplyUpdateDeckLayout();
            Loaded += (_, _) =>
            {
                ThemeManager.Changed -= OnUpdateDeckChanged;
                ThemeManager.Changed += OnUpdateDeckChanged;
                UpdatesHubService.Changed -= OnUpdateDeckChanged;
                UpdatesHubService.Changed += OnUpdateDeckChanged;
                ApplyUpdateDeckLayout();
                RefreshUpdateDeckEvidence();
            };
            Unloaded += (_, _) =>
            {
                ThemeManager.Changed -= OnUpdateDeckChanged;
                UpdatesHubService.Changed -= OnUpdateDeckChanged;
            };
            // 6.9.1: ενιαία λίστα (εφαρμογές + Windows + οδηγοί) με φίλτρα· ανακατασκευάζεται όταν αλλάζει οποιαδήποτε από τις τρεις πηγές
            ListWingetUpdates.ItemsSource = _unified;
            // 6.9.6: οι static συλλογές αλλάζουν από όποιο νήμα· κάθε View ξαναχτίζει τη λίστα του στο ΔΙΚΟ ΤΟΥ dispatcher (παλιά View άλλου νήματος δεν σκάνε)
            // Rebuilding the complete list per collection notification is
            // quadratic for inventory bursts. Coalesce on the owning Dispatcher.
            int refreshQueued = 0;
            void OnResultsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
            {
                if (Dispatcher.HasShutdownStarted ||
                    System.Threading.Interlocked.Exchange(ref refreshQueued, 1) != 0) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    System.Threading.Interlocked.Exchange(ref refreshQueued, 0);
                    if (IsLoaded && ComboVendor.IsVisible) RebuildUnified();
                }), System.Windows.Threading.DispatcherPriority.Background);
            }
            ListDriverUpdates.ItemsSource = _driverUpdates;
            // Keep filesystem/PATH discovery out of every composite constructor.
            BtnInstallSdi.Visibility = Visibility.Collapsed;
            Loaded += (_, _) => { if (ComboVendor.IsVisible) _ = DiscoverSdioAsync(); };
            ListDriverStore.ItemsSource = _driverStoreEntries;

            BorderDriverResults.Visibility = Visibility.Collapsed;   // 6.9.1: οι οδηγοί εμφανίζονται στην ενιαία λίστα ενημερώσεων
            Loaded += (_, _) =>
            {
                if (!ComboVendor.IsVisible || s_vendorCache == null) return;
                PanelVendorExtraButtons.Children.Clear();
                ShowVendorExtras(s_vendorCache);
            };
            _driverWasBusy = DriverScan.Busy;
            ApplyAppScanUi();
            ApplyDriverScanUi();
            Loaded += (_, _) =>
            {
                _updates.CollectionChanged -= OnResultsChanged;
                _windowsUpdates.CollectionChanged -= OnResultsChanged;
                _driverUpdates.CollectionChanged -= OnResultsChanged;
                _updates.CollectionChanged += OnResultsChanged;
                _windowsUpdates.CollectionChanged += OnResultsChanged;
                _driverUpdates.CollectionChanged += OnResultsChanged;
                AppScan.Changed -= OnAppScanChanged;
                DriverScan.Changed -= OnDriverScanChanged;
                AppScan.Changed += OnAppScanChanged;
                DriverScan.Changed += OnDriverScanChanged;
                CombinedScan.Changed -= OnAppScanChanged;
                CombinedScan.Changed += OnAppScanChanged;
                SdioState.Changed -= OnAppScanChanged;
                SdioState.Changed += OnAppScanChanged;
                if (ComboVendor.IsVisible) RebuildUnified();
                ApplyAppScanUi();
                ApplyDriverScanUi();
            };
            Unloaded += (_, _) =>
            {
                _updates.CollectionChanged -= OnResultsChanged;
                _windowsUpdates.CollectionChanged -= OnResultsChanged;
                _driverUpdates.CollectionChanged -= OnResultsChanged;
                AppScan.Changed -= OnAppScanChanged;
                DriverScan.Changed -= OnDriverScanChanged;
                CombinedScan.Changed -= OnAppScanChanged;
                SdioState.Changed -= OnAppScanChanged;
                // The shared recheck requirement survives navigation and language rebuilds.
            };
            if (s_driverStoreStatusCache != null) TxtDriverStoreStatus.Text = s_driverStoreStatusCache;

            ToggleScheduledMaintenance.IsChecked = AppSettingsService.Current.ScheduledMaintenanceEnabled;
            UpdateScheduledMaintenanceStatusText();
            Loaded += (_, _) => { if (ToggleScheduledMaintenance.IsVisible) _ = RefreshScheduledMaintenanceStatusAsync(); };
            ToggleScheduledMaintenance.IsVisibleChanged += (_, e) =>
            {
                if (e.NewValue is true && IsLoaded) _ = RefreshScheduledMaintenanceStatusAsync();
            };
            ToggleAutoGamingMode.IsChecked = AppSettingsService.Current.AutoGamingModeEnabled;
            ToggleNightlyUpdates.IsChecked = AppSettingsService.Current.NightlyUpdatesEnabled;
            ToggleNightlyWindowsUpdates.IsChecked = AppSettingsService.Current.NightlyWindowsUpdates;
            // ΔΙΟΡΘΩΣΗ (έλεγχος ορθής λειτουργίας): οι διακόπτες Office/Gaming Mode δεν αρχικοποιούνταν ΠΟΤΕ - κάθε εναλλαγή
            // καρτέλας ξαναχτίζει το view, άρα ένα ενεργό Gaming Mode εμφανιζόταν ξανά ως "κλειστό" ενώ τα Windows έμεναν σε αυτό.
            ToggleOfficeMode.IsChecked = AppSettingsService.Current.OfficeModeActive;
            ToggleGamingMode.IsChecked = AppSettingsService.Current.GamingModeActive;
            ChkGamingFreeRam.IsChecked = AppSettingsService.Current.GamingModeFreeRam;

            // ΝΕΟ - ROADMAP.md REQ-570-03 - βλ. σχόλιο στο TweakService.IsUltimatePerformanceActive.
            // Off the UI thread (spawns powercfg.exe) - ίδιο μοτίβο με τις υπόλοιπες αργές
            // αρχικοποιήσεις κατάστασης σε αυτή την εφαρμογή.
            Loaded += (_, _) => { if (ToggleUltimatePerformance.IsVisible) _ = InitUltimatePerformanceToggleAsync(); };
            Loaded += (_, _) => { if (ToggleUltimatePerformance.IsVisible) _ = RefreshPowerStateAsync(); };
        }

        private async Task InitUltimatePerformanceToggleAsync()
        {
            // Prevent a user click from racing the initial native readback.
            ToggleUltimatePerformance.IsEnabled = false;
            try
            {
                var isOn = await Task.Run(TweakService.IsUltimatePerformanceActive);
                if (IsLoaded && ToggleUltimatePerformance.IsVisible)
                    ToggleUltimatePerformance.IsChecked = isOn;
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Power scheme query: " + ex.GetType().Name); }
            finally { ToggleUltimatePerformance.IsEnabled = true; }
        }

        // ΝΕΟ - ROADMAP.md REQ-570-03 - ίδιες μέθοδοι με το πρώην tweak (TweakService.
        // UltimatePerformanceOn/Off), απλώς καλούνται πλέον απευθείας από εδώ αντί μέσω SimpleTweak.
        private async void ToggleUltimatePerformance_Click(object sender, RoutedEventArgs e)
        {
            var isOn = ToggleUltimatePerformance.IsChecked == true;
            ToggleUltimatePerformance.IsEnabled = false;
            try
            {
                // Εκτός UI thread: καλεί πολλές φορές το powercfg.exe σύγχρονα (πάγωνε το παράθυρο).
                await Task.Run(() => { if (isOn) TweakService.UltimatePerformanceOn(); else TweakService.UltimatePerformanceOff(); });
                // Ο διακόπτης αντικατοπτρίζει την ΠΡΑΓΜΑΤΙΚΗ κατάσταση (το template μπορεί να λείπει σε κάποια builds).
                ToggleUltimatePerformance.IsChecked = await Task.Run(TweakService.IsUltimatePerformanceActive);
            }
            catch (Exception ex)
            {
                ToggleUltimatePerformance.IsChecked = await Task.Run(TweakService.IsUltimatePerformanceActive);
                StatusService.ReportParts(UserError.StatusParts(ex));
            }
            finally { ToggleUltimatePerformance.IsEnabled = true; }
            await RefreshPowerStateAsync();
        }

        // ΝΕΟ - roadmap "Αυτόματο Gaming Mode".
        private void ToggleAutoGamingMode_Click(object sender, RoutedEventArgs e)
        {
            var enabled = ToggleAutoGamingMode.IsChecked == true;
            AppSettingsService.Current.AutoGamingModeEnabled = enabled;
            AppSettingsService.Save();
            CoreFeatureLifecycle.Apply();
        }

        // ΝΕΟ - roadmap "Προγραμματισμένη συντήρηση".
        // Views are recreated when navigating. Serialize reads and edits
        // across instances; never leave an old view authorizing a second edit.
        private static readonly System.Threading.SemaphoreSlim ScheduledMaintenanceGate = new(1, 1);
        private bool _refreshingScheduledMaintenance;

        private void UpdateScheduledMaintenanceStatusText(bool? verified = null)
        {
            TxtScheduledMaintenanceStatus.Text = !AppSettingsService.Current.ScheduledMaintenanceEnabled
                ? ""
                : LanguageService.T(verified == true ? "Opt_ScheduledMaintenanceOnStatus"
                    : verified == false ? "Opt_ScheduledMaintenanceFailed" : "Health_ScanInProgress");
        }

        private async Task RefreshScheduledMaintenanceStatusAsync()
        {
            if (_refreshingScheduledMaintenance || !IsLoaded || !ToggleScheduledMaintenance.IsVisible) return;
            _refreshingScheduledMaintenance = true;
            ToggleScheduledMaintenance.IsEnabled = false;
            await ScheduledMaintenanceGate.WaitAsync();
            try
            {
                if (!IsLoaded || !ToggleScheduledMaintenance.IsVisible) return;
                var optedIn = AppSettingsService.Current.ScheduledMaintenanceEnabled;
                ToggleScheduledMaintenance.IsChecked = optedIn;
                UpdateScheduledMaintenanceStatusText();
                if (optedIn)
                {
                    bool verified = await AdvancedToolsService.VerifyScheduledMaintenanceAsync();
                    if (IsLoaded && ToggleScheduledMaintenance.IsVisible) UpdateScheduledMaintenanceStatusText(verified);
                }
            }
            finally
            {
                ScheduledMaintenanceGate.Release();
                _refreshingScheduledMaintenance = false;
                ToggleScheduledMaintenance.IsEnabled = true;
            }
        }

        private async void ToggleScheduledMaintenance_Click(object sender, RoutedEventArgs e)
        {
            var wantEnabled = ToggleScheduledMaintenance.IsChecked == true;
            if (!await ScheduledMaintenanceGate.WaitAsync(0))
            {
                ToggleScheduledMaintenance.IsChecked = AppSettingsService.Current.ScheduledMaintenanceEnabled;
                await RefreshScheduledMaintenanceStatusAsync();
                return;
            }
            ToggleScheduledMaintenance.IsEnabled = false;
            using var status = StatusService.BeginKeyScope("Ready");
            var previous = AppSettingsService.Current.ScheduledMaintenanceEnabled;
            bool ok = false;
            try
            {
                if (!wantEnabled)
                {
                    // Revoke the persisted opt-in first: an orphaned scheduled
                    // task must be unable to authorize unattended cleanup.
                    AppSettingsService.Current.ScheduledMaintenanceEnabled = false;
                    if (!AppSettingsService.TrySave())
                        AppSettingsService.Current.ScheduledMaintenanceEnabled = previous;
                    else ok = await AdvancedToolsService.SetScheduledMaintenanceAsync(false);
                }
                else if (await AdvancedToolsService.SetScheduledMaintenanceAsync(true))
                {
                    AppSettingsService.Current.ScheduledMaintenanceEnabled = true;
                    ok = AppSettingsService.TrySave();
                    if (!ok)
                    {
                        AppSettingsService.Current.ScheduledMaintenanceEnabled = previous;
                        if (!previous) await AdvancedToolsService.SetScheduledMaintenanceAsync(false);
                    }
                }
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Scheduled maintenance: " + ex.GetType().Name); }
            finally
            {
                ToggleScheduledMaintenance.IsChecked = AppSettingsService.Current.ScheduledMaintenanceEnabled;
                ToggleScheduledMaintenance.IsEnabled = true;
                UpdateScheduledMaintenanceStatusText(ok);
                if (!ok) TxtScheduledMaintenanceStatus.Text = LanguageService.T("Opt_ScheduledMaintenanceFailed");
                ScheduledMaintenanceGate.Release();
                status.EndKey(!ok ? "Opt_ScheduledMaintenanceFailed" : wantEnabled ? "Opt_ScheduledMaintenanceOnStatus" : "Sys_Disabled");
            }
            if (!ok)
                ThemedMessageBox.Show(LanguageService.T("Opt_ScheduledMaintenanceFailed"), LanguageService.T("Adv_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        // Πλέον καλεί το ΠΛΗΡΕΣ Office/Gaming Mode (Set-OfficeMode/Disable-OfficeMode κ.λπ. του
        // Optimizer.ps1) αντί για μόνο powercfg - βλ. PowerModeService.cs. Επανεκκίνηση Explorer
        // (Απενεργοποίηση και των δύο modes) προκαλεί σύντομο "τρεμόπαιγμα" της επιφάνειας εργασίας -
        // αναμενόμενο, ίδιο με το WinForms original.
        // Εκτός UI thread: τα Set/Disable Office/Gaming Mode τρέχουν πολλές εξωτερικές εντολές (powercfg, sc,
        // επανεκκίνηση Explorer, αναμονές) σύγχρονα — πάγωναν το παράθυρο για αρκετά δευτερόλεπτα στο κλικ.
        private async void ToggleOfficeMode_Click(object sender, RoutedEventArgs e)
        {
            var isOn = ToggleOfficeMode.IsChecked == true;
            var gamingWasOn = isOn && ToggleGamingMode.IsChecked == true;
            if (gamingWasOn) ToggleGamingMode.IsChecked = false;
            ToggleOfficeMode.IsEnabled = false;
            ToggleGamingMode.IsEnabled = false;
            StatusService.Scope? activity = null;
            try
            {
                if (isOn)
                {
                    activity = StatusService.BeginKeyScope("Opt_EnablingOfficeMode");
                    // ΔΙΟΡΘΩΣΗ: πριν, το Gaming Mode εμφανιζόταν "κλειστό" αλλά τα Windows έμεναν στις ρυθμίσεις του - τώρα απενεργοποιείται πραγματικά.
                    if (await RestoreGuardService.EnsureRecentAsync() == RestoreGuardResult.Failed)
                        throw new InvalidOperationException(LanguageService.T("Health_DeletePartialFailed"));
                    await PowerModeService.ApplyManualProfileAsync("Office", true);
                    TxtGamingModeStatus.Text = "";
                    activity.EndKey("Opt_OfficeModeEnabled");
                }
                else
                {
                    activity = StatusService.BeginKeyScope("Opt_DisablingOfficeMode");
                    await PowerModeService.ApplyManualProfileAsync("Office", false);
                    activity.EndKey("Opt_OfficeModeDisabled");
                }
            }
            catch (Exception ex)
            {
                activity?.Dispose();
                await RecoverManualProfileUiAsync(ex);
            }
            finally { activity?.Dispose(); ToggleOfficeMode.IsEnabled = true; ToggleGamingMode.IsEnabled = true; }
            await RefreshPowerStateAsync();
        }

        private async void ToggleGamingMode_Click(object sender, RoutedEventArgs e)
        {
            var isOn = ToggleGamingMode.IsChecked == true;
            ToggleGamingMode.IsEnabled = false;
            ToggleOfficeMode.IsEnabled = false;
            StatusService.Scope? activity = null;
            try
            {
                if (isOn)
                {
                    var officeWasOn = ToggleOfficeMode.IsChecked == true;
                    if (officeWasOn) ToggleOfficeMode.IsChecked = false;
                    activity = StatusService.BeginKeyScope("Opt_EnablingGamingMode");

                    // Το Gaming Mode αλλάζει ρυθμίσεις συστήματος (registry, πλάνο ενέργειας) - ίδια προστασία με τις άλλες μαζικές ενέργειες.
                    var guard = await RestoreGuardService.EnsureRecentAsync();
                    if (guard == RestoreGuardResult.Failed)
                        throw new InvalidOperationException(LanguageService.T("Health_DeletePartialFailed"));
                    await PowerModeService.ApplyManualProfileAsync("Gaming", true);
                    ChangeJournalService.Record(LanguageService.T("Optimization_GamingMode") + ": " + LanguageService.T("Journal_On"),
                        new Func<Task>(() => PowerModeService.ApplyManualProfileAsync("Gaming", false)));
                    TxtGamingModeStatus.Text = guard == RestoreGuardResult.Created ? LanguageService.T("Opt_RestorePointCreated") : "";
                    if (AppSettingsService.Current.GamingModeFreeRam) await FreeRamAsync();
                    activity.EndKey("Opt_GamingModeEnabled");
                }
                else
                {
                    activity = StatusService.BeginKeyScope("Opt_DisablingGamingMode");
                    await PowerModeService.ApplyManualProfileAsync("Gaming", false);
                    TxtGamingModeStatus.Text = "";
                    activity.EndKey("Opt_GamingModeDisabled");
                }
            }
            catch (Exception ex)
            {
                activity?.Dispose();
                await RecoverManualProfileUiAsync(ex);
            }
            finally { activity?.Dispose(); ToggleGamingMode.IsEnabled = true; ToggleOfficeMode.IsEnabled = true; }
            await RefreshPowerStateAsync();
        }

        // The journals are the record of what was changed; the switches alone cannot show an
        // interrupted activation or a plan changed outside GearWin.
        private async Task RefreshPowerStateAsync()
        {
            try
            {
                var status = await Task.Run(PowerRestore.Read);
                PanelPowerRestore.Visibility = status.CanRestore ? Visibility.Visible : Visibility.Collapsed;
                var mode = status.Mode == "Office" ? LanguageService.T("Optimization_OfficeMode") : LanguageService.T("Optimization_GamingMode");
                var lines = new System.Collections.Generic.List<string>();
                if (status.State == PowerProfileState.Active) lines.Add(string.Format(LanguageService.T("Pwr_StateActive"), mode));
                if (status.State == PowerProfileState.Interrupted) lines.Add(string.Format(LanguageService.T("Pwr_StateInterrupted"), mode));
                if (status.State == PowerProfileState.Changed) lines.Add(string.Format(LanguageService.T("Pwr_StateChanged"), mode));
                if (status.UltimateOwnsPlan) lines.Add(LanguageService.T("Pwr_StateUltimate"));
                TxtPowerState.Text = string.Join("\n", lines);
            }
            catch (Exception ex)
            {
                // Without protected storage (not elevated) there is nothing this process may restore.
                System.Diagnostics.Trace.TraceWarning("Power state: " + ex.Message);
                PanelPowerRestore.Visibility = Visibility.Collapsed;
            }
        }

        private async void BtnPowerRestore_Click(object sender, RoutedEventArgs e)
        {
            BtnPowerRestore.IsEnabled = false;
            using var activity = StatusService.BeginKeyScope("Pwr_Restore");
            try
            {
                var result = await PowerRestore.RestoreAsync();
                ToggleOfficeMode.IsChecked = AppSettingsService.Current.OfficeModeActive;
                ToggleGamingMode.IsChecked = AppSettingsService.Current.GamingModeActive;
                TxtGamingModeStatus.Text = "";
                if (result.Ultimate) ToggleUltimatePerformance.IsChecked = false;
                activity.EndKey(!result.Profile && !result.Ultimate ? "Mig_ResultUnconfirmed" :
                    result.KeptCurrentPlan ? "Pwr_RestoredKept" : "Pwr_Restored");
            }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); }
            finally { BtnPowerRestore.IsEnabled = true; }
            await RefreshPowerStateAsync();
        }

        private async Task RecoverManualProfileUiAsync(Exception failure)
        {
            try
            {
                var mode = await Task.Run(PowerModeService.ReadActiveProfile);
                AppSettingsService.Current.OfficeModeActive = mode == "Office";
                AppSettingsService.Current.GamingModeActive = mode == "Gaming";
                AppSettingsService.Save();
            }
            catch { /* retain last known state; original failure is still displayed */ }
            ToggleOfficeMode.IsChecked = AppSettingsService.Current.OfficeModeActive;
            ToggleGamingMode.IsChecked = AppSettingsService.Current.GamingModeActive;
            StatusService.ReportParts(UserError.StatusParts(failure));
        }

        private void ChkGamingFreeRam_Click(object sender, RoutedEventArgs e)
        {
            AppSettingsService.Current.GamingModeFreeRam = ChkGamingFreeRam.IsChecked == true;
            AppSettingsService.Save();
        }

        private async void BtnFreeRamNow_Click(object sender, RoutedEventArgs e)
        {
            BtnFreeRamNow.IsEnabled = false;
            try { await FreeRamAsync(); }
            finally { BtnFreeRamNow.IsEnabled = true; }
        }

        // Ελευθερώνει RAM (MemoryCleanerService) και δείχνει την ΠΡΑΓΜΑΤΙΚΗ μέτρηση ελεύθερης μνήμης πριν/μετά.
        private async Task FreeRamAsync()
        {
            using var activity = StatusService.BeginKeyScope("Opt_FreeingRam");
            try
            {
                var r = await MemoryCleanerService.CleanAsync();
                var result = MemoryCleanerService.DescribeParts(r);
                activity.EndParts(result);
                if (IsLoaded) TxtFreeRamResult.Text = StatusService.RenderParts(result);
            }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtFreeRamResult.Text = UserError.Text(ex); }
        }

        private void ToggleNightlyWindowsUpdates_Click(object sender, RoutedEventArgs e)
        {
            AppSettingsService.Current.NightlyWindowsUpdates = ToggleNightlyWindowsUpdates.IsChecked == true;
            AppSettingsService.Save();
        }

        private async void ToggleNightlyUpdates_Click(object sender, RoutedEventArgs e)
        {
            var enable = ToggleNightlyUpdates.IsChecked == true;
            ToggleNightlyUpdates.IsEnabled = false;
            try
            {
                var ok = await StatusService.RunOwnedAsync("Core_StartupChange", () => AutoUpdateService.SetEnabledAsync(enable));
                if (!ok)
                {
                    // Ειλικρινής επαναφορά του διακόπτη αντί για ψεύτικο "ενεργό" - ίδιο μοτίβο με την εκκίνηση με τα Windows.
                    ToggleNightlyUpdates.IsChecked = !enable;
                    TxtNightlyUpdatesStatus.Text = LanguageService.T(enable ? "Autostart_UnsafeLocation" : "Autostart_Failed");
                    return;
                }
                AppSettingsService.Current.NightlyUpdatesEnabled = enable;
                AppSettingsService.Save();
                TxtNightlyUpdatesStatus.Text = enable ? LanguageService.T("Opt_NightlyUpdatesOn") : "";
            }
            finally { ToggleNightlyUpdates.IsEnabled = true; }
        }

        private void BtnOpenGamesTab_Click(object sender, RoutedEventArgs e) => TrayIconService.OpenTab("GamesMedia");

        private void OnAppScanChanged() { if (Dispatcher.CheckAccess()) ApplyAppScanUi(); else Dispatcher.BeginInvoke(new Action(ApplyAppScanUi)); }

        private void ApplyAppScanUi()
        {
            var busy = AppScan.Busy;
            ProgressWinget.Visibility = busy || DriverScan.Busy || CombinedScan.Busy ? Visibility.Visible : Visibility.Collapsed;
            BtnScanWinget.SetScanning(busy && AppScan.Installing, AppScan.Installing && busy ? "Opt_InstallingCaps" : null);
            ApplyGearUi();
            BtnUpgradeSelected.IsEnabled = !busy && !DriverScan.Busy && !CombinedScan.Busy && !SdioState.Busy && !s_rescanPending;
            if (AppScan.Status != null) TxtWingetStatus.Text = AppScan.Status;
            var review = _updates.Count(r => r.Update.ReviewOnly);
            TxtUpdateReviewSummary.Text = review > 0 ? $"{review} · " + LanguageService.T("Mig_ResultUnconfirmed") : "";
            UpdateReviewSummaryPanel.Visibility = review > 0 ? Visibility.Visible : Visibility.Collapsed;
            RefreshUnifiedCancellation();
        }

        // 6.9.3: το κουμπί με το γρανάζι δείχνει «σάρωση σε εξέλιξη» για κάθε σάρωση (εφαρμογές/Windows ή οδηγοί)
        private void OnUpdateDeckChanged()
        {
            if (!Dispatcher.CheckAccess())
            {
                if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(OnUpdateDeckChanged));
                return;
            }
            if (!IsLoaded) return;
            ApplyUpdateDeckLayout();
            RefreshUpdateDeckEvidence();
        }

        internal static (double Dial, bool Stacked, int Columns) UpdateDeckMetrics(UpdateDeckDesign design, double width, bool results)
        {
            bool narrow = !double.IsFinite(width) || width < 520;
            return design switch
            {
                UpdateDeckDesign.Orbit => (results ? 176 : 218, narrow, 2),
                UpdateDeckDesign.Command => (168, narrow, 2),
                _ => (190, true, width >= 600 ? 4 : 2)
            };
        }

        private void ApplyUpdateDeckLayout()
        {
            var design = SkinCatalog.UpdateDeck(ThemeManager.CurrentPair.DisplayName);
            var (dial, stacked, columns) = UpdateDeckMetrics(design, UpdateCommandDeck.ActualWidth,
                !UpdateWorkBusy && (_updates.Count + _windowsUpdates.Count + _driverUpdates.Count > 0));
            UpdateDialHost.Width = UpdateDialHost.Height = dial;
            UpdateDialColumn.Width = stacked ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            UpdateInfoColumn.Width = stacked ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            Grid.SetRow(UpdateDeckInfo, stacked ? 1 : 0);
            Grid.SetColumn(UpdateDeckInfo, stacked ? 0 : 1);
            UpdateDeckInfo.Margin = stacked ? new Thickness(0, 6, 0, 0) : new Thickness(12, 4, 0, 4);
            UpdateProviderCards.Columns = columns;
            BtnScanDrivers.SetPresentation(design);
            BtnScanWinget.SetPresentation(design);
        }

        private void RefreshUpdateDeckEvidence()
        {
            // Counts are observations, never a fabricated live percentage or phase.
            string Count(int? value) => value.HasValue ? value.Value.ToString() : "—";
            bool busy = UpdateWorkBusy;
            var outcome = UpdateDeckOutcomePolicy.Visible(s_deckOutcome, busy,
                _updates.Count + _windowsUpdates.Count + _driverUpdates.Count,
                UpdatesHubService.AppUpdatesAvailable, UpdatesHubService.WindowsUpdatesAvailable,
                UpdatesHubService.DriverUpdatesAvailable);
            BtnScanDrivers.SetOutcome(outcome);
            BtnScanWinget.SetOutcome(outcome);
            var outcomeKey = UpdateDeckOutcomePolicy.LabelKey(outcome);
            TxtDeckOutcome.Text = outcomeKey == null ? "" : LanguageService.T(outcomeKey);
            TxtDeckOutcome.Visibility = outcomeKey == null ? Visibility.Collapsed : Visibility.Visible;
            TxtDeckWindows.Text = busy ? "—" : Count(UpdatesHubService.WindowsUpdatesAvailable);
            TxtDeckApps.Text = busy ? "—" : Count(UpdatesHubService.AppUpdatesAvailable);
            TxtDeckDrivers.Text = busy ? "—" : Count(UpdatesHubService.DriverUpdatesAvailable);
            TxtDeckWindows.ToolTip = UpdatesHubService.WindowsLastSuccess?.ToString("g");
            TxtDeckApps.ToolTip = UpdatesHubService.AppLastSuccess?.ToString("g");
            TxtDeckDrivers.ToolTip = UpdatesHubService.DriverLastSuccess?.ToString("g");
            TxtDeckSdio.Text = s_sdioPath != null ? LanguageService.T("Suite_InstalledNoVer") :
                s_sdioDiscoveryComplete ? LanguageService.T("Suite_NotInstalled") : "—";
            TxtDeckSdio.ToolTip = SdioState.Status ?? (s_sdioPath != null ? s_sdioPath : s_sdioDiscoveryComplete
                ? LanguageService.T("Opt_SdioNotInstalled") : LanguageService.T("Opt_Unknown"));
        }

        private void ApplyGearUi()
        {
            RefreshRetryButton();
            var scanning = CombinedScan.Busy || DriverScan.Busy || (AppScan.Busy && !AppScan.Installing);
            var st = DecideActionButtons(_updates.Count + _windowsUpdates.Count + _driverUpdates.Count, scanning, AppScan.Busy && AppScan.Installing, s_rescanPending);
            _gearTip ??= BtnScanDrivers.ToolTip;
            BtnScanDrivers.ToolTip = s_rescanPending && !scanning ? LanguageService.T("Opt_Rescan") : _gearTip;
            BtnScanDrivers.SetScanning(scanning, s_rescanPending);
            BtnScanDrivers.Visibility = st.ScanVisible ? Visibility.Visible : Visibility.Collapsed;
            BtnScanDrivers.IsEnabled = st.ScanEnabled && !SdioState.Busy;
            BtnScanWinget.Visibility = st.UpdateVisible ? Visibility.Visible : Visibility.Collapsed;
            BtnScanWinget.IsEnabled = st.UpdateEnabled && !SdioState.Busy;
            BtnUpgradeSelected.IsEnabled = !scanning && !AppScan.Busy && !SdioState.Busy && !s_rescanPending;
            BtnCheckMsStore.IsEnabled = !scanning && !AppScan.Busy && !SdioState.Busy;
            RefreshSdioUi();
            RefreshUnifiedCancellation();
            ApplyUpdateDeckLayout();
            RefreshUpdateDeckEvidence();
        }

        // 6.9.6: ΕΝΑ κουμπί τη φορά - πριν/χωρίς αποτελέσματα μόνο «Σάρωση» (γρανάζι)· με λίστα αποτελεσμάτων μόνο «Ενημέρωση»· κατά τη σάρωση μόνο το
        // γρανάζι (σε πρόοδο)· κατά την ενημέρωση μόνο η «Ενημέρωση» (σε πρόοδο, ανενεργή). Καθαρή συνάρτηση, δοκιμάζεται σε κάθε κατάσταση.
        internal readonly record struct ActionButtonState(bool ScanVisible, bool ScanEnabled, bool UpdateVisible, bool UpdateEnabled);

        // A post-mutation recheck survives navigation and clears only after a fully confirmed combined scan.
        internal static ActionButtonState DecideActionButtons(int resultCount, bool scanning, bool installing, bool rescan = false)
        {
            if (scanning) return new(true, false, false, false);
            if (installing) return new(false, false, true, false);
            if (rescan) return new(true, true, false, false);
            return resultCount > 0 ? new(false, false, true, true) : new(true, true, false, false);
        }

        private static bool s_rescanPending;

        // Once a mutation pathway is invoked its outcome can become uncertain
        // even if the provider throws. Never retain earlier driver counts.
        private static void BeginUnconfirmedDriverMutation()
        {
            s_rescanPending = true;
            s_deckOutcome = UpdateDeckOutcome.Partial;
            UpdatesHubService.ReportDriverScan(null);
        }
        private object? _gearTip;

        private void OnDriverScanChanged() { if (Dispatcher.CheckAccess()) ApplyDriverScanUi(); else Dispatcher.BeginInvoke(new Action(ApplyDriverScanUi)); }

        private void ApplyDriverScanUi()
        {
            var busy = DriverScan.Busy;
            ApplyGearUi();
            BtnCancelDriverScan.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            ProgressWinget.Visibility = AppScan.Busy || busy || CombinedScan.Busy ? Visibility.Visible : Visibility.Collapsed;
            RefreshUnifiedCancellation();
            if (DriverScan.Status is string driverStatus)
            {
                TxtDriverStatus.Text = driverStatus;
                TxtUnifiedDriverStatus.Text = LanguageService.T("Opt_FilterDrivers") + ": " + driverStatus;
                TxtUnifiedDriverStatus.Visibility = Visibility.Visible;
            }
            BorderDriverResults.Visibility = Visibility.Collapsed;
            // Όταν τελειώνει μια σάρωση που ξεκίνησε από ΑΛΛΟ (πλέον κλειστό) View, οι έξτρα κάρτες κατασκευαστή πρέπει να εμφανιστούν εδώ.
            if (_driverWasBusy && !busy && s_vendorCache != null && ComboVendor.IsVisible)
            {
                TxtVendorExtra.Text = "";
                PanelVendorExtraButtons.Children.Clear();
                ShowVendorExtras(s_vendorCache);
            }
            _driverWasBusy = busy;
        }

        // Μία σάρωση τη φορά, από όποιο View κι αν πατηθεί το κουμπί (βλ. ScanState). Η νέα λίστα αντικαθιστά την παλιά ΜΟΝΟ όταν
        // ολοκληρωθεί και χωρίς διπλότυπα (ίδια πηγή + ίδιο id), ώστε ούτε μια πολύ γρήγορη διπλή πάτηση ούτε δύο πηγές να τα δείξουν δύο φορές.
        private async void BtnScanWinget_Click(object sender, RoutedEventArgs e)
        {
            if (SdioState.Busy || CombinedScan.Busy || DriverScan.Busy) return;
            await ScanAppsAsync(default);
        }

        private async Task ScanAppsAsync(System.Threading.CancellationToken batchToken)
        {
            if (batchToken.IsCancellationRequested || !AppScan.TryBegin()) return;
            s_deckOutcome = UpdateDeckOutcome.None;
            s_batchAppsConfirmed = false;
            SetBusy(true);
            AppScan.SetStatusParts(StatusService.Part.Key("Opt_ScanInProgress"));

            // ΔΙΟΡΘΩΣΗ - roadmap "Καμία επαναφορά progress bar σε exception": χωρίς try/finally, μια
            // εξαίρεση μέσα στο ScanAsync άφηνε το ProgressWinget μόνιμα ορατό και τα κουμπιά μόνιμα
            // απενεργοποιημένα (το μόνο "δίχτυ ασφαλείας" ήταν το καθολικό DispatcherUnhandledException).
            try
            {
                _scanCts = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(batchToken);
                _scanCts.CancelAfter(TimeSpan.FromMinutes(8));
                RefreshUnifiedCancellation();
                var evidence = await WingetService.ScanWithEvidenceAsync(_scanCts.Token, includeWindows: true, priority: CorePriority.User);
                _scanCts.Token.ThrowIfCancellationRequested();
                ReplaceUpdates(evidence.Rows);
                _appScanConfirmed = evidence.AppSourcesConfirmed;
                _windowsScanConfirmed = evidence.WindowsConfirmed;

                var count = _updates.Count + _windowsUpdates.Count;
                var result = new List<StatusService.Part>();
                if (!_appScanConfirmed || !_windowsScanConfirmed)
                    result.Add(StatusService.Part.Format("Opt_PartialScanFound", count.ToString()));
                else if (count == 0) result.Add(StatusService.Part.Key("Opt_NoUpdatesFound"));
                else
                {
                    result.Add(StatusService.Part.Key("Opt_UpdatesFoundPrefix"));
                    result.Add(StatusService.Part.Literal(count.ToString()));
                    result.Add(StatusService.Part.Key("Opt_UpdatesFoundSuffix"));
                }
                result.Add(StatusService.Part.Literal(" · "));
                result.Add(StatusService.Part.Format("Opt_LastScanned", DateTime.Now.ToString("HH:mm:ss")));
                if (evidence.ComComparison is { } com)
                    result.Add(StatusService.Part.Literal($" · COM ∩ CLI: {com.Matched} · CLI − COM: {com.CliOnly} · COM − CLI: {com.ComOnly} · ≠: {com.Conflicts}"));
                else
                    result.Add(StatusService.Part.Literal(" · COM ∩ CLI: —"));
                AppScan.SetStatusParts(result.ToArray());
                _updateActivity?.EndParts(result);
                UpdatesHubService.ReportAppScan(_appScanConfirmed ? _updates.Count : null);
                UpdatesHubService.ReportWindowsUpdateScan(_windowsScanConfirmed ? evidence.WindowsRequiredCount : null);
                RefreshIgnoredButton();
                s_batchAppsConfirmed = _appScanConfirmed && _windowsScanConfirmed;
            }
            catch (OperationCanceledException)
            {
                _appScanConfirmed = _windowsScanConfirmed = false;
                UpdatesHubService.ReportAppScan(null);
                UpdatesHubService.ReportWindowsUpdateScan(null);
                AppScan.SetStatusParts(StatusService.Part.Key("Health_ToolCancelled"));
                _updateActivity?.EndKey("Health_ToolCancelled");
            }
            catch (Exception ex)
            {
                _appScanConfirmed = _windowsScanConfirmed = false;
                UpdatesHubService.ReportAppScan(null);
                UpdatesHubService.ReportWindowsUpdateScan(null);
                var parts = UserError.StatusParts(ex, "Opt_ScanFailed");
                AppScan.SetStatusParts(parts);
                _updateActivity?.EndParts(parts);
            }
            finally
            {
                _scanCts?.Dispose(); _scanCts = null;
                SetBusy(false);
                AppScan.End();
                RefreshUnifiedCancellation();
            }
        }

        private static System.Threading.CancellationTokenSource? _scanCts;
        private static System.Threading.CancellationTokenSource? s_installCts;
        private void RefreshUnifiedCancellation()
        {
            var owner = s_installCts ?? s_combinedCts ?? _scanCts ?? s_driverCts;
            BtnCancelAppScan.Visibility = owner != null ? Visibility.Visible : Visibility.Collapsed;
            BtnCancelAppScan.IsEnabled = owner != null && !owner.IsCancellationRequested;
        }

        private void BtnCancelAppScan_Click(object sender, RoutedEventArgs e)
        {
            // Batch cancellation also prevents the next provider from starting.
            // Installation cancellation stops before the next item, not active servicing.
            if (s_installCts != null) s_installCts.Cancel();
            else { s_combinedCts?.Cancel(); _scanCts?.Cancel(); s_driverCts?.Cancel(); }
            RefreshUnifiedCancellation();
        }

        // 6.9.1: λίστα «αγνόησης» ενημερώσεων (πηγή|id) που ο χρήστης δεν θέλει να βλέπει.
        internal static string IgnoreKey(WingetUpdate u) => (u.Source ?? "") + "|" + u.Id;
        private static readonly List<WingetUpdateRow> _ignoredRows = new();

        private void RefreshIgnoredButton()
        {
            BtnIgnored.Content = string.Format(LanguageService.T("Opt_IgnoredButton"), _ignoredRows.Count);
            BtnIgnored.Visibility = _ignoredRows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BtnIgnoreUpdate_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: WingetUpdateRow row } || row.Update.ReviewOnly) return;
            var key = IgnoreKey(row.Update);
            if (!AppSettingsService.Current.IgnoredUpdates.Contains(key, StringComparer.OrdinalIgnoreCase)) AppSettingsService.Current.IgnoredUpdates.Add(key);
            AppSettingsService.Save();
            _updates.Remove(row);
            _ignoredRows.Add(row);
            UpdatesHubService.ReportAppCountChanged(_appScanConfirmed ? _updates.Count : null);
            RefreshIgnoredButton();
        }

        private void BtnIgnored_Click(object sender, RoutedEventArgs e)
        {
            var names = string.Join("\n", _ignoredRows.Take(15).Select(r => "• " + r.Update.Name)) + (_ignoredRows.Count > 15 ? "\n…" : "");
            if (ThemedMessageBox.Show(string.Format(LanguageService.T("Opt_IgnoredRestoreConfirm"), names), LanguageService.T("Opt_IgnoredButton").Replace("({0})", "").Trim(),
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            AppSettingsService.Current.IgnoredUpdates.Clear();
            AppSettingsService.Save();
            foreach (var r in _ignoredRows) _updates.Add(r);
            _ignoredRows.Clear();
            UpdatesHubService.ReportAppCountChanged(_appScanConfirmed ? _updates.Count : null);
            RefreshIgnoredButton();
        }

        internal static int UpdateCountForTests => _updates.Count;

        /// <summary>Καθαρή λογική (χωρίς UI): χωρίζει τα αποτελέσματα σε εφαρμογές / ενημερώσεις Windows / αγνοημένες (οι αγνοημένες αφορούν μόνο εφαρμογές).</summary>
        internal static (List<WingetUpdate> Apps, List<WingetUpdate> Windows, List<WingetUpdate> Ignored) SplitUpdates(IEnumerable<WingetUpdate> results, IEnumerable<string> ignoredKeys)
        {
            var ignored = new HashSet<string>(ignoredKeys, StringComparer.OrdinalIgnoreCase);
            var all = DeduplicateUpdates(results);
            var windows = all.Where(IsWindowsSource).ToList();
            var apps = all.Where(u => !IsWindowsSource(u)).ToList();
            return (apps.Where(u => !ignored.Contains(IgnoreKey(u))).ToList(), windows, apps.Where(u => ignored.Contains(IgnoreKey(u))).ToList());
        }

        private static void RemoveUpdateRow(WingetUpdateRow row)
        {
            if (!_updates.Remove(row)) _windowsUpdates.Remove(row);
            // 6.9.8: τα πεδία ενημερώσεων της Αρχικής ενημερώνονται και μετά από εγκατάσταση, όχι μόνο μετά από σάρωση
            UpdatesHubService.ReportAppCountChanged(!s_rescanPending && _appScanConfirmed ? _updates.Count : null);
            UpdatesHubService.ReportWindowsCountChanged(!s_rescanPending && _windowsScanConfirmed ? _windowsUpdates.Count(r => !r.Update.IsOptionalWindowsUpdate) : null);
        }

        /// <summary>Αντικαθιστά τη λίστα ενημερώσεων με τα νέα αποτελέσματα, χωρίς διπλότυπα (κλειδί: πηγή + id, χωρίς διάκριση πεζών-κεφαλαίων).</summary>
        internal static void ReplaceUpdates(IEnumerable<WingetUpdate> results)
        {
            var (apps, windows, ignoredUpdates) = SplitUpdates(results, AppSettingsService.Current.IgnoredUpdates);
            _ignoredRows.Clear();
            _ignoredRows.AddRange(ignoredUpdates.Select(u => new WingetUpdateRow(u)));
            _updates.Clear();
            foreach (var u in apps) _updates.Add(new WingetUpdateRow(u));
            _windowsUpdates.Clear();
            foreach (var u in windows) _windowsUpdates.Add(new WingetUpdateRow(u));
        }

        /// <summary>Καθαρή λογική (χωρίς UI): κρατά την πρώτη εμφάνιση κάθε πηγή+id, χωρίς διάκριση πεζών-κεφαλαίων, με την αρχική σειρά.</summary>
        internal static List<WingetUpdate> DeduplicateUpdates(IEnumerable<WingetUpdate> results)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<WingetUpdate>();
            foreach (var u in results)
                if (seen.Add((u.Source ?? "") + "|" + u.Id)) list.Add(u);
            return list;
        }

        // Rows of the last run that are still listed: failed, interrupted, never started or unconfirmed.
        private static List<string> s_unfinished = new();

        private static IEnumerable<WingetUpdateRow> AllUpdateRows => _updates.Concat(_windowsUpdates);

        private void RefreshRetryButton()
        {
            var count = UpdateSelection.Matching(s_unfinished, AllUpdateRows, _driverUpdates);
            BtnRetryUnfinished.Content = string.Format(LanguageService.T("Opt_RetryUnfinished"), count);
            BtnRetryUnfinished.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            BtnRetryUnfinished.IsEnabled = !s_rescanPending && !UpdateWorkBusy;
            // Selection buttons mean something only once there are results to tick.
            BtnSaveSelection.Visibility = BtnSelectSaved.Visibility =
                _updates.Count + _windowsUpdates.Count + _driverUpdates.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BtnRetryUnfinished_Click(object sender, RoutedEventArgs e)
        {
            if (UpdateWorkBusy || s_rescanPending) return;
            if (UpdateSelection.Apply(s_unfinished, AllUpdateRows, _driverUpdates) > 0) BtnUpgradeSelected_Click(sender, e);
            RefreshRetryButton();
        }

        private void BtnSaveSelection_Click(object sender, RoutedEventArgs e)
        {
            var keys = UpdateSelection.Selected(AllUpdateRows, _driverUpdates);
            if (keys.Count == 0) { StatusService.ReportKey("Opt_SelectionEmpty"); return; }
            AppSettingsService.Current.SavedUpdateSelection = keys;
            AppSettingsService.Save();
            StatusService.ReportFormat("Opt_SelectionSaved", keys.Count.ToString());
        }

        private void BtnSelectSaved_Click(object sender, RoutedEventArgs e)
        {
            if (SdioState.Busy || CombinedScan.Busy || AppScan.Busy || DriverScan.Busy) return;
            var saved = AppSettingsService.Current.SavedUpdateSelection ?? new();
            if (saved.Count == 0) { StatusService.ReportKey("Opt_SelectionEmpty"); return; }
            StatusService.ReportFormat("Opt_SelectionApplied", UpdateSelection.Apply(saved, AllUpdateRows, _driverUpdates).ToString());
        }

        private void BtnCheckMsStore_Click(object sender, RoutedEventArgs e)
        {
            // Use the ordinary cancellable in-app scan; do not silently open
            // the Store or initiate a separate bulk update.
            if (SdioState.Busy || CombinedScan.Busy || AppScan.Busy || DriverScan.Busy) return;
            BtnScanWinget_Click(sender, e);
        }

        private void ChkSelectAll_Click(object sender, RoutedEventArgs e)
        {
            var selectAll = ChkSelectAll.IsChecked == true;
            foreach (var row in _updates.Concat(_windowsUpdates)) row.IsSelected = selectAll && row.CanSelect;
            foreach (var d in _driverUpdates.Where(x => x.CanSelect)) d.IsSelected = selectAll;
        }

        // ΝΕΟ (χρήστης ανέφερε: "δεν βγαίνει κανένα μήνυμα επιτυχούς εγκατάστασης, ελέγξτο, pop-up ή
        // γραμμή κατάστασης"): τώρα υπάρχουν ΚΑΙ τα δύο - η γραμμή κατάστασης της κάρτας δείχνει
        // αριθμό επιτυχιών/αποτυχιών, ΚΑΙ ένα MessageBox συνοψίζει το αποτέλεσμα στο τέλος (η
        // WingetService.UpgradeAsync ελέγχει πλέον το πραγματικό exit code, βλ. εκεί - πριν πάντα
        // επέστρεφε "επιτυχία" εκτός αν πετάγονταν exception, ΣΧΕΔΟΝ ΠΟΤΕ, άρα μια πραγματική αποτυχία
        // δεν θα αναφερόταν ποτέ).
        // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη - ROADMAP.md REQ-570-01: "οι ενημερώσεις λογισμικού βγάζουν
        // pop-up εγκατάστασης χωρίς να έχουν εγκατασταθεί") - εντοπίστηκε η πραγματική αιτία: για
        // πηγή "msstore", το GetUpgradeCommandForSource απλώς ΑΝΟΙΓΕΙ τη σελίδα Downloads & Updates
        // του Store (καμία CLI δυνατότητα υπάρχει για σιωπηλή εγκατάσταση συγκεκριμένου Store app) -
        // το "cmd /c start ms-windows-store://..." επιστρέφει exit code 0 ΣΧΕΔΟΝ ΑΜΕΣΩΣ μόλις ανοίξει
        // το URL, πολύ ΠΡΙΝ προλάβει να ξεκινήσει (πόσο μάλλον να ολοκληρωθεί) η πραγματική ενημέρωση
        // μέσα στο Store. Πριν, αυτό μετρούσε ΠΑΝΤΑ ως "επιτυχία" - ψευδές. Τα msstore στοιχεία τώρα
        // ΞΕΧΩΡΙΖΟΥΝ σε δικό τους μήνυμα ("άνοιξαν στο Store"), ΔΕΝ αφαιρούνται από τη λίστα (δεν είναι
        // γνωστό αν πράγματι ενημερώθηκαν) και ΔΕΝ μετρούν ως επιτυχία/αποτυχία - ίδιο πνεύμα
        // ειλικρίνειας με τις υπόλοιπες "μόνο ό,τι πραγματικά επιβεβαιώθηκε" ενδείξεις της εφαρμογής.
        private async void BtnUpgradeSelected_Click(object sender, RoutedEventArgs e)
        {
            if (UpdateWorkBusy || s_rescanPending) return;
            var selected = _updates.Concat(_windowsUpdates).Where(u => u.IsSelected && u.CanSelect).ToList();
            var selectedDrivers = _driverUpdates.Where(d => d.IsSelected && d.CanSelect).ToList();
            if (selected.Count == 0 && selectedDrivers.Count == 0) return;
            var admitted = UpdateSelection.Selected(AllUpdateRows, _driverUpdates).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (selected.Any(r => !admitted.Contains(UpdateSelection.Key(r))) ||
                selectedDrivers.Any(r => !admitted.Contains(UpdateSelection.Key(r))))
            {
                ThemedMessageBox.Show(LanguageService.T("Adv_OpNotConfirmed"), LanguageService.T("DryRun_Title"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Provider groups are separately reviewed, in the actual order
            // of execution. Declining a group never widens the remaining set.
            bool Review(string group, string risk, IEnumerable<string> names)
            {
                var rows = names.ToArray();
                if (rows.Length == 0) return true;
                var text = LanguageService.T(group) + ": " + rows.Length + "\n\n" +
                    string.Join(Environment.NewLine, rows.Take(30).Select(n => "• " + n));
                if (rows.Length > 30) text += "\n" + string.Format(LanguageService.T("UpdatePlan_More"), rows.Length - 30);
                return ThemedMessageBox.Show(text + "\n\n" + LanguageService.T(risk) + "\n\n" +
                    LanguageService.T("DryRun_Footer"), LanguageService.T("DryRun_Title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
            }
            if (!Review("Opt_FilterApps", "UpdatePlan_AppsRisk", selected.Where(r => !IsWindowsSource(r.Update)).Select(r => r.Update.Name)))
                selected.RemoveAll(r => !IsWindowsSource(r.Update));
            if (!Review("Opt_FilterWindows", "UpdatePlan_WindowsRisk", selected.Where(r => IsWindowsSource(r.Update)).Select(r => r.Update.Name)))
                selected.RemoveAll(r => IsWindowsSource(r.Update));
            if (!Review("Opt_FilterDrivers", "UpdatePlan_DriversRisk", selectedDrivers.Select(r => r.Title)))
                selectedDrivers.Clear();
            if (selected.Count == 0 && selectedDrivers.Count == 0) return;
            int selWindows = selected.Count(r => IsWindowsSource(r.Update));
            var groups = new[] { (Key: "Opt_FilterApps", Count: selected.Count - selWindows),
                (Key: "Opt_FilterWindows", Count: selWindows), (Key: "Opt_FilterDrivers", Count: selectedDrivers.Count) };
            string sequence = string.Join(Environment.NewLine, groups.Where(g => g.Count > 0)
                .Select((g, index) => $"{index + 1}. {LanguageService.T(g.Key)}: {g.Count}"));
            if (ThemedMessageBox.Show(LanguageService.T("UpdatePlan_Sequence") + "\n\n" + sequence + "\n\n" +
                    LanguageService.T("DryRun_Footer"), LanguageService.T("DryRun_Title"), MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            // Native Store and WinGet routes are always preferred. Opening the Store
            // is a separate consent, never a hidden consequence of the update button.
            bool allowStoreUi = false;
            if (selected.Any(r => string.Equals(r.Update.Source, "msstore", StringComparison.OrdinalIgnoreCase)))
                allowStoreUi = ThemedMessageBox.Show(
                    LanguageService.T("Opt_StoreFallbackConsent"),
                    "Microsoft Store", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            // Revalidate exact still-selectable offers after the modal previews.
            var currentOffers = UpdateSelection.Selected(AllUpdateRows, _driverUpdates).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (UpdateWorkBusy || s_rescanPending ||
                selected.Any(r => !AllUpdateRows.Contains(r) || !currentOffers.Contains(UpdateSelection.Key(r))) ||
                selectedDrivers.Any(r => !_driverUpdates.Contains(r) || !currentOffers.Contains(UpdateSelection.Key(r)))) return;
            s_deckOutcome = UpdateDeckOutcome.None;
            if (!AppScan.TryBegin(installing: true)) return;
            using var installCts = new System.Threading.CancellationTokenSource();
            s_installCts = installCts;
            BtnCancelAppScan.IsEnabled = true;
            BtnCancelAppScan.Visibility = Visibility.Visible;
            bool mutationAttempted = false;
            try
            {
            if (selWindows > 0 && await RestoreGuardService.EnsureRecentAsync() == RestoreGuardResult.Failed)
            {
                s_deckOutcome = UpdateDeckOutcome.Error;
                ThemedMessageBox.Show(LanguageService.T("Health_DeletePartialFailed"),
                    LanguageService.T("Opt_FailureTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            SetBusy(true, installing: true);
            var succeeded = new List<string>();
            var failed = new List<string>();
            var appOk = new List<string>(); var appFail = new List<string>(); var winOk = new List<string>(); var winFail = new List<string>();
            void Ok(WingetUpdateRow r, string n) { succeeded.Add(n); (IsWindowsSource(r.Update) ? winOk : appOk).Add(n); }
            void Fail(WingetUpdateRow r, string n) { failed.Add(n); (IsWindowsSource(r.Update) ? winFail : appFail).Add(n); }
            var openedInStore = new List<string>();
            int started = 0; string? interrupted = null;
            // Snapshot full list: ambiguous display names must not drive UI automation.
            var ambiguousStoreNames = _updates.Where(r => string.Equals(r.Update.Source, "msstore", StringComparison.OrdinalIgnoreCase))
                .GroupBy(r => r.Update.Name.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            WingetService.RestartRequiredAfterUpdates = false;
            // try/finally: μια εξαίρεση στη μέση του βρόχου άφηνε το progress bar μόνιμα ορατό και τα κουμπιά
            // απενεργοποιημένα (ίδιο μοτίβο που ήδη διορθώθηκε στο BtnScanWinget_Click).
            // 6.9.4: πρόοδος ανά κατηγορία στη γραμμή κατάστασης ("Εφαρμογές 2/5: όνομα", "Windows 1/2: ...")
            var progressScope = StatusService.BeginKeyScope("Opt_InstallingUpdates");
            var catTotal = new[] { selected.Count(r => !IsWindowsSource(r.Update)), selected.Count(r => IsWindowsSource(r.Update)) };
            var catDone = new int[2];
            try
            {
            foreach (var row in selected)
            {
                if (!UpdateDeckOutcomePolicy.CanContinuePlan(installCts.IsCancellationRequested,
                    WingetService.RestartRequiredAfterUpdates, failed.Count > 0 || openedInStore.Count > 0)) break;
                mutationAttempted = true;
                s_rescanPending = true;
                UpdatesHubService.ReportAppCountChanged(null);
                UpdatesHubService.ReportWindowsCountChanged(null);
                UpdatesHubService.ReportDriverScan(null);
                started++;
                var catIndex = IsWindowsSource(row.Update) ? 1 : 0;
                catDone[catIndex]++;
                int completedInCategory = catDone[catIndex], totalInCategory = catTotal[catIndex];
                progressScope.UpdateFormatParts("Opt_UpdateProgress", StatusService.Part.Key(catIndex == 1 ? "Opt_FilterWindows" : "Opt_FilterApps"),
                    StatusService.Part.Literal(completedInCategory.ToString()), StatusService.Part.Literal(totalInCategory.ToString()), StatusService.Part.Literal(row.Update.Name));
                AppScan.SetStatusParts(StatusService.Part.Key("Opt_UpgradingPrefix"), StatusService.Part.Literal(row.Update.Name),
                    StatusService.Part.Literal($"... ({succeeded.Count + failed.Count + openedInStore.Count + 1}/{selected.Count})"));

                if (string.Equals(row.Update.Source, "msstore", StringComparison.OrdinalIgnoreCase))
                {
                    StoreUpdateOutcome outcome;
                    try
                    {
                        outcome = await WingetService.UpgradeStoreAsync(row.Update, installCts.Token,
                            allowUiFallback: allowStoreUi && !ambiguousStoreNames.Contains(row.Update.Name.Trim()),
                            log: message => System.Diagnostics.Trace.TraceInformation(message));
                    }
                    catch (OperationCanceledException) when (installCts.IsCancellationRequested) { interrupted = row.Update.Name; break; }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Trace.TraceWarning("Store update: " + ex.Message);
                        outcome = StoreUpdateOutcome.Failed;
                    }
                    switch (outcome)
                    {
                        case StoreUpdateOutcome.Updated:
                        case StoreUpdateOutcome.AlreadyCurrent:
                            DriverHistoryService.Record(row.Update.Name, row.Update.Source, outcome.ToString());
                            Ok(row, row.Update.Name); RemoveUpdateRow(row); break;
                        default:
                            // Preserve the row and distinguish a failed or unconfirmed update.
                            var storeReason = LanguageService.T(outcome == StoreUpdateOutcome.Failed
                                ? "Store_UpdateFailed" : "Store_UpdateUnconfirmed");
                            DriverHistoryService.Record(row.Update.Name, row.Update.Source, outcome.ToString());
                            Fail(row, row.Update.Name + " [" + storeReason + "]"); break;
                    }
                    continue;
                }

                bool ok; string? reason = null;
                try { (ok, reason) = await WingetService.UpgradeDetailedAsync(row.Update, installCts.Token); }
                catch (OperationCanceledException) when (installCts.IsCancellationRequested) { interrupted = row.Update.Name; break; }
                catch (Exception ex) { ok = false; reason = UserError.Text(ex); }
                DriverHistoryService.Record(row.Update.Name, row.Update.Source,
                    ok ? (row.Update.Source == "winget" ? "target version verified: " + row.Update.AvailableVersion : IsWindowsSource(row.Update) ? "WUA reported success; activation not verified" : "provider reported success") : "failed or unconfirmed");
                if (ok) { Ok(row, row.Update.Name); RemoveUpdateRow(row); }
                else { Fail(row, reason == null ? row.Update.Name : $"{row.Update.Name} [{reason}]"); }
            }
            }
            finally { progressScope.Dispose(); }

            // Never close the user's Store window or trigger a bulk MDM update
            // as a side effect of updating selected rows.

            var (dOk, dFail, driverPrerequisiteFailed) = selectedDrivers.Count > 0 &&
                UpdateDeckOutcomePolicy.CanContinuePlan(installCts.IsCancellationRequested, WingetService.RestartRequiredAfterUpdates,
                    failed.Count > 0 || openedInStore.Count > 0 || interrupted != null)
                ? await UpdateSelectedDriversAsync(selectedDrivers, installCts.Token) : (new List<string>(), new List<string>(), false);
            // Successful rows have been removed; whatever of this run is still listed can be retried.
            s_unfinished = selected.Where(r => _updates.Contains(r) || _windowsUpdates.Contains(r)).Select(UpdateSelection.Key)
                .Concat(selectedDrivers.Where(_driverUpdates.Contains).Select(UpdateSelection.Key)).ToList();
            // Drivers run in order, so everything past the reported results never ran.
            var notStarted = selected.Skip(started).Select(r => r.Update.Name)
                .Concat(selectedDrivers.Skip(dOk.Count + dFail.Count).Select(r => r.Title)).ToList();
            FinishUpdateRun(appOk, appFail, winOk, winFail, dOk, dFail, openedInStore,
                WingetService.RestartRequiredAfterUpdates, installCts.IsCancellationRequested, interrupted, notStarted, driverPrerequisiteFailed);
            }
            catch (Exception ex)
            {
                s_deckOutcome = UpdateDeckOutcome.Error;
                var parts = UserError.StatusParts(ex, "Opt_ScanFailed");
                AppScan.SetStatusParts(parts);
                _updateActivity?.EndParts(parts);
            }
            finally
            {
                // Unexpected exceptions must not resurrect stale offers/counts.
                if (mutationAttempted || s_rescanPending)
                {
                    s_rescanPending = true;
                    UpdatesHubService.ReportAppCountChanged(null);
                    UpdatesHubService.ReportWindowsCountChanged(null);
                    UpdatesHubService.ReportDriverScan(null);
                }
                s_installCts = null;
                BtnCancelAppScan.IsEnabled = true;
                BtnCancelAppScan.Visibility = Visibility.Collapsed;
                SetBusy(false);
                AppScan.End();
            }
        }

        // 6.9.8: ΕΝΑ τελικό pop-up για όλη την εκτέλεση: ανά κατηγορία «ΟΚ / σύνολο» και οι αποτυχίες· μετά το γρανάζι γίνεται «Επανασάρωση»
        internal static string BuildUpdateSummary(IReadOnlyList<string> appOk, IReadOnlyList<string> appFail, IReadOnlyList<string> winOk, IReadOnlyList<string> winFail,
            IReadOnlyList<string> drvOk, IReadOnlyList<string> drvFail, int openedInStore, bool restartRequired,
            string? interrupted = null, IReadOnlyList<string>? notStarted = null, bool driverPrerequisiteFailed = false) =>
            StatusService.RenderParts(BuildUpdateSummaryParts(appOk, appFail, winOk, winFail, drvOk, drvFail, openedInStore, restartRequired, interrupted, notStarted, separator: Environment.NewLine, driverPrerequisiteFailed: driverPrerequisiteFailed));

        internal static StatusService.Part[] BuildUpdateSummaryParts(IReadOnlyList<string> appOk, IReadOnlyList<string> appFail, IReadOnlyList<string> winOk, IReadOnlyList<string> winFail,
            IReadOnlyList<string> drvOk, IReadOnlyList<string> drvFail, int openedInStore, bool restartRequired,
            string? interrupted = null, IReadOnlyList<string>? notStarted = null, bool cancelled = false, string separator = " | ", bool driverPrerequisiteFailed = false)
        {
            var parts = new List<StatusService.Part>();
            void Literal(string value) => parts.Add(StatusService.Part.Literal(value));
            void Key(string key) => parts.Add(StatusService.Part.Key(key));
            void NextLine() { if (parts.Count > 0) Literal(separator); }
            void Line(string labelKey, IReadOnlyList<string> ok, IReadOnlyList<string> fail)
            {
                if (ok.Count + fail.Count == 0) return;
                NextLine(); Key(labelKey); Literal($": {ok.Count} / {ok.Count + fail.Count}");
                if (fail.Count > 0) { Literal(" - "); Key("Opt_UpdateSummaryFailed"); Literal(": " + string.Join(", ", fail)); }
            }
            Line("Opt_FilterApps", appOk, appFail);
            Line("Opt_FilterWindows", winOk, winFail);
            Line("Opt_FilterDrivers", drvOk, drvFail);
            if (openedInStore > 0) { NextLine(); Literal(openedInStore.ToString()); Key("Opt_UpgradeOpenedInStoreSuffix"); }
            if (interrupted != null) { NextLine(); Key("Opt_UpdateInterrupted"); Literal(": " + interrupted); }
            if (driverPrerequisiteFailed) { NextLine(); Key("Opt_BackupFailedOrCancelled"); }
            if (notStarted is { Count: > 0 }) { NextLine(); Key("Opt_UpdateNotStarted"); Literal(": " + string.Join(", ", notStarted)); }
            if (restartRequired) { NextLine(); Key("Opt_RestartRequiredAfterUpdates"); }
            if (cancelled) { NextLine(); Key("Health_ToolCancelled"); }
            return parts.ToArray();
        }

        private void FinishUpdateRun(List<string> appOk, List<string> appFail, List<string> winOk, List<string> winFail, List<string> drvOk, List<string> drvFail, List<string> openedInStore, bool restartRequired, bool cancelled = false,
            string? interrupted = null, IReadOnlyList<string>? notStarted = null, bool driverPrerequisiteFailed = false)
        {
            var summary = BuildUpdateSummary(appOk, appFail, winOk, winFail, drvOk, drvFail, openedInStore.Count, restartRequired, interrupted, notStarted, driverPrerequisiteFailed);
            if (cancelled) summary += Environment.NewLine + LanguageService.T("Health_ToolCancelled");
            var anyFail = cancelled || driverPrerequisiteFailed || appFail.Count + winFail.Count + drvFail.Count > 0 || interrupted != null || notStarted is { Count: > 0 };
            s_deckOutcome = UpdateDeckOutcomePolicy.AfterInstall(cancelled, anyFail || openedInStore.Count > 0 || interrupted != null || notStarted is { Count: > 0 }, restartRequired);
            var resultParts = BuildUpdateSummaryParts(appOk, appFail, winOk, winFail, drvOk, drvFail, openedInStore.Count, restartRequired, interrupted, notStarted, cancelled, driverPrerequisiteFailed: driverPrerequisiteFailed);
            AppScan.SetStatusParts(resultParts);
            _updateActivity?.EndParts(resultParts);
            _updateActivity = null;   // 6.9.1: η γραμμή κατάστασης δείχνει το αποτέλεσμα
            s_rescanPending = true;
            ApplyGearUi();
            ThemedMessageBox.Show(summary, LanguageService.T("Opt_UpgradeAppsTitle"), MessageBoxButton.OK, anyFail ? MessageBoxImage.Warning : MessageBoxImage.Information);
        }

        // 6.9.1: «Ενημέρωση επιλεγμένων» και για οδηγούς: μία επιβεβαίωση, σημείο επαναφοράς + αντίγραφο οδηγών, μετά σειριακά με πρόοδο «Οδηγοί i/n».
        private async Task<(List<string> Ok, List<string> Failed, bool PrerequisiteFailed)> UpdateSelectedDriversAsync(List<UnifiedDriverRow> rows, System.Threading.CancellationToken ct)
        {
            var okNames = new List<string>(); var failNames = new List<string>();
            using var scope = StatusService.BeginKeyScope("Opt_CreatingRestorePoint");
            if (ct.IsCancellationRequested) return (okNames, failNames, false);
            if (!await PrepareDriverBackupAsync())
            {
                scope.EndKey("Opt_BackupFailedOrCancelled");
                return (okNames, failNames, true);
            }
            int i = 0;
            foreach (var row in rows)
            {
                if (!UpdateDeckOutcomePolicy.CanContinuePlan(ct.IsCancellationRequested,
                    WingetService.RestartRequiredAfterUpdates, failNames.Count > 0)) break;
                i++;
                int completedDriver = i, totalDrivers = rows.Count;
                scope.UpdateFormatParts("Opt_UpdateProgress", StatusService.Part.Key("Opt_FilterDrivers"),
                    StatusService.Part.Literal(completedDriver.ToString()), StatusService.Part.Literal(totalDrivers.ToString()), StatusService.Part.Literal(row.Title));
                bool done;
                string? problem;
                try
                {
                    BeginUnconfirmedDriverMutation();
                    done = row.WuUpdate != null ? await DriverService.InstallAndWaitAsync(row.WuUpdate.RowId)
                        : row.CatalogCandidate != null && await DriverService.InstallCatalogDriverAsync(row.CatalogCandidate);
                    problem = done ? null : DriverService.LastInstallProblem;
                }
                catch (Exception ex) { done = false; problem = UserError.Text(ex); }
                DriverHistoryService.Record(row.Title, row.WuUpdate != null ? "Windows Update" : "Microsoft Update Catalog",
                    !done ? "failed" : row.WuUpdate != null ? "WUA reported success; activation not verified" : "accepted; active version not necessarily verified");
                if (done) { okNames.Add(row.Title); _driverUpdates.Remove(row); UpdatesHubService.ReportDriverScan(null); } else failNames.Add(problem == null ? row.Title : row.Title + " · " + problem);
            }
            scope.EndKeySuffix("Opt_FilterDrivers", $": {okNames.Count} / {rows.Count}" + (failNames.Count > 0 ? $" ({failNames.Count})" : ""));
            return (okNames, failNames, false);
        }

        // ΔΙΟΡΘΩΣΗ (GEARWIN.MD: "όταν γίνεται εγκατάσταση αντί του σάρωση στο κουμπί να εμφανίζεται
        // εγκατάσταση") - το ίδιο SetBusy εξυπηρετούσε ΚΑΙ τη σάρωση (BtnScanWinget_Click) ΚΑΙ την
        // εγκατάσταση (BtnUpgradeSelected_Click), πάντα με το ίδιο κείμενο "ΣΑΡΩΣΗ" - installing=true
        // δείχνει "ΕΓΚΑΤΑΣΤΑΣΗ" αντί γι' αυτό μόνο στο δεύτερο μονοπάτι.
        private StatusService.Scope? _updateActivity;

        private void SetBusy(bool busy, bool installing = false)
        {
            _updateActivity?.Dispose();
            _updateActivity = busy ? StatusService.BeginKeyScope(installing ? "Opt_InstallingUpdates" : "Opt_CheckingWingetUpdates") : null;
        }

        // ΝΕΟ - roadmap "winget pin" - βλ. σχόλιο στο XAML/WingetService.PinAsync.
        // 6.8.0: απεγκατάσταση εφαρμογής/εργαλείου (και AI agents που μπήκαν με npm/pip/κ.λπ.) από τη λίστα, με ρητή επιβεβαίωση.
        private async void BtnUninstallApp_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: WingetUpdateRow row } btn || row.Update.ReviewOnly) return;
            if (WingetService.GetUninstallCommandForSource(row.Update.Source, row.Update.Id) == null) return;
            if (ThemedMessageBox.Show(string.Format(LanguageService.T("Opt_UninstallConfirm"), row.Update.Name), LanguageService.T("Opt_UninstallButton"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            btn.IsEnabled = false;
            using var activity = StatusService.BeginPartsScope(StatusService.Part.Key("Opt_UninstallButton"), StatusService.Part.Literal(": " + row.Update.Name));
            try
            {
                var (ok, reason) = await WingetService.UninstallAsync(row.Update.Id, row.Update.Source);
                if (ok)
                {
                    _updates.Remove(row);
                    UpdatesHubService.ReportAppCountChanged(null);
                    activity.EndFormat("Opt_UninstallDone", row.Update.Name);
                }
                else
                {
                    activity.EndParts(new[] { StatusService.Part.Format("Opt_UninstallFailed", row.Update.Name),
                        StatusService.Part.Literal(reason == null ? "" : " — " + reason) });
                    ThemedMessageBox.Show(string.Format(LanguageService.T("Opt_UninstallFailed"), row.Update.Name) + (reason == null ? "" : "\n" + reason),
                        LanguageService.T("Opt_UninstallButton"), MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Opt_UninstallButton"), MessageBoxButton.OK, MessageBoxImage.Warning); }
            finally { btn.IsEnabled = true; }
        }

        private async void BtnPinWingetApp_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: WingetUpdateRow row } button || row.Update.ReviewOnly || row.IsPinned ||
                !string.Equals(row.Update.Source, "winget", StringComparison.OrdinalIgnoreCase)) return;
            button.IsEnabled = false;
            using var activity = StatusService.BeginKeyScope("Opt_PinAppButton");
            try
            {
                var ok = await WingetService.PinAsync(row.Update.Id);
                if (ok) row.IsPinned = true;
                activity.EndKey(ok ? "Adv_Completed" : "Adv_OpNotConfirmed");
            }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); }
            finally { button.ClearValue(UIElement.IsEnabledProperty); }
        }

        // ΝΕΟ - roadmap "winget export/import" - βλ. σχόλιο στο XAML/WingetService.ExportAsync.
        private async void BtnExportWingetList_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "winget-apps.json" };
            if (dlg.ShowDialog() != true) return;

            TxtWingetPortableStatus.Text = LanguageService.T("Opt_WingetExporting");
            using var activity = StatusService.BeginKeyScope("Opt_WingetExporting");
            try
            {
                var ok = await WingetService.ExportAsync(dlg.FileName);
                var key = ok ? "Opt_WingetExportDone" : "Opt_WingetExportFailed";
                activity.EndKey(key);
                if (IsLoaded) TxtWingetPortableStatus.Text = LanguageService.T(key);
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex, "Opt_WingetExportFailed"));
                if (IsLoaded) TxtWingetPortableStatus.Text = UserError.Text(ex);
            }
        }

        private async void BtnImportWingetList_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "JSON (*.json)|*.json" };
            if (dlg.ShowDialog() != true) return;
            if (ThemedMessageBox.Show(LanguageService.T("Opt_WingetImportConfirm"), LanguageService.T("Opt_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            TxtWingetPortableStatus.Text = LanguageService.T("Opt_WingetImporting");
            using var activity = StatusService.BeginKeyScope("Opt_WingetImporting");
            try
            {
                var ok = await WingetService.ImportAsync(dlg.FileName);
                var key = ok ? "Opt_WingetImportDone" : "Opt_WingetImportFailed";
                activity.EndKey(key);
                if (IsLoaded) TxtWingetPortableStatus.Text = LanguageService.T(key);
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex, "Opt_WingetImportFailed"));
                if (IsLoaded) TxtWingetPortableStatus.Text = UserError.Text(ex);
            }
        }

        // ===== Ενημερώσεις Οδηγών Συσκευών - ΕΝΙΑΙΑ λειτουργία (ρητό αίτημα χρήστη: "οι δύο
        // ενημερώσεις οδηγών να ενσωματωθούν σε μια ενιαία λειτουργία") - μία σάρωση, μία λίστα,
        // ένα κουμπί εγκατάστασης ανά γραμμή που δρομολογείται στη σωστή πηγή (Windows Update /
        // Microsoft Update Catalog) ανάλογα με την προέλευση του κάθε αποτελέσματος. Συνδυάζει το
        // port του cardOpt4 (~11847, Windows Update) με το Catalog integration (HANDOFF.md §0.4ιε).
        // ΣΗΜΕΙΩΣΗ ΕΙΛΙΚΡΙΝΕΙΑΣ: καμία αξιόπιστη αποδιπλότυπηση ανάμεσα στις 2 πηγές - βλ. σχόλιο XAML.

        // try/catch/finally: οι 4 διαδοχικές σαρώσεις (vendor/WU/devices/Catalog) δεν είχαν καμία προστασία — μια εξαίρεση
        // άφηνε το κουμπί σάρωσης να "γυρίζει" και να μένει απενεργοποιημένο μέχρι επανεκκίνηση της εφαρμογής.
        private static System.Threading.CancellationTokenSource? s_driverCts;

        // Αναμονή μιας εργασίας που δεν υποστηρίζει ακύρωση: ο χρήστης επιστρέφει αμέσως, η εργασία
        // παρασκηνίου απλώς τελειώνει και το αποτέλεσμά της απορρίπτεται.
        private static async Task<T> OrCancelAsync<T>(Task<T> work, System.Threading.CancellationToken ct)
        {
            using var gate = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(ct);
            var done = await Task.WhenAny(work, Task.Delay(System.Threading.Timeout.Infinite, gate.Token));
            gate.Cancel(); // απελευθερώνει το Delay όταν τελείωσε πρώτη η πραγματική εργασία
            if (done != work) throw new OperationCanceledException(ct);
            return await work;
        }

        private void BtnCancelDriverScan_Click(object sender, RoutedEventArgs e) { s_combinedCts?.Cancel(); s_driverCts?.Cancel(); RefreshUnifiedCancellation(); }

        // 6.9.0: προσθήκη φακέλου με git repos στον έλεγχο ενημερώσεων (ο έλεγχος γίνεται στην επόμενη σάρωση).
        // Lists the commands for a project folder; nothing in the folder is run.
        private void BtnProjectReview_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog();
            if (dialog.ShowDialog() != true) return;
            try
            {
                var scopes = ProjectScopeReview.Review(dialog.FolderName);
                if (scopes.Count == 0)
                {
                    ThemedMessageBox.Show(LanguageService.T("Prov_ProjectNone"), LanguageService.T("Prov_ProjectBtn"), MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                var commands = ProjectScopeReview.Commands(dialog.FolderName, scopes);
                var found = string.Join(", ", scopes.Select(s => s.Ecosystem + " (" + s.Manifest + ")"));
                if (ThemedMessageBox.Show(string.Format(LanguageService.T("Prov_ProjectFound"), found) +
                        Environment.NewLine + Environment.NewLine + commands,
                        LanguageService.T("Prov_ProjectBtn"), MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                    Clipboard.SetText(commands);
            }
            catch (System.Exception ex) { StatusService.ReportParts(UserError.StatusParts(ex)); }
        }

        private void BtnAddGitFolder_Click(object sender, RoutedEventArgs e)
        {
            using var dlg = new System.Windows.Forms.FolderBrowserDialog { ShowNewFolderButton = false };
            if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK || string.IsNullOrWhiteSpace(dlg.SelectedPath)) return;
            var roots = AppSettingsService.Current.GitRepoRoots;
            if (!roots.Contains(dlg.SelectedPath, StringComparer.OrdinalIgnoreCase)) roots.Add(dlg.SelectedPath);
            AppSettingsService.Save();
            StatusService.ReportFormat("Opt_GitFolderAdded", dlg.SelectedPath);
        }

        // 6.8.0: εφαρμογές (+Windows Update) και οδηγοί μαζί - οι δύο σαρώσεις είναι ανεξάρτητες και η καθεμία single-flight (ScanState).
        private async void BtnScanAll_Click(object sender, RoutedEventArgs e)
        {
            if (SdioState.Busy || CombinedScan.Busy || AppScan.Busy || DriverScan.Busy) return;
            using var batch = new System.Threading.CancellationTokenSource();
            s_combinedCts = batch;
            s_deckOutcome = UpdateDeckOutcome.None;
            s_batchAppsConfirmed = s_batchDriversConfirmed = false;
            if (!CombinedScan.TryBegin()) { s_combinedCts = null; return; }
            try
            {
                await CombinedUpdateScan.RunAsync(PerformanceProfileService.Current.MaxParallelScans >= 2,
                    ScanAppsAsync, ScanDriversAsync, batch.Token);
                s_deckOutcome = UpdateDeckOutcomePolicy.AfterScan(batch.IsCancellationRequested,
                    s_batchAppsConfirmed, s_batchDriversConfirmed,
                    _updates.Count + _windowsUpdates.Count + _driverUpdates.Count);
                s_rescanPending = UpdateDeckOutcomePolicy.RecheckPendingAfterCombinedScan(
                    s_rescanPending, batch.IsCancellationRequested, s_batchAppsConfirmed, s_batchDriversConfirmed);
            }
            catch (OperationCanceledException) when (batch.IsCancellationRequested)
            { s_deckOutcome = UpdateDeckOutcome.Cancelled; }
            catch (Exception ex)
            {
                s_deckOutcome = UpdateDeckOutcome.Error;
                AppScan.SetStatusParts(UserError.StatusParts(ex, "Opt_ScanFailed"));
            }
            finally
            {
                s_combinedCts = null;
                CombinedScan.End();
                RefreshUnifiedCancellation();
            }
        }

        private async void BtnScanDrivers_Click(object sender, RoutedEventArgs e)
        {
            if (SdioState.Busy || CombinedScan.Busy || AppScan.Busy) return;
            await ScanDriversAsync(default);
        }

        private async Task ScanDriversAsync(System.Threading.CancellationToken batchToken)
        {
            if (batchToken.IsCancellationRequested || !DriverScan.TryBegin()) return;
            s_deckOutcome = UpdateDeckOutcome.None;
            s_batchDriversConfirmed = false;
            s_driverCts = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(batchToken);
            RefreshUnifiedCancellation();
            var scope = StatusService.BeginKeyScope("Opt_CheckingVendorSources");
            s_driverScope = scope;
            var ticked = UpdateSelection.Ticked(_driverUpdates);
            StatusService.Part[] result = Array.Empty<StatusService.Part>();
            try { result = await ScanDriversCoreAsync(s_driverCts.Token); }
            catch (OperationCanceledException)
            {
                UpdatesHubService.ReportDriverScan(null);
                result = new[] { StatusService.Part.Key("Health_ToolCancelled") };
            }
            catch (Exception ex)
            {
                UpdatesHubService.ReportDriverScan(null);
                result = UserError.StatusParts(ex, "Opt_ScanFailed");
            }
            finally
            {
                // A rescan keeps the drivers the user had ticked, if exactly those are offered again.
                UpdateSelection.Retick(ticked, _driverUpdates);
                s_driverCts?.Dispose();
                s_driverCts = null;
                s_driverScope = null;
                // 6.9.0: η γραμμή κατάστασης δείχνει το αποτέλεσμα όταν τελειώσει η σάρωση (όχι «παγωμένο» μήνυμα προόδου)
                try
                {
                    DriverScan.SetStatusParts(result);
                    if (result.Length > 0) scope.EndParts(result); else scope.EndKey("Mig_ResultUnconfirmed");
                }
                finally { scope.Dispose(); DriverScan.End(); }
            }
        }

        private static StatusService.Scope? s_driverScope;

        private async Task<StatusService.Part[]> ScanDriversCoreAsync(System.Threading.CancellationToken ct)
        {
            _driverUpdates.Clear();
            TxtVendorExtra.Text = "";
            PanelVendorExtraButtons.Children.Clear();

            // Ρητό αίτημα χρήστη ("ενσωμάτωσε όλους τους μηχανισμούς... όσο πιο κοντινή απόδοση στο
            // IObit Driver Booster") - AMD/NVIDIA τρέχουν ΠΡΩΤΑ (ίδια σειρά με το ps1's Complete-
            // DriverScan, "εμφανίζεται πάντα πρώτη") ώστε τα ονόματα GPU τους να είναι διαθέσιμα για
            // trust-overlap πριν προστεθούν τα WU αποτελέσματα.
            DriverScan.SetStatusParts(StatusService.Part.Key("Opt_CheckingVendorSources"));
            s_driverScope?.UpdateKey("Opt_ScanningVendorSources");
            UpdatesHubService.ReportDriverScan(null);
            s_vendorCache = null;
            var vendor = await DriverService.ScanVendorSourcesAsync(ct);
            var confirmedGpuNames = new List<string>();

            foreach (var a in vendor.Amd.Where(a => a.IsNewer))
            {
                confirmedGpuNames.Add(a.GpuName);
                _driverUpdates.Add(new UnifiedDriverRow
                {
                    Title = $"{a.GpuName}{LanguageService.T("Opt_PossibleNewerDriverSuffix")}",
                    SourceBadge = LanguageService.T("Opt_AmdOfficialBadge"),
                    SubText = $"{LanguageService.T("Opt_InstalledPrefix")}{a.InstalledVersion ?? LanguageService.T("Opt_Unknown")} ({a.InstalledDate ?? LanguageService.T("Opt_UnknownDate")})  ·  AMD Adrenalin: {a.LatestVersion} ({a.LatestReleaseDate})",
                    ActionLabel = LanguageService.T("Opt_Download"),
                    VendorDownloadUrl = a.DownloadUrl,
                });
            }
            foreach (var n in vendor.Nvidia.Where(n => n.IsNewer))
            {
                confirmedGpuNames.Add(n.GpuName);
                _driverUpdates.Add(new UnifiedDriverRow
                {
                    Title = $"{n.GpuName}{LanguageService.T("Opt_PossibleNewerDriverSuffix")}",
                    SourceBadge = LanguageService.T("Opt_NvidiaOfficialBadge"),
                    SubText = $"{LanguageService.T("Opt_InstalledPrefix")}{n.InstalledVersion ?? LanguageService.T("Opt_Unknown")} ({n.InstalledDate ?? LanguageService.T("Opt_UnknownDate")})  ·  NVIDIA: {n.LatestVersion} ({n.LatestReleaseDate})",
                    ActionLabel = LanguageService.T("Opt_Download"),
                    VendorDownloadUrl = n.DownloadUrl,
                });
            }

            DriverScan.SetStatusParts(StatusService.Part.Key("Opt_CheckingWuDrivers"));
            s_driverScope?.UpdateKey("Opt_ScanningWuDrivers");
            var wuResult = await DriverService.ScanCoordinatedAsync(CorePriority.User, ct);
            foreach (var u in wuResult.Updates)
            {
                // Trust/stability scoring (port του Test-DriverSourceOverlap) - όταν η AMD/NVIDIA
                // ΕΠΙΒΕΒΑΙΩΣΕ ανεξάρτητα ότι το ΙΔΙΟ φυσικό GPU έχει νεότερο οδηγό, η ετικέτα αναβαθμίζεται.
                // Display-name similarity is not exact device identity. WUA is the actual source.
                _driverUpdates.Add(new UnifiedDriverRow
                {
                    Title = u.Title,
                    SourceBadge = "Windows Update",
                    SubText = $"{u.Manufacturer} · {u.DriverClass} · {u.Date}",
                    WuUpdate = u,
                    Vendor = u.Manufacturer,
                    IsPreview = UnifiedDriverRow.LooksPreview(u.Title, null),
                });
            }

            DriverScan.SetStatusParts(StatusService.Part.Key("Opt_EnumeratingDevices"));
            s_driverScope?.UpdateKey("Opt_EnumeratingDevicesShort");
            var devices = await DriverService.GetSystemDevicesAsync(ct);
            var progress = new Progress<string>(name => s_driverScope?.UpdateParts(StatusService.Part.Key("Opt_CheckingCatalogPrefix"), StatusService.Part.Literal(name), StatusService.Part.Literal("...")));
            var (candidates, looksBlocked) = await DriverService.ScanCatalogAsync(devices, progress, ct);
            foreach (var c in candidates)
                _driverUpdates.Add(new UnifiedDriverRow
                {
                    Title = c.Title,
                    SourceBadge = c.SecondaryIdReviewOnly ? "Update Catalog · Review" : "Update Catalog",
                    SubText = $"{c.DeviceName} · {c.HardwareId} · v{c.Version} · WHQL: {(c.IsWhql ? "✓" : LanguageService.T("Opt_Unknown"))}",
                    ActionLabel = c.SecondaryIdReviewOnly ? LanguageService.T("Opt_ManualUpdateRequired") : LanguageService.T("Bloatware_Install"),
                    VendorDownloadUrl = c.SecondaryIdReviewOnly ? "https://www.catalog.update.microsoft.com/Search.aspx?q=" + Uri.EscapeDataString(c.HardwareId) : null,
                    CatalogCandidate = c.SecondaryIdReviewOnly ? null : c,
                    Vendor = UnifiedDriverRow.VendorFromTitle(c.Title),
                    IsPreview = UnifiedDriverRow.LooksPreview(c.Title, c.IsWhql ? true : (bool?)null),
                });


            // 6.9.8: τα αποτελέσματα SDIO και Dell Command Update εμφανίζονται ΚΑΙ στη λίστα, με ένδειξη πηγής (πριν ήταν μόνο κείμενο/κουμπιά κάτω από τη λίστα)
            if (vendor.Dell is { Installed: true } dellScan)
                foreach (var d in dellScan.Updates)
                    _driverUpdates.Add(new UnifiedDriverRow
                    {
                        Title = d.Name ?? "Dell",
                        SourceBadge = "Dell Command Update",
                        SubText = string.Join(" · ", new[] { d.Version, d.Category, d.Urgency }.Where(x => !string.IsNullOrWhiteSpace(x))),
                        ActionLabel = LanguageService.T("Opt_OpenDellCommandUpdate"),
                        VendorDownloadUrl = "dcu-ui.exe",
                        Vendor = "Dell",
                    });
            // Pack presence is not an individual verified update.

            var parts = new List<StatusService.Part>();
            void Literal(string text) => parts.Add(StatusService.Part.Literal(text));
            void Key(string key) => parts.Add(StatusService.Part.Key(key));
            bool incomplete = looksBlocked || wuResult.PolicyBlocked || !wuResult.ScanSucceeded || vendor.HasKnownProviderFailure;
            ct.ThrowIfCancellationRequested();
            if (_driverUpdates.Count == 0) Key(incomplete ? "Opt_Unknown" : "Opt_NoDriverUpdatesFound");
            else { Key("Opt_DriverUpdatesFoundPrefix"); Literal(_driverUpdates.Count.ToString()); Key("Opt_DriverUpdatesFoundSuffix"); }
            Literal(" ");
            if (wuResult.PolicyBlocked) Key("Opt_WuPolicyBlocked");
            else
            {
                Literal($"Windows Update: {wuResult.Updates.Count}"); Key("Opt_UpdatesSuffix");
                if (!wuResult.ScanSucceeded) { Literal(" · "); Key("Opt_Unknown"); }
            }
            Literal($" Update Catalog: {candidates.Count}");
            if (looksBlocked) { Literal(" · "); Key("Opt_Unknown"); }
            else { Key("Opt_CatalogUpdatesMid"); Literal(devices.Count.ToString()); Key("Opt_CatalogUpdatesSuffix"); }
            var unversioned = devices.Count(d => !DriverService.KnownDriverVersion(d.CurrentVersion));
            if (unversioned > 0) { Literal(" "); parts.Add(StatusService.Part.Format("Drv_Unversioned", unversioned.ToString())); }
            if (vendor.HasKnownProviderFailure) { Literal(" OEM / vendor: "); Key("Opt_Unknown"); }
            UpdatesHubService.ReportDriverScan(incomplete ? null : _driverUpdates.Count);
            s_vendorCache = vendor;
            ShowVendorExtras(vendor);
            s_batchDriversConfirmed = !incomplete;
            return parts.ToArray();
        }

        // Dell Command Update / SDIO / OEM (Lenovo/HP) - port των αντίστοιχων ενοτήτων του
        // Complete-DriverScan. Ξεχωριστές, συνοπτικές πηγές (όχι ανά-συσκευή γραμμές) - ΚΑΝΕΝΑ
        // αυτόματο install, μόνο άνοιγμα του επίσημου εργαλείου/φακέλου αναφοράς.
        private void ShowVendorExtras(VendorScanResult vendor)
        {
            var lines = new List<string>();

            if (vendor.Dell is { Installed: true } dell)
            {
                lines.Add(dell.Updates.Count > 0
                    ? $"{LanguageService.T("Opt_DellUpdatesPrefix")}{dell.Updates.Count}{LanguageService.T("Opt_DellUpdatesSuffix")}"
                    : !string.IsNullOrWhiteSpace(dell.Error) ? LanguageService.T("Opt_Unknown") : LanguageService.T("Opt_DellNoUpdates"));
                var btnDell = new Button { Content = LanguageService.T("Opt_OpenDellCommandUpdate"), Style = (Style)FindResource("FlatButtonStyle"), Margin = new Thickness(0, 0, 10, 0) };
                btnDell.Click += (_, __) => { try { if (OptimizerWpf.Services.SystemExecutables.DellCommandUpdateUi() is { } dcu) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dcu) { UseShellExecute = true }); } catch { } };
                PanelVendorExtraButtons.Children.Add(btnDell);
            }

            if (vendor.Sdio is { ReportPath: not null } sdio)
            {
                if (!string.Equals(s_sdioLogDir, sdio.ReportPath, StringComparison.OrdinalIgnoreCase))
                    s_sdioReadback = null;
                s_sdioLogDir = sdio.ReportPath;
            }
            RefreshSdioUi();

            if (vendor.Oem is { } oem)
            {
                lines.Add(oem.OemName == "Lenovo"
                    ? (oem.LenovoPackageCount is { } n
                        ? $"{LanguageService.T("Opt_LenovoDetectedPrefix")}{n}{LanguageService.T("Opt_LenovoDetectedSuffix")}"
                        : LanguageService.T("Opt_LenovoDetectedNoCount"))
                    : oem.OemName == "HP" ? LanguageService.T("Opt_HpDetected") : oem.OemName);
                var model = OemSupportCatalog.ModelLabel(oem.Model);
                if (model.Length > 0) lines.Add(model);
                if (OemSupportCatalog.DriversPage(oem.OemName) is { } supportPage)
                {
                    var support = new Button { Content = oem.OemName + " · Drivers & support", Style = (Style)FindResource("FlatButtonStyle"), Margin = new Thickness(0, 0, 10, 0) };
                    support.Click += (_, __) => ShellLauncher.Open(supportPage);
                    PanelVendorExtraButtons.Children.Add(support);
                }
            }

            TxtVendorExtra.Text = string.Join(" ", lines);
        }

        private static bool UpdateWorkBusy => AppScan.Busy || DriverScan.Busy || CombinedScan.Busy || SdioState.Busy;

        private void RefreshSdioUi()
        {
            if (BtnSdioRefresh == null) return;
            var busy = UpdateWorkBusy;
            var installed = s_sdioPath != null;
            BtnInstallSdi.Visibility = s_sdioDiscoveryComplete && !installed ? Visibility.Visible : Visibility.Collapsed;
            BtnInstallSdi.IsEnabled = !busy;
            BtnSdioDownload.IsEnabled = BtnSdioReview.IsEnabled = installed && !busy;
            BtnSdioIntegrate.IsEnabled = installed && !busy && !s_rescanPending;
            BtnSdioRefresh.IsEnabled = !busy;
            BtnSdioLogs.IsEnabled = !SdioState.Busy && s_sdioLogDir != null;
            SdioProgress.Visibility = SdioState.Busy ? Visibility.Visible : Visibility.Collapsed;
            SdioProgress.IsIndeterminate = SdioState.Busy;
            BtnSdioCancel.Visibility = s_sdioCts != null && SdioState.Busy ? Visibility.Visible : Visibility.Collapsed;
            BtnSdioCancel.IsEnabled = s_sdioCts is { IsCancellationRequested: false };
            TxtSdioEvidence.Visibility = s_sdioReadback != null ? Visibility.Visible : Visibility.Collapsed;
            BtnSdioChanges.Visibility = s_sdioReadback is { Available: true } ? Visibility.Visible : Visibility.Collapsed;
            BtnSdioChanges.IsEnabled = !busy && s_sdioReadback is { Available: true };
            BtnSdioChanges.Content = LanguageService.T("Dash_Review") + " · WMI";
            TxtSdioEvidence.Text = s_sdioReadback is { Available: true } observed
                ? $"{LanguageService.T("Opt_FilterDrivers")} · WMI: ↑ {observed.Higher} · ↓ {observed.Lower} · = {observed.Same} · ? {observed.Unknown}"
                : LanguageService.T("Mig_ResultUnconfirmed");
            TxtSdioStatus.Text = SdioState.Status ?? (installed ? s_sdioPath! :
                LanguageService.T(s_sdioDiscoveryComplete ? "Opt_SdioNotInstalled" : "Opt_Unknown"));
            RefreshUpdateDeckEvidence();
        }

        private async void BtnSdioRefresh_Click(object sender, RoutedEventArgs e)
        {
            if (UpdateWorkBusy) return;
            SdioState.SetStatus(null);
            await DiscoverSdioAsync();
        }

        private void BtnSdioChanges_Click(object sender, RoutedEventArgs e)
        {
            if (UpdateWorkBusy || s_sdioReadback is not { Available: true } observed) return;
            var rows = observed.PreviewChanges();
            var text = new System.Text.StringBuilder();
            text.AppendLine(LanguageService.T("Mig_ResultUnconfirmed"));
            text.AppendLine($"WMI: ↑ {observed.Higher} · ↓ {observed.Lower} · = {observed.Same} · ? {observed.Unknown}");
            text.AppendLine();
            foreach (var row in rows)
                text.AppendLine($"{row.DeviceInstanceId}\n{row.HardwareId}\n{row.Before} → {row.After}\n");
            if (rows.Count == 0) text.AppendLine("—");
            if (observed.Changes.Count > rows.Count)
                text.AppendLine($"{rows.Count}/{observed.Changes.Count} · {LanguageService.T("Opt_OpenSdioReport")}");
            ThemedMessageBox.Show(text.ToString(), "SDIO · WMI", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnSdioLogs_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (s_sdioLogDir != null && System.IO.Directory.Exists(s_sdioLogDir))
                    ShellLauncher.Open(s_sdioLogDir);
            }
            catch (Exception ex) { SdioState.SetStatusParts(UserError.StatusParts(ex)); }
        }

        private void BtnSdioCancel_Click(object sender, RoutedEventArgs e)
        {
            s_sdioCts?.Cancel();
            RefreshSdioUi();
        }

        private async void BtnSdioDownload_Click(object sender, RoutedEventArgs e) => await RunSdioAsync(SdioAction.Download);
        private async void BtnSdioReview_Click(object sender, RoutedEventArgs e) => await RunSdioAsync(SdioAction.Review);
        private async void BtnSdioIntegrate_Click(object sender, RoutedEventArgs e) => await RunSdioAsync(SdioAction.Integrate);

        private async Task RunSdioAsync(SdioAction action)
        {
            if (UpdateWorkBusy || s_sdioPath == null) return;
            var key = action == SdioAction.Download ? "Opt_SdioDownloadBtn" :
                action == SdioAction.Review ? "Opt_ScanCaps" : "Opt_SdioIntegrateBtn";
            if (action == SdioAction.Integrate && s_rescanPending) return;
            if (action == SdioAction.Integrate &&
                ThemedMessageBox.Show(LanguageService.T("Opt_SdioIntegrateConfirm"), LanguageService.T(key), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (UpdateWorkBusy || !SdioState.TryBegin(action == SdioAction.Integrate)) return;
            // Do not expose a force-stop button during live driver installation.
            using var cancel = action == SdioAction.Integrate ? null : new System.Threading.CancellationTokenSource();
            s_sdioCts = cancel;
            // The currently displayed report and evidence must belong to the same run.
            s_sdioReadback = null;
            s_sdioLogDir = null;
            SdioState.SetStatusParts(StatusService.Part.Key(key));
            using var activity = StatusService.BeginKeyScope(key);
            try
            {
                if (action == SdioAction.Integrate && !await PrepareDriverBackupAsync())
                {
                    SdioState.SetStatusParts(StatusService.Part.Key("Opt_BackupFailedOrCancelled"));
                    activity.EndKey("Opt_BackupFailedOrCancelled");
                    return;
                }
                var result = await SdioService.RunDetailedAsync(action, cancel?.Token ?? default);
                var (started, exit, logDir) = (result.Started, result.ExitCode, result.LogDir);
                if (action == SdioAction.Integrate)
                {
                    s_sdioReadback = result.Readback;
                    if (started)
                    {
                        s_rescanPending = true;
                        s_deckOutcome = UpdateDeckOutcome.Partial;
                        UpdatesHubService.ReportDriverScan(null);
                        DriverHistoryService.Record("SDIO", "SDIO",
                            result.Readback is { Available: true } observed
                                ? $"Exit={exit}; WMI higher={observed.Higher}, lower={observed.Lower}, same={observed.Same}, unknown={observed.Unknown}; unconfirmed"
                                : $"Exit={exit}; WMI unconfirmed");
                    }
                }
                if (cancel?.IsCancellationRequested == true)
                {
                    SdioState.SetStatusParts(StatusService.Part.Key("Health_ToolCancelled")); activity.EndKey("Health_ToolCancelled");
                    if (started && System.IO.Directory.Exists(logDir)) s_sdioLogDir = logDir;
                    return;
                }
                if (started && System.IO.Directory.Exists(logDir)) s_sdioLogDir = logDir;
                if (exit == WingetService.NotApprovedExit)
                {
                    SdioState.SetStatusParts(StatusService.Part.Key("Tool_NotApproved")); activity.EndKey("Tool_NotApproved"); return;
                }
                var ok = started && exit == 0;
                var parts = ok ? new[] { StatusService.Part.Key("Mig_ResultUnconfirmed"), StatusService.Part.Literal(" · "), StatusService.Part.Format("Opt_SdioRunDone", logDir) }
                    : new[] { StatusService.Part.Format("Opt_SdioRunFailed", exit.ToString()) };
                SdioState.SetStatusParts(parts); activity.EndParts(parts);
            }
            catch (OperationCanceledException) when (cancel?.IsCancellationRequested == true)
            { SdioState.SetStatusParts(StatusService.Part.Key("Health_ToolCancelled")); activity.EndKey("Health_ToolCancelled"); }
            catch (Exception ex) { var parts = UserError.StatusParts(ex); activity.EndParts(parts); SdioState.SetStatusParts(parts); }
            finally { s_sdioCts = null; SdioState.End(); }
        }

        private void BtnDriverHistory_Click(object sender, RoutedEventArgs e)
        {
            var available = DriverHistoryService.TryLoad(out var list);
            var text = !available ? LanguageService.T("Mig_ResultUnconfirmed") : list.Count == 0 ? "—"
                : string.Join("\n", list.AsEnumerable().Reverse().Take(25).Select(h => $"{h.Time:yyyy-MM-dd HH:mm}  {h.Title} - {h.Source} - {h.Result}"));
            ThemedMessageBox.Show(text, LanguageService.T("Opt_SectionUpdates") + " · " + LanguageService.T("Home_RecentActivitySeeAll"), MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // 6.9.3: κουμπί «Εγκατάσταση SDI core» δίπλα στον κατασκευαστή (εμφανίζεται μόνο όταν λείπει το SDIO)
        private async Task DiscoverSdioAsync()
        {
            try
            {
                s_sdioPath = await SdioService.FindSdioAsync();
                s_sdioDiscoveryComplete = true;
                if (IsLoaded && ComboVendor.IsVisible) RefreshSdioUi();
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("SDIO discovery: " + ex.GetType().Name); }
        }

        private async void BtnInstallSdi_Click(object sender, RoutedEventArgs e)
        {
            if (UpdateWorkBusy || s_sdioPath != null) return;
            if (ThemedMessageBox.Show(LanguageService.T("Opt_SdioInstallConfirm"), LanguageService.T("Opt_SdioInstallBtn"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (UpdateWorkBusy || !SdioState.TryBegin(installing: true)) return;
            SdioState.SetStatusParts(StatusService.Part.Key("Opt_SdioInstallBtn"));
            try
            {
                bool ok = false;
                string? reason = null;
                await StatusService.RunOwnedAsync("Core_SoftwareChange", async () =>
                {
                    (ok, reason) = await WingetService.InstallSdioAsync();
                    await DiscoverSdioAsync();
                    return ok && s_sdioPath != null;
                }, failedKey: "Opt_SdioInstallFailed");
                SdioState.SetStatusParts(StatusService.Part.Key(ok && s_sdioPath != null ? "Opt_SdioInstalledOk" : "Opt_SdioInstallFailed"),
                    StatusService.Part.Literal(reason == null ? "" : " · " + reason));
            }
            catch (Exception ex) { SdioState.SetStatusParts(UserError.StatusParts(ex)); }
            finally { SdioState.End(); }
        }

        private async Task<bool> PrepareDriverBackupAsync()
        {
            using var scope = StatusService.BeginKeyScope("Opt_CreatingRestorePoint");
            try
            {
                // Require a recent restore point (or successful creation) and
                // actual exported driver files, not a best-effort attempt.
                var point = await RestoreGuardService.EnsureRecentAsync();
                bool ready = point == RestoreGuardResult.AlreadyRecent || point == RestoreGuardResult.Created ||
                    (point == RestoreGuardResult.Disabled && await SystemService.CreateRestorePointAsync());
                if (!ready) return false;
                scope.UpdateKey("Opt_DriverExporting");
                return DriverService.DriverBackupReady(ready, await DriverService.ExportCurrentDriversAsync());
            }
            catch { return false; }
        }

        private async void BtnInstallDriver_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: UnifiedDriverRow row } button || UpdateWorkBusy || s_rescanPending) return;

            if (row.VendorDownloadUrl != null)
            {
                // AMD/NVIDIA - ίδια φιλοσοφία με το ps1 original: ΚΑΝΕΝΑ αυτόματο install, μόνο άνοιγμα
                // της επίσημης σελίδας λήψης του κατασκευαστή σε browser (ο χρήστης τρέχει τον δικό του
                // επίσημο installer).
                OptimizerWpf.Services.ShellLauncher.Open(row.VendorDownloadUrl);
                return;
            }

            if (row.WuUpdate != null)
            {
                // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "η ενημέρωση των οδηγών συστήματος να μην γίνεται
                // αυτόματα") - πριν, το κλικ στο "Εγκατάσταση" ξεκινούσε αμέσως τη λήψη/εγκατάσταση
                // χωρίς καμία επιβεβαίωση (μοναδικό σημείο στην εφαρμογή χωρίς confirm dialog πριν από
                // εγκατάσταση οδηγού - ασυνεπές με το Catalog path παρακάτω, το οποίο ήδη ζητούσε
                // επιβεβαίωση). Τώρα ζητά ρητή επιβεβαίωση, ίδιο μοτίβο με το Catalog.
                var wuConfirm = ThemedMessageBox.Show(
                    $"{LanguageService.T("Opt_WuInstallConfirmPrefix")}{row.WuUpdate.Title}{LanguageService.T("Opt_WuInstallConfirmSuffix")}",
                    LanguageService.T("Opt_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (wuConfirm != MessageBoxResult.Yes) return;

                if (!AppScan.TryBegin(installing: true)) return;
                button.IsEnabled = false;
                try
                {
                if (!await PrepareDriverBackupAsync())
                {
                    ThemedMessageBox.Show(LanguageService.T("Opt_BackupFailedOrCancelled"), LanguageService.T("Opt_FailureTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                var installingText = $"{LanguageService.T("Opt_WuInstallingPrefix")}{row.WuUpdate.Title}";
                TxtDriverStatus.Text = installingText;
                using var activity = StatusService.BeginPartsScope(StatusService.Part.Key("Opt_WuInstallingPrefix"), StatusService.Part.Literal(row.WuUpdate.Title));
                bool installed;
                string? problem;
                try
                {
                    BeginUnconfirmedDriverMutation();
                    installed = await DriverService.InstallAndWaitAsync(row.WuUpdate.RowId);
                    problem = installed ? null : DriverService.LastInstallProblem;
                }
                catch (Exception ex) { installed = false; problem = UserError.Text(ex); }
                DriverHistoryService.Record(row.WuUpdate.Title, "Windows Update", installed ? "WUA reported success; activation not verified" : "failed");
                // 6.9.0: το αποτέλεσμα φαίνεται (κάρτα + γραμμή κατάστασης), η γραμμή δεν μένει «παγωμένη» στο «Εγκατάσταση…»
                var resultText = string.Format(LanguageService.T(installed ? "Opt_DriverWuDone" : "Opt_DriverWuFailed"), row.WuUpdate.Title);
                TxtDriverStatus.Text = resultText;
                activity.EndFormat(installed ? "Opt_DriverWuDone" : "Opt_DriverWuFailed", row.WuUpdate.Title);
                s_rescanPending = true;
                UpdatesHubService.ReportDriverScan(null);
                s_deckOutcome = UpdateDeckOutcomePolicy.AfterInstall(false, !installed, false);
                if (installed) { _driverUpdates.Remove(row); }
                else if (problem != null) ThemedMessageBox.Show(resultText + "\n\n" + problem, LanguageService.T("Opt_FailureTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                finally { button.IsEnabled = true; AppScan.End(); BtnCancelAppScan.Visibility = Visibility.Collapsed; }
                return;
            }
            if (row.CatalogCandidate == null) return;
            var candidate = row.CatalogCandidate;

            // Ρητό αίτημα χρήστη ("βρες λύσεις για τα ρίσκα και ενσωμάτωσε") - σημείο επαναφοράς πριν
            // από εγκατάσταση οδηγού από πηγή εκτός Windows Update (η WU έχει ήδη τη δική της
            // εσωτερική προστασία/rollback, το Catalog download όχι).
            // ΔΙΟΡΘΩΣΗ (γνωστό κενό #04 του roadmap: "δεν δημιουργείται αυτόματα σημείο επαναφοράς") -
            // πριν, το σημείο επαναφοράς ήταν ΞΕΧΩΡΙΣΤΗ, προαιρετική ερώτηση (YesNoCancel) - ο χρήστης
            // μπορούσε να απαντήσει "Όχι" και να προχωρήσει την εγκατάσταση χωρίς κανένα δίχτυ
            // ασφαλείας. Τώρα είναι ΑΥΤΟΜΑΤΟ μέρος της ίδιας επιβεβαίωσης εγκατάστασης (απλό Yes/No) -
            // η μόνη επιλογή που μένει είναι "θέλω να εγκαταστήσω αυτόν τον οδηγό;", όχι πια "θέλω ΚΑΙ
            // δίχτυ ασφαλείας;" σαν ξεχωριστό βήμα.
            var confirm = ThemedMessageBox.Show(
                $"{LanguageService.T("Opt_CatalogInstallConfirmPrefix")}{candidate.Title}{LanguageService.T("Opt_CatalogInstallConfirmMid")}{candidate.DeviceName}.\n\n" +
                LanguageService.T("Opt_CatalogInstallConfirmSuffix"),
                LanguageService.T("Opt_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            if (!AppScan.TryBegin(installing: true)) return;
            button.IsEnabled = false;
            try
            {
            if (!await PrepareDriverBackupAsync())
            {
                ThemedMessageBox.Show(LanguageService.T("Opt_BackupFailedOrCancelled"), LanguageService.T("Opt_FailureTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            using var activity = StatusService.BeginPartsScope(StatusService.Part.Key("Opt_DownloadVerifyInstallPrefix"), StatusService.Part.Literal(candidate.Title), StatusService.Part.Literal("..."));
            BeginUnconfirmedDriverMutation();
            bool ok;
            try { ok = await DriverService.InstallCatalogDriverAsync(candidate); }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Opt_FailureTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            DriverHistoryService.Record(candidate.Title, "Microsoft Update Catalog", ok ? "accepted; active version not necessarily verified" : "failed");
            activity.EndParts(new[] { StatusService.Part.Literal(candidate.Title + ": "), StatusService.Part.Key(!ok ? "Opt_DriverInstallFailedMsg" : DriverService.LastInstallVersionConfirmed ? "Drv_ReadbackOk" : "Drv_ReadbackPending") });

            s_rescanPending = true;
            UpdatesHubService.ReportDriverScan(null);
            s_deckOutcome = UpdateDeckOutcomePolicy.AfterInstall(false, !ok || !DriverService.LastInstallVersionConfirmed, false);
            if (ok)
            {
                _driverUpdates.Remove(row);
                if (_driverUpdates.Count == 0) BorderDriverResults.Visibility = Visibility.Collapsed;
                UpdatesHubService.ReportDriverScan(null);
                var readback = LanguageService.T(DriverService.LastInstallVersionConfirmed ? "Drv_ReadbackOk" : "Drv_ReadbackPending");
                ThemedMessageBox.Show($"{candidate.Title}\n{readback}\n\n{DriverService.LastInstallLog}", LanguageService.T("Opt_FilterDrivers"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                button.IsEnabled = true;
                ThemedMessageBox.Show(LanguageService.T("Opt_DriverInstallFailedMsg") + (DriverService.LastInstallProblem is { } why ? "\n\n" + why : ""),
                    LanguageService.T("Opt_FailureTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
            }
            finally
            {
                button.IsEnabled = true;
                AppScan.End();
                BtnCancelAppScan.Visibility = Visibility.Collapsed;
            }
        }

        // ===== Αντίγραφο Ασφαλείας Οδηγών - port του cardOpt5 =====

        private async void BtnDriverBackup_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog { Title = LanguageService.T("Opt_ChooseBackupFolder") };
            if (dialog.ShowDialog() != true) return;

            var destPath = System.IO.Path.Combine(dialog.FolderName, $"DriverBackup_{DateTime.Now:yyyy-MM-dd_HHmmss}_{Guid.NewGuid():N}");
            TxtDriverBackupStatus.Text = LanguageService.T("Opt_BackupInProgress");
            using var activity = StatusService.BeginKeyScope("Opt_DriverBackupBusy");
            BtnDriverBackup.IsEnabled = false;
            BtnDriverRestore.IsEnabled = false;

            bool ok = false;
            try { ok = await DriverService.BackupAsync(destPath); }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Driver backup: " + ex.GetType().Name); }
            finally
            {
                if (ok) activity.EndKeySuffix("Opt_BackupCompletedPrefix", destPath);
                else activity.EndKey("Opt_BackupFailedOrCancelled");
                BtnDriverBackup.IsEnabled = true;
                BtnDriverRestore.IsEnabled = true;
            }
            TxtDriverBackupStatus.Text = ok
                ? $"{LanguageService.T("Opt_BackupCompletedPrefix")}{destPath}"
                : LanguageService.T("Opt_BackupFailedOrCancelled");
        }

        private async void BtnDriverRestore_Click(object sender, RoutedEventArgs e)
        {
            if (UpdateWorkBusy) return;
            var dialog = new OpenFolderDialog { Title = LanguageService.T("Opt_ChooseRestoreFolder") };
            if (dialog.ShowDialog() != true) return;
            BtnDriverBackup.IsEnabled = BtnDriverRestore.IsEnabled = false;
            TxtDriverBackupStatus.Text = LanguageService.T("Opt_ScanInProgress");
            DriverService.DriverRestoreReview? review = null;
            try { review = await Task.Run(() => DriverService.InspectDriverRestore(dialog.FolderName)); }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Driver review: " + ex.GetType().Name); }
            finally { BtnDriverBackup.IsEnabled = BtnDriverRestore.IsEnabled = true; }
            if (!IsLoaded) return;
            if (review == null)
            {
                TxtDriverBackupStatus.Text = LanguageService.T("Drv_BackupRejected");
                return;
            }
            if (UpdateWorkBusy) { TxtDriverBackupStatus.Text = LanguageService.T("Opt_Rescan"); return; }
            var integrity = LanguageService.T(review.Manifest == DriverBackupManifest.Check.Valid
                ? "Drv_ReviewManifest" : "Drv_ReviewLegacy");
            var preview = new System.Text.StringBuilder();
            preview.AppendLine($"{LanguageService.T("Opt_RestoreConfirmPrefix")}{review.Source}{LanguageService.T("Opt_RestoreConfirmSuffix")}");
            preview.AppendLine().AppendLine(integrity).AppendLine($"INF: {review.InfPaths.Count}");
            foreach (var inf in review.InfPaths.Take(10)) preview.AppendLine("• " + inf);
            if (review.InfPaths.Count > 10) preview.AppendLine($"… 10/{review.InfPaths.Count}");
            preview.AppendLine().AppendLine(LanguageService.T("Opt_DriverExporting")).Append(LanguageService.T("DryRun_Footer"));
            var confirm = ThemedMessageBox.Show(preview.ToString(), LanguageService.T("DryRun_Title"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) { TxtDriverBackupStatus.Text = LanguageService.T("Health_ToolCancelled"); return; }
            if (UpdateWorkBusy || !AppScan.TryBegin(installing: true)) return;

            TxtDriverBackupStatus.Text = LanguageService.T("Opt_RestoreInProgress");
            using var activity = StatusService.BeginKeyScope("Opt_RestoringDrivers");
            BtnDriverBackup.IsEnabled = false;
            BtnDriverRestore.IsEnabled = false;

            var result = DriverService.DriverRestoreResult.NotRun;
            try { result = await DriverService.RestoreReviewedAsync(review); }
            catch (Exception ex)
            {
                BeginUnconfirmedDriverMutation();
                System.Diagnostics.Trace.TraceWarning("Driver restore: " + ex.GetType().Name);
            }
            finally
            {
                if (result.Rejected) activity.EndKey("Drv_BackupRejected");
                else if (!result.Ran) activity.EndKey("Opt_RestoreFailed");
                else
                {
                    var parts = new List<StatusService.Part> { StatusService.Part.Key(result.Success ? "Opt_RestoreCompleted" : "Opt_RestoreFailed"),
                        StatusService.Part.Key(result.Success ? "Opt_RestoreCommandsDone" : "Opt_RestorePartialChanges") };
                    if (result.RestartRequired) { parts.Add(StatusService.Part.Literal(" ")); parts.Add(StatusService.Part.Key("Opt_RestartRequiredAfterUpdates")); }
                    activity.EndParts(parts);
                }
                if (result.Ran)
                {
                    s_rescanPending = true;
                    UpdatesHubService.ReportDriverScan(null);
                    s_deckOutcome = UpdateDeckOutcomePolicy.AfterInstall(false, !result.Success, result.RestartRequired);
                }
                BtnDriverBackup.IsEnabled = true;
                BtnDriverRestore.IsEnabled = true;
                AppScan.End();
            }
            TxtDriverBackupStatus.Text = result.Rejected ? LanguageService.T("Drv_BackupRejected")
                : !result.Ran ? LanguageService.T("Opt_RestoreFailed")
                : (result.Success ? LanguageService.T("Opt_RestoreCompleted") : LanguageService.T("Opt_RestoreFailed")) + " " +
                  string.Format(LanguageService.T("Drv_RestoreSummary"), result.Applied, result.Unchanged, result.Failed) +
                  (result.Success ? LanguageService.T("Opt_RestoreCommandsDone") : LanguageService.T("Opt_RestorePartialChanges")) +
                  (result.RestartRequired ? " " + LanguageService.T("Opt_RestartRequiredAfterUpdates") : "");
        }

        // ===== Καθαρισμός Αποθήκης Οδηγών - port του cardDriverStore =====

        private async void BtnScanDriverStore_Click(object sender, RoutedEventArgs e)
        {
            ProgressDriverStore.Visibility = Visibility.Visible;
            BtnScanDriverStore.IsEnabled = false;
            TxtDriverStoreStatus.Text = LanguageService.T("Opt_DriverStoreScanInProgress");
            using var activity = StatusService.BeginKeyScope("Opt_ScanningDriverStore");
            _driverStoreEntries.Clear();

            // ΔΙΟΡΘΩΣΗ - roadmap "Καμία επαναφορά progress bar σε exception" - ίδιο μοτίβο διόρθωσης
            // με το BtnScanWinget_Click παραπάνω.
            try
            {
                var all = await DriverService.ScanStoreAsync();

                // Λογική WMT 6.6: κρατάμε ό,τι είναι σε χρήση, μετά υψηλότερη έκδοση, μετά ημερομηνία (βλ. SelectOldDrivers).
                var duplicates = DriverService.SelectOldDrivers(all).ToList();

                foreach (var d in duplicates) _driverStoreEntries.Add(d);
                var parts = duplicates.Count == 0
                    ? new[] { StatusService.Part.Key("Opt_NoDuplicateDriversFound") }
                    : new[] { StatusService.Part.Key("Opt_DuplicateDriversFoundPrefix"), StatusService.Part.Literal(duplicates.Count.ToString()), StatusService.Part.Key("Opt_DuplicateDriversFoundSuffix") };
                activity.EndParts(parts);
                TxtDriverStoreStatus.Text = StatusService.RenderParts(parts);
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex, "Opt_ScanFailed"));
                TxtDriverStoreStatus.Text = $"{LanguageService.T("Opt_ScanFailed")}{UserError.Text(ex)}";
            }
            finally
            {
                ProgressDriverStore.Visibility = Visibility.Collapsed;
                BtnScanDriverStore.IsEnabled = true;
                s_driverStoreStatusCache = TxtDriverStoreStatus.Text;
            }
        }

        private async void BtnDeleteStoreDriver_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: DriverStoreEntry entry } button) return;
            button.IsEnabled = false;
            var ok = await StatusService.RunOwnedAsync("Core_SoftwareChange",
                () => DriverService.DeleteStoreDriverAsync(entry.Driver));
            if (ok) _driverStoreEntries.Remove(entry);
            else
            {
                button.IsEnabled = true;
                ThemedMessageBox.Show($"{LanguageService.T("Opt_DriverDeleteFailedPrefix")}{entry.OriginalFileName}{LanguageService.T("Opt_DriverDeleteFailedSuffix")}",
                    LanguageService.T("Opt_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

    }

    // Ενοποιημένη γραμμή προβολής που "τυλίγει" είτε ένα DriverUpdate (Windows Update) είτε ένα
    // CatalogCandidate (Microsoft Update Catalog) - επιτρέπει ΜΙΑ κοινή λίστα/ένα κοινό DataTemplate
    // στο XAML, με το κουμπί εγκατάστασης να δρομολογείται στη σωστή πηγή ανάλογα με ποιο από τα δύο
    // είναι μη-null (βλ. BtnInstallDriver_Click).
    // Επικεφαλίδα κατηγορίας στην ενιαία λίστα ενημερώσεων (Εφαρμογές / Windows / Οδηγοί)
    public sealed class UpdateGroupHeader
    {
        public string Title { get; }
        public UpdateGroupHeader(string key, int count) { Title = $"{LanguageService.T(key)} ({count})"; }
    }

    public class UnifiedDriverRow : System.ComponentModel.INotifyPropertyChanged
    {
        // 6.9.1: επιλογή για «Ενημέρωση επιλεγμένων», φίλτρα κατασκευαστή και preview/beta/μη-WHQL
        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsSelected))); }
        }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        public string? Vendor { get; init; }
        public bool IsPreview { get; init; }
        public bool CanSelect => VendorDownloadUrl == null && (WuUpdate != null || CatalogCandidate != null);
        private static readonly System.Text.RegularExpressions.Regex PreviewRx = new(@"\b(preview|beta|insider|prerelease|pre-release|test)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);
        // Τίτλοι του Microsoft Update Catalog: "Realtek - Net - 10.1" -> "Realtek"
        public static string? VendorFromTitle(string? title)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;
            var i = title.IndexOf(" - ", StringComparison.Ordinal);
            var v = (i > 0 ? title[..i] : title.Split(' ')[0]).Trim();
            return v.Length is > 1 and < 40 ? v : null;
        }

        public static bool LooksPreview(string? title, bool? whql) => whql == false || (title != null && PreviewRx.IsMatch(title));
        public string Title { get; init; } = "";
        public string SubText { get; init; } = "";
        public string SourceBadge { get; init; } = "";
        public string ActionLabel { get; init; } = LanguageService.T("Bloatware_Install");
        public DriverUpdate? WuUpdate { get; init; }
        public CatalogCandidate? CatalogCandidate { get; init; }
        // AMD/NVIDIA - port του Start-DriverScan (βλ. DriverService.ScanVendorSourcesAsync). ΚΑΝΕΝΑ
        // αυτόματο install, μόνο "Λήψη" ανοίγει την επίσημη σελίδα του κατασκευαστή (ίδια φιλοσοφία με
        // το ps1 original - ο χρήστης εγκαθιστά ο ίδιος μέσω του επίσημου installer του κατασκευαστή).
        public string? VendorDownloadUrl { get; init; }
    }

    // Bindable row wrapping a WingetUpdate with a checkbox state (WingetUpdate itself is an
    // immutable record - IsSelected needs to be a real, notifying property for the "Επιλογή Όλων"
    // checkbox to be able to check/uncheck every row programmatically and have the UI follow).
    public class WingetUpdateRow : INotifyPropertyChanged
    {
        public WingetUpdate Update { get; }
        // 6.9.1: Windows Update γραμμές δεν έχουν Απεγκατάσταση/Παράβλεψη
        // 6.9.3: κατασκευαστής για το φίλτρο: πρόθεμα του winget id ("Mozilla.Firefox" -> "Mozilla")
        public string? Vendor => string.Equals(Update.Source, "winget", StringComparison.OrdinalIgnoreCase) && Update.Id.IndexOf('.') is var i and > 0 && i < 30 ? Update.Id[..i] : null;
        public bool ShowAppActions => !Update.ReviewOnly && !string.Equals(Update.Source, "windowsupdate", StringComparison.OrdinalIgnoreCase);
        public bool CanSelect => !Update.ReviewOnly && Update.Source is not ("npm" or "pnpm" or "cargo" or "dotnet") &&
            (Update.Source != "psmodule" || WingetService.TryModuleTarget(Update.AvailableVersion, out _));
        public string ManualUpdateNote => Update.ReviewOnly ? LanguageService.T("Mig_ResultUnconfirmed") : CanSelect ? "" : LanguageService.T("Opt_ManualUpdateRequired");

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value && CanSelect; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected))); }
        }

        // ΝΕΟ - roadmap "winget pin": μονόδρομη ένδειξη (καμία σάρωση τρέχουσας κατάστασης pin -
        // θα χρειαζόταν ξεχωριστό "winget pin list" query ανά γραμμή, περιττή πολυπλοκότητα) - μόλις
        // ο χρήστης πατήσει "Καρφίτσωμα" και το winget pin add πετύχει, το κουμπί δείχνει
        // επιβεβαίωση και απενεργοποιείται, βλ. BtnPinWingetApp_Click.
        private bool _isPinned;
        public bool IsPinned
        {
            get => _isPinned;
            set { _isPinned = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPinned))); }
        }

        public WingetUpdateRow(WingetUpdate update) => Update = update;

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
