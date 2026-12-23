using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Microsoft.Win32;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class NetworkView : UserControl
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        // ΔΙΟΡΘΩΣΗ (bug εντοπίστηκε - χρήστης ανέφερε: "τα αποτελέσματα των σαρώσεων χάνονται όταν
        // αλλάζω καρτέλα") - static αντί για instance, ίδιο μοτίβο με τις υπόλοιπες καρτέλες - τα
        // κανόνες τείχους προστασίας/ανοιχτές θύρες ΔΕΝ φορτώνονται αυτόματα στον constructor.
        private static List<FirewallRule> _allRules = new();
        private static readonly ObservableCollection<FirewallRuleRow> _displayedRules = new();
        private static StatusService.Part[]? s_firewallStatusCache;
        private static IReadOnlyList<ListeningPort>? s_openPortsCache;
        private static StatusService.Part[]? s_openPortsStatusCache;

        // ΝΕΟ - roadmap "Κίνηση δικτύου ανά εφαρμογή" (v4.3.5).
        private readonly ObservableCollection<NetworkTrafficRowVm> _trafficRows = new();
        private DispatcherTimer? _trafficTimer;

        private readonly ViewLifetime _lifetime;

        public NetworkView()
        {
            InitializeComponent();
            _lifetime = new ViewLifetime(this);
            ListFirewallRules.ItemsSource = _displayedRules;
            ListNetworkTraffic.ItemsSource = _trafficRows;
            if (s_firewallStatusCache != null) TxtFirewallStatus.Text = StatusService.RenderParts(s_firewallStatusCache);
            if (s_openPortsCache != null)
            {
                ListOpenPorts.ItemsSource = s_openPortsCache;
            }
            if (s_openPortsStatusCache != null)
                TxtOpenPortsStatus.Text = StatusService.RenderParts(s_openPortsStatusCache);
            Loaded += async (_, _) =>
            {
                try
                {
                    RefreshRestoreButtons();
                    if (TxtHostsContent.IsVisible) LoadHostsEditor(report: false);
                    if (BtnToggleTelemetry.IsVisible) RefreshTelemetryButton();
                    // Warnings start collapsed, so inspect their visible parent.
                    if (PublicWifiWarning.Parent is FrameworkElement { IsVisible: true }) await CheckPublicWifiAsync();
                    if (TxtDohWarning.Parent is FrameworkElement { IsVisible: true }) await CheckDohAsync();
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Network inventory: " + ex.GetType().Name); }
            };

            // ΔΙΟΡΘΩΣΗ ("ελάφρυνση εφαρμογής", ίδιο μοτίβο με το HomeView) - κάθε επιστροφή σε αυτή
            // την καρτέλα δημιουργεί ΝΕΟ NetworkView instance· χωρίς αυτό, ένα ενεργό ETW session
            // (system-wide, ΜΟΝΑΔΙΚΟ - βλ. NetworkTrafficService) θα συνέχιζε να καταναλώνει CPU/
            // events στο παρασκήνιο κάθε φορά που ο χρήστης αλλάζει καρτέλα χωρίς να το σταματήσει
            // ρητά, ΚΑΙ θα εμπόδιζε την επόμενη Έναρξη (το ίδιο session name δεν μπορεί να ανοίξει
            // δύο φορές).
            Unloaded += (_, _) => StopTrafficMonitoring();
            IsVisibleChanged += (_, _) => { if (!IsVisible && _trafficTimer != null) StopTrafficMonitoring(); };
        }

        // ΝΕΟ - roadmap "Ανίχνευση δημόσιου Wi-Fi".
        private async Task CheckPublicWifiAsync()
        {
            var token = _lifetime.Token;
            if (await NetworkService.IsOnPublicNetworkAsync(token) == true && !token.IsCancellationRequested && IsLoaded &&
                PublicWifiWarning.Parent is FrameworkElement { IsVisible: true }) PublicWifiWarning.Visibility = Visibility.Visible;
        }

        // ΝΕΟ - roadmap "εντοπισμός ενεργού DoH" - βλ. NetworkService.IsDohEnabledAsync.
        private async Task CheckDohAsync()
        {
            var token = _lifetime.Token;
            if (await NetworkService.IsDohEnabledAsync(token) == true && !token.IsCancellationRequested && IsLoaded &&
                TxtDohWarning.Parent is FrameworkElement { IsVisible: true }) TxtDohWarning.Visibility = Visibility.Visible;
        }

        // ΝΕΟ - roadmap "έλεγχος παραβιασμένων κωδικών" - βλ. HibpService. Ο κωδικός διαβάζεται ΜΟΝΟ
        // στη μνήμη για τη διάρκεια αυτής της κλήσης και καθαρίζεται αμέσως μετά - ΔΕΝ καταγράφεται σε
        // κανένα log/αρχείο της εφαρμογής.
        private void BtnOpenPasswordManager_Click(object sender, RoutedEventArgs e)
        {
            var window = new PasswordManagerWindow { Owner = Window.GetWindow(this) };
            window.ShowDialog();
        }

        private void BtnOpenWifiPasswords_Click(object sender, RoutedEventArgs e)
        {
            var window = new WifiPasswordWindow { Owner = Window.GetWindow(this) };
            window.ShowDialog();
        }

        private async void BtnHibpCheck_Click(object sender, RoutedEventArgs e)
        {
            var password = PwdHibpCheck.Password;
            if (string.IsNullOrEmpty(password)) return;

            BtnHibpCheck.IsEnabled = false;
            TxtHibpResult.Text = LanguageService.T("Hibp_Checking");
            try
            {
                var count = await HibpService.CheckPasswordAsync(password);
                TxtHibpResult.Text = count switch
                {
                    < 0 => LanguageService.T("Hibp_Error"),
                    0 => LanguageService.T("Hibp_Safe"),
                    _ => $"{LanguageService.T("Hibp_FoundPrefix")}{count:N0}{LanguageService.T("Hibp_FoundSuffix")}",
                };
            }
            catch
            {
                TxtHibpResult.Text = LanguageService.T("Hibp_Error");
            }
            finally
            {
                PwdHibpCheck.Password = "";
                BtnHibpCheck.IsEnabled = true;
            }
        }

        // ΝΕΟ v3.2.0 - toggle button (όχι μόνο "Εφάρμοσε") ώστε να δείχνει πάντα την πραγματική
        // τρέχουσα κατάσταση του hosts file, ακόμα κι αν ο χρήστης το άλλαξε χειροκίνητα από αλλού.
        private void RefreshTelemetryButton()
        {
            var blocked = NetworkService.IsTelemetryBlocked();
            BtnToggleTelemetry.Content = blocked ? LanguageService.T("Net_TelemetryUnblockBtn") : LanguageService.T("Net_TelemetryBlockBtn");
            TxtTelemetryStatus.Text = blocked ? LanguageService.T("Net_TelemetryBlockedStatus") : LanguageService.T("Net_TelemetryNotBlockedStatus");
        }

        private void BtnToggleTelemetry_Click(object sender, RoutedEventArgs e)
        {
            var blocked = NetworkService.IsTelemetryBlocked();
            var msg = blocked ? LanguageService.T("Net_TelemetryUnblockConfirm") : LanguageService.T("Net_TelemetryBlockConfirm");
            if (ThemedMessageBox.Show(msg, LanguageService.T("Net_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            var ok = blocked ? NetworkService.UnblockTelemetry() : NetworkService.BlockTelemetry();
            if (!ok) { ThemedMessageBox.Show(LanguageService.T("Net_TelemetryFailed"), LanguageService.T("Net_ConfirmTitle"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            LoadHostsEditor(report: false);
            RefreshTelemetryButton();
        }

        private async void BtnFullReset_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Confirm_NetworkReset"), LanguageService.T("Adv_WarningTitle"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (sender is not Button button) return;
            button.IsEnabled = false;
            using var activity = StatusService.BeginKeyScope("Net_FullResetBusy");
            try
            {
                var result = await NetworkService.ResetAsync(true);
                TxtNetworkOutput.Text = result.Describe();
                activity.EndKey(result.Success ? "Adv_Completed" : "Adv_Failed");
                RefreshRestoreButtons();
            }
            catch (Exception ex) { TxtNetworkOutput.Text = UserError.Text(ex); activity.EndKey("Adv_Failed"); }
            finally { button.IsEnabled = true; }
        }

        private async void BtnIpConfig_Click(object sender, RoutedEventArgs e) => TxtNetworkOutput.Text = await NetworkService.GetIpConfigAllAsync();
        private async void BtnRoutingTable_Click(object sender, RoutedEventArgs e) => TxtNetworkOutput.Text = await NetworkService.GetRoutingTableAsync();

        private async void BtnRestartWifi_Click(object sender, RoutedEventArgs e)
        {
            // ΔΙΟΡΘΩΣΗ (εξονυχιστικός έλεγχος εντόπισε): καμία επιβεβαίωση πριν από μια διακοπτική
            // ενέργεια (χάνεται προσωρινά η σύνδεση Wi-Fi) - όλες οι υπόλοιπες τέτοιες ενέργειες στην
            // εφαρμογή ζητούν επιβεβαίωση, ΚΑΙ καμία ένδειξη ολοκλήρωσης μετά.
            if (ThemedMessageBox.Show(LanguageService.T("Net_RestartWifiConfirm"),
                    LanguageService.T("Net_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            using var activity = StatusService.BeginKeyScope("Net_RestartingWifi");
            try
            {
                var ok = await NetworkService.RestartWifiAdaptersAsync();
                activity.EndKey(ok ? "Net_WifiRestartedOk" : "Net_WifiRestartFailed");
            }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); }
        }

        // ΝΕΟ - roadmap "Γρήγορη εναλλαγή DNS" - βλ. NetworkService.SetDnsAsync/ResetDnsAsync.
        private async Task ApplyDnsAsync(string label, System.Func<Task<bool>> apply, bool labelIsKey = false)
        {
            var name = labelIsKey ? StatusService.Part.Key(label) : StatusService.Part.Literal(label);
            using var activity = StatusService.BeginPartsScope(StatusService.Part.Key("Network_DnsApplying"), StatusService.Part.Literal(" "), name, StatusService.Part.Literal("..."));
            StatusService.Part[] result;
            try
            {
                result = await apply()
                    ? new[] { StatusService.Part.Key("Network_DnsAppliedPrefix"), name }
                    : new[] { StatusService.Part.Key("Network_DnsFailed") };
            }
            catch (Exception ex) { result = UserError.StatusParts(ex).ToArray(); }
            activity.EndParts(result);
            if (IsLoaded) { TxtDnsStatus.Text = StatusService.RenderParts(result); RefreshRestoreButtons(); }
        }

        private Task BtnDnsCloudflare_ClickAsync() => ApplyDnsAsync("Cloudflare", () => NetworkService.SetDnsAsync("1.1.1.1", "1.0.0.1"));
        private void BtnDnsCloudflare_Click(object sender, RoutedEventArgs e) => _ = BtnDnsCloudflare_ClickAsync();
        private Task BtnDnsGoogle_ClickAsync() => ApplyDnsAsync("Google", () => NetworkService.SetDnsAsync("8.8.8.8", "8.8.4.4"));
        private void BtnDnsGoogle_Click(object sender, RoutedEventArgs e) => _ = BtnDnsGoogle_ClickAsync();
        private Task BtnDnsQuad9_ClickAsync() => ApplyDnsAsync("Quad9", () => NetworkService.SetDnsAsync("9.9.9.9", "149.112.112.112"));
        private void BtnDnsQuad9_Click(object sender, RoutedEventArgs e) => _ = BtnDnsQuad9_ClickAsync();
        private Task BtnDnsReset_ClickAsync() => ApplyDnsAsync("Network_DnsReset", NetworkService.ResetDnsAsync, labelIsKey: true);
        private void BtnDnsReset_Click(object sender, RoutedEventArgs e) => _ = BtnDnsReset_ClickAsync();

        private void BtnOpenFirewall_Click(object sender, RoutedEventArgs e) => NetworkService.OpenFirewallManager();

        private async void BtnLoadFirewallRules_Click(object sender, RoutedEventArgs e)
        {
            TxtFirewallStatus.Text = LanguageService.T("Net_LoadingRules");
            using var activity = StatusService.BeginKeyScope("Net_LoadingFirewallRules");
            try
            {
                var rules = await NetworkService.LoadFirewallRulesAsync();
                _allRules = rules?.ToList() ?? new();
                s_firewallStatusCache = InventoryResult(rules == null ? null : _allRules.Count, "Net_RulesLoadedSuffix");
                activity.EndParts(s_firewallStatusCache);
                if (IsLoaded) { TxtFirewallStatus.Text = StatusService.RenderParts(s_firewallStatusCache); UpdateFirewallDisplay(); }
            }
            catch (Exception ex)
            {
                s_firewallStatusCache = UserError.StatusParts(ex).ToArray();
                _allRules.Clear();
                activity.EndParts(s_firewallStatusCache);
                if (IsLoaded) { TxtFirewallStatus.Text = StatusService.RenderParts(s_firewallStatusCache); UpdateFirewallDisplay(); }
            }
        }

        private async void BtnLoadOpenPorts_Click(object sender, RoutedEventArgs e)
        {
            TxtOpenPortsStatus.Text = LanguageService.T("Net_LoadingRules");
            using var activity = StatusService.BeginKeyScope("Network_OpenPorts");
            try
            {
                s_openPortsCache = await NetworkService.LoadListeningPortsAsync();
                s_openPortsStatusCache = InventoryResult(s_openPortsCache?.Count, "Network_OpenPortsSuffix");
            }
            catch (Exception ex)
            {
                s_openPortsCache = null;
                s_openPortsStatusCache = UserError.StatusParts(ex).ToArray();
            }
            activity.EndParts(s_openPortsStatusCache);
            if (IsLoaded)
            {
                ListOpenPorts.ItemsSource = s_openPortsCache;
                TxtOpenPortsStatus.Text = StatusService.RenderParts(s_openPortsStatusCache);
            }
        }

        internal static StatusService.Part[] InventoryResult(int? count, string suffix) =>
            count.HasValue
                ? new[] { StatusService.Part.Key("Net_RulesLoadedPrefix"), StatusService.Part.Literal(count.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)), StatusService.Part.Key(suffix) }
                : new[] { StatusService.Part.Key("Net_InventoryFailed") };

        private void TxtFirewallSearch_TextChanged(object sender, TextChangedEventArgs e) => UpdateFirewallDisplay();

        private void UpdateFirewallDisplay()
        {
            _displayedRules.Clear();
            var term = TxtFirewallSearch.Text?.Trim();
            if (string.IsNullOrEmpty(term))
            {
                // ΔΙΟΡΘΩΣΗ (εξονυχιστικός έλεγχος εντόπισε): η γραμμή κατάστασης ΔΕΝ ενημερωνόταν ποτέ
                // μετά τη φόρτωση - έμενε μόνιμα στο αρχικό μήνυμα ακόμα κι όταν η αναζήτηση δεν έβρισκε
                // τίποτα (ή βρήκε λιγότερα από τον συνολικό αριθμό κανόνων).
                if (_allRules.Count > 0) TxtFirewallStatus.Text = $"{LanguageService.T("Net_RulesLoadedPrefix")}{_allRules.Count}{LanguageService.T("Net_RulesLoadedSuffix")}";
                return;
            }
            var matches = _allRules.Where(r => r.DisplayName.Contains(term, System.StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var r in matches.Take(50)) _displayedRules.Add(new FirewallRuleRow(r));
            TxtFirewallStatus.Text = matches.Count == 0
                ? LanguageService.T("Net_NoResults")
                : matches.Count > 50 ? $"{matches.Count}{LanguageService.T("Net_ResultsCappedSuffix")}" : $"{matches.Count}{LanguageService.T("Net_ResultsSuffix")}";
        }

        private async void ToggleFirewallRule_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not ToggleButton { Tag: FirewallRuleRow row }) return;
            var wantEnabled = row.IsEnabled;
            var ok = await StatusService.RunOwnedAsync("Core_NetworkChange",
                () => NetworkService.SetFirewallRuleEnabledAsync(row.Rule.Name, wantEnabled), "Net_ChangeFailed");
            if (!ok)
            {
                row.IsEnabled = !row.IsEnabled; // η αλλαγή ΑΠΕΤΥΧΕ — ο διακόπτης δεν πρέπει να δείχνει κατάσταση που δεν εφαρμόστηκε
                ThemedMessageBox.Show(LanguageService.T("Net_ChangeFailed"), LanguageService.T("Net_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void BtnExportFirewallPolicy_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { Filter = "Firewall Policy (*.wfw)|*.wfw", FileName = $"FirewallPolicy_{System.DateTime.Now:yyyy-MM-dd}.wfw" };
            if (dlg.ShowDialog() != true) return;
            using var activity = StatusService.BeginKeyScope("Core_NetworkChange");
            try
            {
                var ok = await NetworkService.ExportFirewallPolicyAsync(dlg.FileName);
                var key = ok ? "Net_ExportDone" : "Net_ExportFailed";
                activity.EndKey(key);
                if (IsLoaded) TxtFirewallToolsStatus.Text = LanguageService.T(key);
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                if (IsLoaded) TxtFirewallToolsStatus.Text = UserError.Text(ex);
            }
        }

        private async void BtnImportFirewallPolicy_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Firewall Policy (*.wfw)|*.wfw" };
            if (dlg.ShowDialog() != true) return;
            if (ThemedMessageBox.Show(LanguageService.T("Net_ImportConfirm"), LanguageService.T("Net_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await RunFirewallOutcomeAsync(() => NetworkService.ImportFirewallPolicyAsync(dlg.FileName), "Net_ImportDone", "Net_ImportFailed");
        }

        private async void BtnResetFirewall_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Net_ResetFirewallConfirm"),
                    LanguageService.T("Net_WarningTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await RunFirewallOutcomeAsync(() => NetworkService.ResetFirewallAsync(), "Net_FirewallReset", "Net_Failed");
        }

        internal static string FirewallOutcomeKey(FirewallOutcome outcome, string doneKey, string failedKey) => outcome switch
        {
            FirewallOutcome.Done => doneKey,
            FirewallOutcome.BackupFailed => "Net_FwBackupFailed",
            _ => failedKey,
        };

        private async Task RunFirewallOutcomeAsync(Func<Task<FirewallOutcome>> run, string doneKey, string failedKey)
        {
            using var activity = StatusService.BeginKeyScope("Core_NetworkChange");
            try
            {
                var key = FirewallOutcomeKey(await run(), doneKey, failedKey);
                activity.EndKey(key);
                if (!IsLoaded) return;
                TxtFirewallToolsStatus.Text = LanguageService.T(key);
                _allRules.Clear();
                RefreshRestoreButtons();
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                if (IsLoaded) TxtFirewallToolsStatus.Text = UserError.Text(ex);
            }
        }

        // Explicit local, read-only inspection; never modifies adapters or sends a probe.
        private async void BtnDnsInspect_Click(object sender, RoutedEventArgs e)
        {
            var token = _lifetime.Token;
            BtnDnsInspect.IsEnabled = false;
            DnsInspectionPanel.Visibility = Visibility.Collapsed;
            TxtDnsInspection.Text = LanguageService.T("Adv_Scanning");
            try
            {
                var result = await Task.Run(async () =>
                {
                    var observations = await DnsRestore.InspectAsync(DnsRestore.WindowsHost().ActiveAdapters, DnsRestore.ObserveRegistry, token);
                    var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (observations is { Rows.Count: > 0 })
                    {
                        foreach (var adapter in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                            if (Guid.TryParse(adapter.Id, out var guid)) names.TryAdd(guid.ToString("B"), adapter.Name);
                    }
                    return (observations, names);
                }, token);
                if (token.IsCancellationRequested || !IsLoaded) return;
                RenderDnsInspection(result.observations, result.names);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!token.IsCancellationRequested && IsLoaded) TxtDnsInspection.Text = UserError.Text(ex); }
            finally { if (!token.IsCancellationRequested && IsLoaded) BtnDnsInspect.IsEnabled = true; }
        }

        private void RenderDnsInspection(DnsRestore.Inspection? observations, IReadOnlyDictionary<string, string> names)
        {
            DnsInspectionPanel.Visibility = observations is { Rows.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
            if (observations == null)
            { TxtDnsInspection.Text = LanguageService.T("Dash_Unknown"); return; }
            if (observations.Rows.Count == 0)
            { TxtDnsInspection.Text = LanguageService.T("Net_NoResults"); return; }
            TxtDnsCoverage.Text = string.Format(LanguageService.T("Dns_ReviewCoverage"), observations.Readable, observations.Rows.Count);
            BarDnsCoverage.Maximum = observations.Rows.Count;
            BarDnsCoverage.Value = observations.Readable;
            TxtDnsReview.Text = LanguageService.T(observations.CanReviewChange ? "Dns_ReviewObserved" : "Dns_ReviewBlocked");
            string Family(string state, string? value) => state == "automatic" ? LanguageService.T("Network_DnsReset")
                : state == "static" && value != null ? value : LanguageService.T("Dash_Unknown");
            TxtDnsInspection.Text = string.Join(Environment.NewLine, observations.Rows.Select(row =>
            {
                string name = names.TryGetValue(row.Id, out var value) ? value : row.Id;
                return $"{name} | IPv4: {Family(row.Evidence.V4State, row.Evidence.V4Value)} | IPv6: {Family(row.Evidence.V6State, row.Evidence.V6Value)}";
            }));
        }

        private void RefreshRestoreButtons()
        {
            BtnFirewallRestore.Visibility = NetworkService.HasFirewallBackup() ? Visibility.Visible : Visibility.Collapsed;
            BtnDnsRestore.Visibility = NetworkService.HasPreviousDns() ? Visibility.Visible : Visibility.Collapsed;
            BtnIpRestore.Visibility = NetworkService.HasPreviousStaticAddress() ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void BtnFirewallRestore_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Net_FwRestoreConfirm"),
                    LanguageService.T("Net_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await RunFirewallOutcomeAsync(() => NetworkService.RestoreFirewallBackupAsync(), "Net_ImportDone", "Net_ImportFailed");
        }

        private async void BtnDnsRestore_Click(object sender, RoutedEventArgs e)
        {
            using var activity = StatusService.BeginKeyScope("Net_DnsRestore");
            try
            {
                var result = await NetworkService.RestorePreviousDnsAsync();
                if (result == null) activity.EndKey("Network_DnsFailed");
                else activity.EndFormat("Net_DnsRestored", result.Restored.ToString(), result.Changed.ToString(), result.Failed.ToString());
                if (IsLoaded)
                {
                    TxtDnsStatus.Text = result == null ? LanguageService.T("Network_DnsFailed")
                        : string.Format(LanguageService.T("Net_DnsRestored"), result.Restored, result.Changed, result.Failed);
                    RefreshRestoreButtons();
                }
            }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtDnsStatus.Text = UserError.Text(ex); }
        }

        private async void BtnIpRestore_Click(object sender, RoutedEventArgs e)
        {
            using var activity = StatusService.BeginKeyScope("Net_IpRestore");
            try
            {
                var result = await NetworkService.RestorePreviousStaticAddressAsync();
                if (result == null) activity.EndKey("Net_Failed");
                else activity.EndFormat("Net_IpRestored", result.Restored.ToString(), result.Changed.ToString(), result.Failed.ToString());
                if (IsLoaded)
                {
                    TxtDnsStatus.Text = result == null ? LanguageService.T("Net_Failed")
                        : string.Format(LanguageService.T("Net_IpRestored"), result.Restored, result.Changed, result.Failed);
                    RefreshRestoreButtons();
                }
            }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtDnsStatus.Text = UserError.Text(ex); }
        }

        private void BtnHostsLoad_Click(object sender, RoutedEventArgs e) => LoadHostsEditor(report: true);

        // After a failed read the editor does not show the file, so saving it could erase entries.
        private bool _hostsUnread;

        private void LoadHostsEditor(bool report)
        {
            var content = NetworkService.TryReadHosts(NetworkService.HostsFilePath);
            _hostsUnread = content == null;
            if (content != null) TxtHostsContent.Text = content;
            else if (report) ShowHostsFailure();
        }

        private static void ShowHostsFailure() => ThemedMessageBox.Show(LanguageService.T("Net_Failed"),
            LanguageService.T("Net_HostsFileTitle"), MessageBoxButton.OK, MessageBoxImage.Error);

        private void BtnHostsSave_Click(object sender, RoutedEventArgs e)
        {
            if (_hostsUnread) { ShowHostsFailure(); return; }
            if (ThemedMessageBox.Show(LanguageService.T("Net_HostsSaveConfirm"),
                    LanguageService.T("Net_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            var ok = NetworkService.SaveHostsFile(TxtHostsContent.Text);
            ThemedMessageBox.Show(ok ? LanguageService.T("Net_Saved") : LanguageService.T("Net_Failed"), LanguageService.T("Net_HostsFileTitle"), MessageBoxButton.OK,
                ok ? MessageBoxImage.Information : MessageBoxImage.Error);
        }

        private void BtnHostsReset_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Net_HostsResetConfirm"),
                    LanguageService.T("Net_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
            TxtHostsContent.Text = NetworkService.DefaultHostsContent;
            _hostsUnread = false; // the user chose the default content explicitly
        }

        private void BtnHostsNotepad_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(OptimizerWpf.Services.SystemExecutables.System32("notepad.exe"), $"\"{NetworkService.HostsFilePath}\"") { UseShellExecute = true });
            }
            catch (System.Exception ex)
            {
                // ΔΙΟΡΘΩΣΗ (εξονυχιστικός έλεγχος εντόπισε): καμία προστασία - αδιαχείριστη εξαίρεση αν
                // αποτύχει η εκκίνηση του Σημειωματάριου.
                ThemedMessageBox.Show($"{LanguageService.T("Net_NotepadOpenFailedPrefix")}{UserError.Text(ex)}", LanguageService.T("Net_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BtnQuickScan_Click(object sender, RoutedEventArgs e)
        {
            using var activity = StatusService.BeginKeyScope("Net_DefenderScanStarted");
            try { activity.EndKey(await NetworkService.RunQuickScanAsync() ? "Net_DefenderScanCompleted" : "Net_DefenderScanFailed"); }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); }
        }

        // ===== Κίνηση δικτύου ανά εφαρμογή (v4.3.5) - βλ. NetworkTrafficService =====

        private void BtnToggleTraffic_Click(object sender, RoutedEventArgs e)
        {
            if (NetworkTrafficService.IsRunning) StopTrafficMonitoring();
            else StartTrafficMonitoring();
        }

        private void StartTrafficMonitoring()
        {
            if (!NetworkTrafficService.Start())
            {
                // ΣΗΜΕΙΩΣΗ ΕΙΛΙΚΡΙΝΕΙΑΣ: αν αποτύχει η δημιουργία του ETW session (π.χ. δεν τρέχει ως
                // Administrator παρόλο που κανονικά η εφαρμογή απαιτεί elevation, ή κάποιο άλλο
                // εργαλείο κρατά αποκλειστικά το session) - ρητό μήνυμα αποτυχίας, ΟΧΙ σιωπηλή κενή
                // λίστα που θα έδειχνε ψευδώς "καμία κίνηση δικτύου".
                TxtTrafficStatus.Text = $"{LanguageService.T("Network_TrafficUnavailable")}{NetworkTrafficService.LastError}";
                PanelTrafficList.Visibility = Visibility.Collapsed;
                return;
            }

            BtnToggleTraffic.Content = LanguageService.T("Network_TrafficStop");
            TxtTrafficStatus.Text = LanguageService.T("Network_TrafficMonitoring");
            PanelTrafficList.Visibility = Visibility.Visible;
            _trafficRows.Clear();

            _trafficTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _trafficTimer.Tick += (_, _) => RefreshTrafficRows();
            _trafficTimer.Start();
        }

        private void StopTrafficMonitoring()
        {
            _trafficTimer?.Stop();
            _trafficTimer = null;
            NetworkTrafficService.Stop();
            BtnToggleTraffic.Content = LanguageService.T("Network_TrafficStart");
            TxtTrafficStatus.Text = "";
        }

        private void RefreshTrafficRows()
        {
            if (!NetworkTrafficService.IsRunning)
            {
                var error = NetworkTrafficService.LastError;
                StopTrafficMonitoring();
                TxtTrafficStatus.Text = $"{LanguageService.T("Network_TrafficUnavailable")}{error}";
                return;
            }
            var usage = NetworkTrafficService.SampleAndReset(1.0);
            _trafficRows.Clear();
            // Cap στα top 30 - ίδιο σκεπτικό με το ήδη υπάρχον cap 50 στα αποτελέσματα αναζήτησης
            // firewall κανόνων: ο χρήστης ενδιαφέρεται για ΠΟΙΟΣ καταναλώνει εύρος ζώνης ΤΩΡΑ, όχι
            // για μια πλήρη λίστα δεκάδων αδρανών διεργασιών με 0 KB/s.
            foreach (var u in usage.Take(30)) _trafficRows.Add(new NetworkTrafficRowVm(u));
        }
    }

    public class NetworkTrafficRowVm
    {
        public int Pid { get; }
        public string ProcessName { get; }
        public string DownloadDisplay { get; }
        public string UploadDisplay { get; }

        public NetworkTrafficRowVm(ProcessNetworkUsage usage)
        {
            Pid = usage.Pid;
            ProcessName = usage.ProcessName;
            DownloadDisplay = FormatRate(usage.DownloadKBps);
            UploadDisplay = FormatRate(usage.UploadKBps);
        }

        private static string FormatRate(double kbps) =>
            kbps >= 1024 ? $"{kbps / 1024.0:0.0} MB/s" : $"{kbps:0.0} KB/s";
    }

    public class FirewallRuleRow : INotifyPropertyChanged
    {
        public FirewallRule Rule { get; }
        private bool _isEnabled;
        public bool IsEnabled { get => _isEnabled; set { _isEnabled = value; PropertyChanged?.Invoke(this, new(nameof(IsEnabled))); } }
        public FirewallRuleRow(FirewallRule rule) { Rule = rule; _isEnabled = rule.Enabled; }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
