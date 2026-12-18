using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class AdvancedView : UserControl
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        // ΔΙΟΡΘΩΣΗ (bug εντοπίστηκε - χρήστης ανέφερε: "τα αποτελέσματα των σαρώσεων χάνονται όταν
        // αλλάζω καρτέλα") - static αντί για instance, ίδιο μοτίβο με OptimizationView/SystemView -
        // κάθε αλλαγή καρτέλας δημιουργεί ΝΕΟ AdvancedView (βλ. MainWindow.ShowTabContent).
        private static readonly ObservableCollection<GhostDeviceInfo> _ghostDevices = new();
        private static readonly ObservableCollection<ScheduledTaskRow> _scheduledTasks = new();
        private static readonly ScanState GhostScan = new();
        private static readonly ScanState ScheduledScan = new();

        private void RefreshInventoryStatus()
        {
            if (GhostScan.Status != null) TxtGhostStatus.Text = GhostScan.Status;
            if (ScheduledScan.Status != null) TxtScheduledTasksStatus.Text = ScheduledScan.Status;
            ListGhostDevices.IsEnabled = !GhostScan.Busy;
            ListScheduledTasks.IsEnabled = !ScheduledScan.Busy;
        }
        // Instance (ΟΧΙ static) - φορτώνεται αυτόματα ξανά κάθε φορά (LoadWslAsync παρακάτω), ο
        // χρήστης θέλει τη φρέσκια κατάσταση των διανομών WSL, όχι παλιό στιγμιότυπο.
        private readonly ObservableCollection<WslDistroRow> _wslDistros = new();
        private System.Threading.CancellationTokenSource? _inventoryLifetime;
        private bool _bootReading, _usbReading;

        public AdvancedView() : this(false) { }

        internal AdvancedView(bool deferNestedCards)
        {
            InitializeComponent();
            if (!deferNestedCards) TabLayout.MaterializeAllDeferredCards(this);
            ListGhostDevices.ItemsSource = _ghostDevices;
            ListScheduledTasks.ItemsSource = _scheduledTasks;
            ListWslDistros.ItemsSource = _wslDistros;
            RefreshInventoryStatus();
            Loaded += (_, _) =>
            {
                GhostScan.Changed -= RefreshInventoryStatus;
                ScheduledScan.Changed -= RefreshInventoryStatus;
                GhostScan.Changed += RefreshInventoryStatus;
                ScheduledScan.Changed += RefreshInventoryStatus;
                _inventoryLifetime ??= new System.Threading.CancellationTokenSource();
                RefreshInventoryStatus();
            };
            Unloaded += (_, _) =>
            {
                GhostScan.Changed -= RefreshInventoryStatus;
                ScheduledScan.Changed -= RefreshInventoryStatus;
                var lifetime = _inventoryLifetime;
                _inventoryLifetime = null;
                lifetime?.Cancel();
                lifetime?.Dispose();
                _bootReading = _usbReading = false;
                BtnRefreshBootTimeline.IsEnabled = BtnRefreshUsbHistory.IsEnabled = true;
            };
            Loaded += async (_, _) =>
            {
                try
                {
                    var lifetime = _inventoryLifetime;
                    if (ListBootTimeline.IsVisible) await LoadBootTimelineAsync();
                    if (!IsLoaded || !ReferenceEquals(lifetime, _inventoryLifetime)) return;
                    if (ListUsbHistory.IsVisible) await RefreshUsbHistoryAsync();
                    if (!IsLoaded || !ReferenceEquals(lifetime, _inventoryLifetime)) return;
                    if (TxtAutologonStatus.IsVisible) RefreshAutologonStatus();
                    // WSL starts collapsed intentionally. Parent membership,
                    // not visibility, distinguishes a selected WSL card.
                    if (BorderWsl.Parent != null) await LoadWslAsync();
                }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Advanced view inventory: " + ex.GetType().Name); }
            };
        }

        // ΝΕΟ - roadmap "WSL2 manager" - βλ. σχόλιο στο XAML/WslService.cs. Η κάρτα μένει Collapsed
        // (default στο XAML) αν το WSL δεν είναι καν εγκατεστημένο στο μηχάνημα - άσκοπο να δείχνει
        // κενή κάρτα "καμία διανομή" σε ένα σύστημα χωρίς WSL καθόλου.
        private async System.Threading.Tasks.Task LoadWslAsync()
        {
            if (!await WslService.IsAvailableAsync() || !IsLoaded || BorderWsl.Parent == null) return;
            BorderWsl.Visibility = Visibility.Visible;
            await RefreshWslAsync();
        }

        private bool _wslBusy;
        private async System.Threading.Tasks.Task RefreshWslAsync()
        {
            if (_wslBusy || !IsLoaded) return;
            _wslBusy = true;
            BorderWsl.IsEnabled = false;
            try
            {
                TxtWslStatus.Text = LanguageService.T("Wsl_Working");
                var ok = await RefreshWslCoreAsync();
                if (IsLoaded) TxtWslStatus.Text = ok ? "" : LanguageService.T("Wsl_ActionFailed");
            }
            finally { _wslBusy = false; BorderWsl.IsEnabled = true; }
        }

        private async System.Threading.Tasks.Task<bool> RefreshWslCoreAsync()
        {
            var distros = await WslService.ListDistrosAsync();
            if (!IsLoaded) return false;
            _wslDistros.Clear();
            if (distros == null) return false;
            foreach (var d in distros) _wslDistros.Add(new WslDistroRow(d));
            return true;
        }

        private async System.Threading.Tasks.Task RunWslActionAsync(
            Func<System.Threading.Tasks.Task<bool>> action, bool refresh = true,
            string progress = "Wsl_Working", string? success = null)
        {
            if (_wslBusy || !IsLoaded) return;
            _wslBusy = true;
            BorderWsl.IsEnabled = false;
            try
            {
                TxtWslStatus.Text = LanguageService.T(progress);
                var ok = await StatusService.RunOwnedAsync("Core_SoftwareChange", action, "Wsl_ActionFailed");
                if (!IsLoaded) return;
                if (refresh) ok = await RefreshWslCoreAsync() && ok;
                if (IsLoaded) TxtWslStatus.Text = ok
                    ? (success == null ? "" : LanguageService.T(success))
                    : LanguageService.T("Wsl_ActionFailed");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("WSL action failed: " + ex.GetType().Name);
                if (IsLoaded) TxtWslStatus.Text = LanguageService.T("Wsl_ActionFailed");
            }
            finally { _wslBusy = false; BorderWsl.IsEnabled = true; }
        }

        private async void BtnRefreshWsl_Click(object sender, RoutedEventArgs e) => await RefreshWslAsync();

        private void BtnWslOpenShell_Click(object sender, RoutedEventArgs e)
        {
            if (_wslBusy || sender is not Button { Tag: WslDistroRow row }) return;
            if (!WslService.OpenShell(row.Distro.Name)) TxtWslStatus.Text = LanguageService.T("Wsl_ActionFailed");
        }

        private async void BtnWslSetDefault_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: WslDistroRow row }) return;
            await RunWslActionAsync(() => WslService.SetDefaultAsync(row.Distro.Name));
        }

        private async void BtnWslTerminate_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: WslDistroRow row }) return;
            await RunWslActionAsync(() => WslService.TerminateAsync(row.Distro.Name));
        }

        private async void BtnWslUnregister_Click(object sender, RoutedEventArgs e)
        {
            if (_wslBusy || sender is not Button { Tag: WslDistroRow row }) return;
            if (ThemedMessageBox.Show($"{LanguageService.T("Wsl_UnregisterConfirmPrefix")}{row.Distro.Name}{LanguageService.T("Wsl_UnregisterConfirmSuffix")}",
                    LanguageService.T("Adv_WarningTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await RunWslActionAsync(() => WslService.UnregisterAsync(row.Distro.Name));
        }

        private async void BtnWslShutdownAll_Click(object sender, RoutedEventArgs e) =>
            await RunWslActionAsync(WslService.ShutdownAllAsync);

        private async void BtnWslUpdate_Click(object sender, RoutedEventArgs e) =>
            await RunWslActionAsync(WslService.UpdateAsync, refresh: false, progress: "Wsl_Updating", success: "Wsl_UpdateDone");

        // ΝΕΟ - roadmap "RGB conflict detector" - βλ. σχόλιο στο XAML/RgbConflictService.cs.
        private void BtnCheckRgbConflicts_Click(object sender, RoutedEventArgs e)
        {
            var found = RgbConflictService.DetectRunning();
            if (found.Count == 0)
            {
                TxtRgbResult.Text = LanguageService.T("Rgb_NoneFound");
            }
            else if (found.Count == 1)
            {
                TxtRgbResult.Text = $"{LanguageService.T("Rgb_OneFoundPrefix")}{found[0].Vendor}.";
            }
            else
            {
                TxtRgbResult.Text = $"{LanguageService.T("Rgb_ConflictPrefix")}{string.Join(", ", found.Select(f => f.Vendor))}. {LanguageService.T("Rgb_ConflictSuffix")}";
            }
        }

        // ΝΕΟ - roadmap "Βοηθός ρύθμισης Autologon".
        private void RefreshAutologonStatus() =>
            TxtAutologonStatus.Text = AdvancedToolsService.IsAutologonEnabled()
                ? LanguageService.T("Advanced_AutologonStatusOn")
                : LanguageService.T("Advanced_AutologonStatusOff");

        private void BtnEnableAutologon_Click(object sender, RoutedEventArgs e)
            => ShellLauncher.Open("https://learn.microsoft.com/en-us/sysinternals/downloads/autologon");

        private void BtnDisableAutologon_Click(object sender, RoutedEventArgs e)
        {
            var ok = AdvancedToolsService.DisableAutologon();
            ThemedMessageBox.Show(LanguageService.T(ok ? "Advanced_AutologonDisableDone" : "Advanced_AutologonDisableFailed"),
                LanguageService.T("Advanced_Autologon"), MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
            RefreshAutologonStatus();
        }

        // ΝΕΟ - roadmap "Γρήγορες συντομεύσεις σε δημοφιλή optional features".
        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "τα κουμπιά των πρόσθετων λειτουργιών δεν είναι διακριτά") - ίδιο
        // γνωστό bug-class με το BtnCheckMsStore/BtnScanWinget αλλού στην εφαρμογή: το FlatButtonStyle's
        // Background (BtnDefaultBrush) είναι πολύ κοντά στο χρώμα φόντου της ίδιας της κάρτας σε
        // αρκετά θέματα - "χανόταν". Επιπλέον, το ControlTemplate του FlatButtonStyle ΑΓΝΟΕΙ όποιο
        // BorderBrush/BorderThickness οριστεί στο instance (hardcoded DynamicResource μέσα στο ίδιο
        // το template, όχι TemplateBinding) - δεν μπορεί να διορθωθεί απλά προσθέτοντας περίγραμμα σε
        // κάθε chip. Το AccentButtonStyle (συμπαγές accent χρώμα) είναι ΠΑΝΤΑ ορατά διαφορετικό από
        // το φόντο κάθε κάρτας σε κάθε θέμα, εξ ορισμού - ίδια λύση με τα δύο παραπάνω κουμπιά.
        // ΝΕΟ - roadmap "Χρονοδιάγραμμα εκκίνησης".
        private async System.Threading.Tasks.Task LoadBootTimelineAsync()
        {
            if (_bootReading || _inventoryLifetime is not { IsCancellationRequested: false } lifetime ||
                !ListBootTimeline.IsVisible) return;
            var ct = lifetime.Token;
            _bootReading = true;
            BtnRefreshBootTimeline.IsEnabled = false;
            TxtNoBootTimeline.Text = LanguageService.T("Adv_Scanning");
            TxtNoBootTimeline.Visibility = Visibility.Visible;
            ListBootTimeline.ItemsSource = null;
            try
            {
                var entries = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                    () => System.Threading.Tasks.Task.Run(() => AdvancedToolsService.GetRecentBootTimes(ct: ct), ct), ct: ct);
                if (ct.IsCancellationRequested || !IsLoaded || !ReferenceEquals(lifetime, _inventoryLifetime)) return;
                ListBootTimeline.ItemsSource = entries.Select(b => new BootTimelineRow(
                    $"{b.When:yyyy-MM-dd HH:mm}", $"{b.Seconds:0.#}s")).ToList();
                TxtNoBootTimeline.Text = LanguageService.T("Advanced_BootTimelineEmpty");
                TxtNoBootTimeline.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (System.OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (System.Exception ex)
            {
                if (ReferenceEquals(lifetime, _inventoryLifetime))
                    TxtNoBootTimeline.Text = LanguageService.T("Adv_Failed");
                System.Diagnostics.Trace.TraceWarning("Boot timeline: " + ex.GetType().Name);
            }
            finally
            {
                if (ReferenceEquals(lifetime, _inventoryLifetime))
                {
                    _bootReading = false;
                    BtnRefreshBootTimeline.IsEnabled = true;
                }
            }
        }

        private async void BtnRefreshBootTimeline_Click(object sender, RoutedEventArgs e) => await LoadBootTimelineAsync();

        private record BootTimelineRow(string When, string Seconds);

        // ===== Συντήρηση & Διάγνωση =====

        private async void BtnFullMaintenance_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Adv_FullMaintenanceConfirm"),
                    LanguageService.T("Adv_WarningTitle"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (sender is Button button) button.IsEnabled = false;
            using var busy = StatusService.BeginKeyScope("Adv_MaintenanceStarted");
            TxtMaintenanceStatus.Text = LanguageService.T("Adv_MaintenanceStarted");
            try
            {
                var guard = await RestoreGuardService.EnsureRecentAsync();
                if (guard == RestoreGuardResult.Failed)
                {
                    TxtMaintenanceStatus.Text = LanguageService.T("Health_DeletePartialFailed");
                    return;
                }
                var result = await AdvancedToolsService.FullMaintenanceAsync();
                TxtMaintenanceStatus.Text = LanguageService.T(result.Success ? "Adv_Enabled" : "Adv_Failed");
                ThemedMessageBox.Show(result.Output, LanguageService.T("Adv_MaintenanceStarted"),
                    MessageBoxButton.OK, result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
            catch (System.Exception ex) { TxtMaintenanceStatus.Text = UserError.Text(ex); }
            finally { if (sender is Button b) b.IsEnabled = true; }
        }
        private void BtnEnablePrivileges_Click(object sender, RoutedEventArgs e) { var ok = AdvancedToolsService.EnablePrivilege("SeDebugPrivilege"); TxtMaintenanceStatus.Text = ok ? LanguageService.T("Adv_Enabled") : LanguageService.T("Adv_Failed"); }
        private async void BtnNetworkReset_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Confirm_NetworkReset"), LanguageService.T("Adv_WarningTitle"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await RunObservedMaintenanceAsync(sender, "Adv_NetworkResetStarted", AdvancedToolsService.NetworkResetAsync);
        }

        // The button stays disabled until the real exit; only a confirmed exit reads as completed.
        private async System.Threading.Tasks.Task RunObservedMaintenanceAsync(object sender, string startedKey,
            System.Func<System.Threading.Tasks.Task<bool>> run, string workKey = "Core_Repair")
        {
            if (sender is not System.Windows.Controls.Button button || !button.IsEnabled) return;
            button.IsEnabled = false;
            try
            {
                TxtMaintenanceStatus.Text = LanguageService.T(startedKey);
                var confirmed = await StatusService.RunOwnedAsync(workKey, run);
                TxtMaintenanceStatus.Text = LanguageService.T(confirmed ? "Adv_Completed" : "Adv_OpNotConfirmed");
            }
            catch (System.Exception ex) { TxtMaintenanceStatus.Text = UserError.Text(ex); }
            finally { button.IsEnabled = true; }
        }

        private void BtnClearEventLogs_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Adv_ClearLogsConfirm"), LanguageService.T("Adv_WarningTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            var count = AdvancedToolsService.ClearEventLogs();
            TxtMaintenanceStatus.Text = $"{LanguageService.T("Adv_LogsClearedPrefix")}{count}{LanguageService.T("Adv_LogsClearedSuffix")}";
        }

        private bool _gcInFlight;
        private async void BtnGc_Click(object sender, RoutedEventArgs e)
        {
            if (_gcInFlight) return;
            _gcInFlight = true;
            var button = sender as System.Windows.Controls.Button;
            if (button != null) button.IsEnabled = false;
            using var activity = StatusService.BeginKeyScope("Core_Memory");
            try
            {
                await GearWinCore.RunAsync(CoreWork.Memory,
                    () => System.Threading.Tasks.Task.Run(AdvancedToolsService.CollectGarbage));
                activity.EndKey("Adv_Completed");
                if (IsLoaded) TxtMaintenanceStatus.Text = LanguageService.T("Adv_Completed");
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                if (IsLoaded) TxtMaintenanceStatus.Text = UserError.Text(ex);
            }
            finally
            {
                _gcInFlight = false;
                if (button != null) button.IsEnabled = true;
            }
        }
        private void BtnDeviceManager_Click(object sender, RoutedEventArgs e) => AdvancedToolsService.OpenDeviceManager();
        private void BtnWuTroubleshoot_Click(object sender, RoutedEventArgs e) => AdvancedToolsService.OpenWindowsUpdateTroubleshooter();
        private async void BtnResetWuServices_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Confirm_WindowsUpdateReset"), LanguageService.T("Adv_WarningTitle"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await RunObservedMaintenanceAsync(sender, "Adv_WuResetStarted", AdvancedToolsService.ResetWindowsUpdateServicesAsync);
        }
        private async void BtnCleanXbox_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.Button button || !button.IsEnabled) return;
            if (ThemedMessageBox.Show(LanguageService.T("Confirm_XboxCredentials"), LanguageService.T("Adv_WarningTitle"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            button.IsEnabled = false;
            try
            {
                AdvancedToolsService.CredentialCleanupResult result = default!;
                await StatusService.RunOwnedAsync("Core_Repair", async () =>
                {
                    result = await AdvancedToolsService.CleanXboxCredentialsAsync();
                    return result.Listed && result.Failed == 0;
                });
                TxtMaintenanceStatus.Text = !result.Listed ? LanguageService.T("Adv_XboxListFailed")
                    : result.Failed > 0 ? string.Format(LanguageService.T("Adv_XboxPartial"), result.Removed, result.Failed)
                    : $"{LanguageService.T("Adv_XboxClearedPrefix")}{result.Removed}{LanguageService.T("Adv_XboxClearedSuffix")}";
            }
            finally { button.IsEnabled = true; }
        }
        private async void BtnInstallGpedit_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Confirm_GroupPolicyInstall"), LanguageService.T("Adv_WarningTitle"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await RunObservedMaintenanceAsync(sender, "Adv_InstallStarted", AdvancedToolsService.InstallGroupPolicyEditorAsync);
        }

        // ===== Εργαλειοθήκη =====

        private void BtnNativeDiagnostic_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.Button { Tag: string id }) return;
            if (!AdvancedToolsService.OpenDiagnostic(id))
                ThemedMessageBox.Show(LanguageService.T("Opt_Unknown"), LanguageService.T("Sys_ErrorTitle"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void BtnSnip_Click(object sender, RoutedEventArgs e) => AdvancedToolsService.OpenSnippingTool();
        private void BtnNotepad_Click(object sender, RoutedEventArgs e) => AdvancedToolsService.OpenNotepad();
        private void BtnCalc_Click(object sender, RoutedEventArgs e) => AdvancedToolsService.OpenCalculator();
        private void BtnControlPanel_Click(object sender, RoutedEventArgs e) => AdvancedToolsService.OpenControlPanel();
        private void BtnTaskMgr_Click(object sender, RoutedEventArgs e) => AdvancedToolsService.OpenTaskManager();

        private void BtnRegedit_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Adv_RegeditConfirm"), LanguageService.T("Adv_CautionTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            AdvancedToolsService.OpenRegistryEditor();
        }

        private void BtnGpuReset_Click(object sender, RoutedEventArgs e) => AdvancedToolsService.GpuDriverSoftReset();

        // ===== Συσκευές-Φαντάσματα =====

        // ΝΕΟ - roadmap "ιστορικό συσκευών USB" - βλ. UsbHistoryService, καθαρά ενημερωτικό.
        private async System.Threading.Tasks.Task RefreshUsbHistoryAsync()
        {
            if (_usbReading || _inventoryLifetime is not { IsCancellationRequested: false } lifetime ||
                !ListUsbHistory.IsVisible) return;
            var ct = lifetime.Token;
            _usbReading = true;
            BtnRefreshUsbHistory.IsEnabled = false;
            TxtUsbHistoryStatus.Text = LanguageService.T("Adv_Scanning");
            TxtUsbHistoryStatus.Visibility = Visibility.Visible;
            ListUsbHistory.ItemsSource = null;
            try
            {
                var entries = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                    () => System.Threading.Tasks.Task.Run(() => UsbHistoryService.GetHistory(ct), ct), ct: ct);
                if (ct.IsCancellationRequested || !IsLoaded || !ReferenceEquals(lifetime, _inventoryLifetime)) return;
                ListUsbHistory.ItemsSource = entries;
                TxtUsbHistoryStatus.Text = $"{LanguageService.T("Adv_GhostFoundPrefix")}{entries.Count}{LanguageService.T("Adv_GhostFoundSuffix")}";
            }
            catch (System.OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (System.Exception ex)
            {
                if (ReferenceEquals(lifetime, _inventoryLifetime))
                    TxtUsbHistoryStatus.Text = LanguageService.T("Adv_Failed");
                System.Diagnostics.Trace.TraceWarning("USB inventory: " + ex.GetType().Name);
            }
            finally
            {
                if (ReferenceEquals(lifetime, _inventoryLifetime))
                {
                    _usbReading = false;
                    BtnRefreshUsbHistory.IsEnabled = true;
                }
            }
        }
        private async void BtnRefreshUsbHistory_Click(object sender, RoutedEventArgs e) => await RefreshUsbHistoryAsync();

        private async void BtnScanGhostDevices_Click(object sender, RoutedEventArgs e)
        {
            if (!GhostScan.TryBegin()) return;
            using var status = StatusService.BeginKeyScope("Adv_ScanningGhostDevices");
            try
            {
                GhostScan.SetStatusParts(StatusService.Part.Key("Adv_Scanning"));
                _ghostDevices.Clear();
                var results = await GearWinCore.RunAsync(CoreWork.Diagnostics, AdvancedToolsService.ScanGhostDevicesAsync);
                foreach (var device in results) _ghostDevices.Add(device);
                var parts = new[] { StatusService.Part.Key("Adv_GhostFoundPrefix"), StatusService.Part.Literal(results.Count.ToString()), StatusService.Part.Key("Adv_GhostFoundSuffix") };
                GhostScan.SetStatusParts(parts);
                status.EndParts(parts);
            }
            catch (Exception ex)
            {
                _ghostDevices.Clear();
                GhostScan.SetStatusParts(StatusService.Part.Key("Adv_Failed"));
                status.EndKey("Adv_Failed");
                System.Diagnostics.Trace.TraceWarning("Ghost inventory: " + ex.GetType().Name);
            }
            finally { GhostScan.End(); }
        }

        // ΔΙΟΡΘΩΣΗ (ρητό αίτημα από deep review §0.4ιβ - ο ps1 original δεν είχε confirm dialog εδώ):
        // προστέθηκε επιβεβαίωση πριν την αφαίρεση.
        private async void BtnRemoveGhostDevice_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: GhostDeviceInfo device } button) return;
            if (ThemedMessageBox.Show($"{LanguageService.T("Adv_RemoveGhostPrefix")}{device.FriendlyName}{LanguageService.T("Adv_RemoveGhostSuffix")}", LanguageService.T("Adv_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            button.IsEnabled = false;
            var ok = await StatusService.RunOwnedAsync("Core_SoftwareChange",
                () => AdvancedToolsService.RemoveGhostDeviceAsync(device.InstanceId));
            if (ok) _ghostDevices.Remove(device);
            else { button.IsEnabled = true; ThemedMessageBox.Show(LanguageService.T("Adv_RemoveFailed"), LanguageService.T("Adv_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        // ===== Προγραμματισμένες Εργασίες (roadmap) =====

        private async void BtnScanScheduledTasks_Click(object sender, RoutedEventArgs e)
        {
            if (!ScheduledScan.TryBegin()) return;
            using var status = StatusService.BeginKeyScope("Adv_Scanning");
            try
            {
                ScheduledScan.SetStatusParts(StatusService.Part.Key("Adv_Scanning"));
                _scheduledTasks.Clear();
                var results = await GearWinCore.RunAsync(CoreWork.Diagnostics, AdvancedToolsService.ScanScheduledTasksAsync);
                foreach (var task in results) _scheduledTasks.Add(new ScheduledTaskRow(task));
                var parts = new[] { StatusService.Part.Key("Adv_GhostFoundPrefix"), StatusService.Part.Literal(results.Count.ToString()), StatusService.Part.Key("Adv_GhostFoundSuffix") };
                ScheduledScan.SetStatusParts(parts);
                status.EndParts(parts);
            }
            catch (Exception ex)
            {
                _scheduledTasks.Clear();
                ScheduledScan.SetStatusParts(StatusService.Part.Key("Adv_Failed"));
                status.EndKey("Adv_Failed");
                System.Diagnostics.Trace.TraceWarning("Scheduled inventory: " + ex.GetType().Name);
            }
            finally { ScheduledScan.End(); }
        }

        private async void ToggleScheduledTask_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not ToggleButton { Tag: ScheduledTaskRow row } toggle) return;
            var wantEnabled = toggle.IsChecked == true;
            toggle.IsEnabled = false;
            var ok = await StatusService.RunOwnedAsync("Core_StartupChange",
                () => AdvancedToolsService.SetScheduledTaskEnabledAsync(row.Task.TaskName, row.Task.TaskPath, wantEnabled));
            toggle.IsEnabled = true;
            if (ok) row.IsEnabled = wantEnabled;
            else
            {
                row.IsEnabled = !wantEnabled; // επαναφορά οπτικά, η αλλαγή απέτυχε
                ThemedMessageBox.Show(LanguageService.T("Adv_RemoveFailed"), LanguageService.T("Adv_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    public class ScheduledTaskRow : INotifyPropertyChanged
    {
        public ScheduledTaskInfo Task { get; }
        private bool _isEnabled;
        public bool IsEnabled { get => _isEnabled; set { _isEnabled = value; PropertyChanged?.Invoke(this, new(nameof(IsEnabled))); } }
        public ScheduledTaskRow(ScheduledTaskInfo task) { Task = task; _isEnabled = task.State != "Disabled"; }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    // Bindable wrapper για WslService.WslDistro - το DefaultBadge προϋπολογίζεται εδώ (αντί για
    // converter στο XAML) ίδιο ελαφρύ μοτίβο με τα υπόλοιπα read-only rows σε αυτό το αρχείο.
    public class WslDistroRow
    {
        public WslService.WslDistro Distro { get; }
        public string Name => Distro.Name;
        public string State => Distro.State;
        public string Version => Distro.Version;
        public string DefaultBadge => Distro.IsDefault ? "★" : "";
        public WslDistroRow(WslService.WslDistro distro) => Distro = distro;
    }
}
