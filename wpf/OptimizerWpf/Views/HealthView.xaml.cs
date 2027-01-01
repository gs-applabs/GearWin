using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class HealthView : UserControl
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        // ΔΙΟΡΘΩΣΗ (bug εντοπίστηκε - χρήστης ανέφερε: "τα αποτελέσματα των σαρώσεων χάνονται όταν
        // αλλάζω καρτέλα") - static αντί για instance, ίδιο μοτίβο με τις υπόλοιπες καρτέλες - το
        // BtnRegCleanScan_Click scan ΔΕΝ τρέχει αυτόματα στον constructor, άρα χωρίς αυτό η λίστα
        // ευρημάτων εξαφανιζόταν σε κάθε επιστροφή στην καρτέλα Υγεία & Συντήρηση.
        private static readonly ObservableCollection<RegistryFindingRow> _findings = new();
        private static string? s_regCleanStatusCache;
        // Instance (ΟΧΙ static) - φορτώνεται αυτόματα ξανά κάθε φορά (RefreshRegBackupsAsync
        // παρακάτω), ο χρήστης θέλει το φρέσκο ιστορικό αντιγράφων ασφαλείας, όχι παλιό στιγμιότυπο.
        private ObservableCollection<RegistryBackupRow> _regBackups = new();

        private readonly ViewLifetime _lifetime;

        public HealthView() : this(false) { }

        internal HealthView(bool deferNestedCards)
        {
            InitializeComponent();
            if (!deferNestedCards) TabLayout.MaterializeAllDeferredCards(this);
            _lifetime = new ViewLifetime(this);
            ListRegFindings.ItemsSource = _findings;
            RefreshRegistrySummary();
            ListRegBackups.ItemsSource = _regBackups;
            if (s_regCleanStatusCache != null) TxtRegCleanStatus.Text = s_regCleanStatusCache;
            Loaded += async (_, _) =>
            {
                try
                {
                    var token = _lifetime.Token;
                    if (ListBrowsers.IsVisible)
                    {
                        var browsers = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                            () => System.Threading.Tasks.Task.Run(() => HealthCleanupService.DetectBrowsers(), token), ct: token);
                        if (token.IsCancellationRequested || !IsLoaded) return;
                        ListBrowsers.ItemsSource = browsers.Select(BrowserRow.From).ToList();
                    }
                    if (ListDiskTrend.IsVisible) await LoadDiskTrendAsync(token);
                    if (token.IsCancellationRequested || !IsLoaded) return;
                    if (TxtWinREStatus.IsVisible) await RefreshWinREAsync();
                    if (token.IsCancellationRequested || !IsLoaded) return;
                    if (ListRegBackups.IsVisible) await RefreshRegBackupsAsync();
                }
                catch (OperationCanceledException) { /* navigation cancelled the read */ }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Health view inventory: " + ex.GetType().Name); }
            };
        }

        // Keep the original maintenance actions and descriptions, adapting only their layout.
        // Narrow cards stack the description below its own button; no new action or scan.
        internal static bool CompactMaintenanceActionFor(double width) =>
            !double.IsFinite(width) || width < 520;

        private void MaintenanceActionRow_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!e.WidthChanged || sender is not Grid grid ||
                grid.ColumnDefinitions.Count != 2 || grid.RowDefinitions.Count != 2 ||
                grid.Children.Count != 2 || grid.Children[0] is not Button button ||
                grid.Children[1] is not TextBlock description) return;
            bool compact = CompactMaintenanceActionFor(e.NewSize.Width);
            grid.ColumnDefinitions[0].Width = compact ? new GridLength(1, GridUnitType.Star) : new GridLength(280);
            grid.ColumnDefinitions[1].Width = compact ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            Grid.SetRow(button, 0);
            Grid.SetColumn(description, compact ? 0 : 1);
            Grid.SetRow(description, compact ? 1 : 0);
            description.Margin = compact ? new Thickness(0, 6, 0, 0) : new Thickness(14, 0, 0, 0);
        }

        // Read-only diagnostic entry: route to the existing owner instead of
        // executing SFC/repair/update/cleanup automatically.
        internal static string? DiagnosticRoute(string? symptom) => symptom switch
        {
            "performance" => "Health#1",
            "startup" => "Health#3",
            "network" => "Network#1",
            "updates" => "Bloatware#0",
            "storage" => "Health#2",
            "devices" => "System#0",
            _ => null
        };

        private void DiagnosticRoute_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string symptom } &&
                DiagnosticRoute(symptom) is string route)
                (Window.GetWindow(this) as MainWindow)?.SelectTab(route);
        }

        private void DiagnosticScan_Click(object sender, RoutedEventArgs e) =>
            new HealthCheckWindow { Owner = Window.GetWindow(this) }.ShowDialog();

        private void DiagnosticTimeline_Click(object sender, RoutedEventArgs e) =>
            new HealthTimelineWindow { Owner = Window.GetWindow(this) }.ShowDialog();

        // ΝΕΟ - roadmap "Τάση υγείας δίσκου (S.M.A.R.T.)" - δείχνει τα στιγμιότυπα που έχει ήδη
        // καταγράψει το SystemView (βλ. DiskHealthHistoryService) - αν ο χρήστης δεν έχει ανοίξει ποτέ
        // την καρτέλα Σύστημα, δεν υπάρχει ακόμα ιστορικό - honest empty state, όχι ψεύτικα δεδομένα.
        private async System.Threading.Tasks.Task LoadDiskTrendAsync(System.Threading.CancellationToken token)
        {
            var all = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                () => System.Threading.Tasks.Task.Run(DiskHealthHistoryService.GetAll, token), ct: token);
            if (token.IsCancellationRequested || !IsLoaded || !ListDiskTrend.IsVisible) return;
            var rows = all.Where(kv => kv.Value.Count > 0).Select(kv =>
            {
                var entries = kv.Value.OrderBy(s => s.Date, StringComparer.Ordinal).TakeLast(10)
                    .Select(s => new DiskTrendEntry(s.Date, s.Health switch
                    {
                        "Healthy" => LanguageService.T("Sys_DriveHealthy"),
                        "Warning" => LanguageService.T("Sys_DriveWarning"),
                        _ => LanguageService.T("Sys_DriveHealthUnknown")
                    }, $"{s.FreeGb:0.#} / {s.TotalGb:0.#} GB", DiskFreePercent(s.FreeGb, s.TotalGb),
                        s.TotalGb > 0 ? Visibility.Visible : Visibility.Hidden, s.Health == "Warning")).Reverse().ToArray();
                return new DiskTrendRow(kv.Key, entries);
            }).ToList();

            ListDiskTrend.ItemsSource = rows;
            TxtNoDiskTrend.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        internal static double DiskFreePercent(double free, double total) =>
            double.IsFinite(free) && double.IsFinite(total) && total > 0 && free >= 0 && free <= total
                ? Math.Clamp(100 * free / total, 0, 100) : 0;
        private record DiskTrendEntry(string Date, string Health, string Capacity, double FreePercent, Visibility RailVisibility, bool Warning);
        private record DiskTrendRow(string Drive, IReadOnlyList<DiskTrendEntry> Entries);

        // Ρητό αίτημα χρήστη: "στα κουμπιά βάλε τα logos των εφαρμογών" - πραγματικό εικονίδιο από το
        // ίδιο το εγκατεστημένο πρόγραμμα περιήγησης (βλ. AppIconService), γνωστές τοποθεσίες πρώτα
        // (πιο αξιόπιστο για browsers - το Edge π.χ. δεν έχει πάντα καθαρή εγγραφή Uninstall).
        internal static readonly Dictionary<string, string[]> BrowserExeCandidates = new()
        {
            ["Chrome"] = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe"),
            },
            ["Edge"] = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe"),
            },
            ["Brave"] = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "BraveSoftware", "Brave-Browser", "Application", "brave.exe"),
            },
            ["Opera"] = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Opera", "launcher.exe"),
            },
            // ΝΕΟ - REQ-570-05 - ίδιο μοτίβο με το Opera παραπάνω, βλ. HealthCleanupService.DetectBrowsers.
            ["OperaGX"] = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Opera GX", "launcher.exe"),
            },
            ["Firefox"] = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Mozilla Firefox", "firefox.exe"),
            },
        };

        // ===== Εργαλεία Υγείας & Συντήρησης Συστήματος (ρητό αίτημα χρήστη - βλ. σχόλιο στο XAML) =====

        private static void SetBusyBar(ProgressBar bar, bool busy)
        {
            bar.IsIndeterminate = busy;
            bar.Value = 0;
            bar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        }

        private bool _toolRunning;

        private System.Threading.CancellationTokenSource? _toolCts;

        private async void RunHealthToolAsync(string label, System.Func<System.Threading.CancellationToken, IProgress<int>, System.Threading.Tasks.Task<ServicingResult>> action, bool labelIsKey = true)
        {
            if (_toolRunning) return;
            _toolRunning = true;
            SetBusyBar(BarHealthToolsProgress, true);
            string BusyLabel() => labelIsKey ? LanguageService.T(label) : label;
            TxtHealthToolsStatus.Text = $"{BusyLabel()}...";
            _toolCts = new System.Threading.CancellationTokenSource();
            BtnCancelHealthTool.Visibility = Visibility.Visible;
            BtnCancelHealthTool.IsEnabled = true;
            BtnCancelHealthTool.Content = LanguageService.T("Health_CancelPending");
            BtnCancelHealthTool.ToolTip = LanguageService.T("Health_CancelPendingTip");
            using var busy = labelIsKey ? StatusService.BeginKeyScope(label) : StatusService.BeginScope(label);
            ServicingResult result;
            // A late progress report must not replace the final outcome.
            var running = true;
            var progress = new Progress<int>(percent =>
            {
                if (!running || _toolCts?.IsCancellationRequested == true || percent < 0 || percent > 100) return;
                BarHealthToolsProgress.IsIndeterminate = false;
                BarHealthToolsProgress.Value = percent;
                TxtHealthToolsStatus.Text = $"{BusyLabel()}... {percent}%";
            });
            try { result = await action(_toolCts.Token, progress); }
            catch (OperationCanceledException) when (_toolCts.IsCancellationRequested)
            {
                TxtHealthToolsStatus.Text = $"{BusyLabel()}: {LanguageService.T("Health_ToolCancelled")}";
                busy.EndLabeledKey(label, labelIsKey, ": ", "Health_ToolCancelled");
                return;
            }
            catch (Exception ex) { result = new ServicingResult(ServicingOutcome.Failed, UserError.Text(ex)); }
            finally
            {
                running = false;
                _toolRunning = false;
                SetBusyBar(BarHealthToolsProgress, false);
                BtnCancelHealthTool.Visibility = Visibility.Collapsed;
                _toolCts.Dispose(); _toolCts = null;
            }
            var resultKey = result.Outcome switch
            {
                ServicingOutcome.Completed => "Health_ToolCompletedSuffix",
                ServicingOutcome.RestartRequired => "Vive_RestartNeededSuffix",
                ServicingOutcome.Unconfirmed => "PcmHome_Unknown",
                _ => "Health_ToolFailedSuffix"
            };
            var separator = result.Outcome == ServicingOutcome.Unconfirmed ? ": " : "";
            TxtHealthToolsStatus.Text = BusyLabel() + separator + LanguageService.T(resultKey);
            busy.EndLabeledKey(label, labelIsKey, separator, resultKey);
            var output = result.Output;
            var shown = output.Length > 3000 ? output[..3000] + LanguageService.T("Health_OutputTruncatedSuffix") : output;
            ThemedMessageBox.Show(string.IsNullOrWhiteSpace(shown) ? LanguageService.T("Health_NoOutput") : shown, BusyLabel(), MessageBoxButton.OK,
                result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void BtnCancelHealthTool_Click(object sender, RoutedEventArgs e)
        {
            _toolCts?.Cancel();
            BtnCancelHealthTool.IsEnabled = false;
            TxtHealthToolsStatus.Text = LanguageService.T("Health_CancelRequested");
        }

        private void BtnSfc_Click(object sender, RoutedEventArgs e) => RunHealthToolAsync("Health_SfcBtn", (ct, percent) => HealthCleanupService.RunSfcScanAsync(ct, percent));
        private void BtnDismCheckHealth_Click(object sender, RoutedEventArgs e) => RunHealthToolAsync("DISM CheckHealth", (ct, percent) => HealthCleanupService.RunDismCheckHealthAsync(ct, percent), labelIsKey: false);

        private void BtnDismRestoreHealth_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Health_DismRestoreConfirm"),
                    LanguageService.T("Health_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            RunHealthToolAsync("Health_DismRestoreFullBtn", (ct, percent) => HealthCleanupService.RunDismRestoreHealthAsync(ct, percent));
        }

        private void BtnChkdsk_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Health_ChkdskConfirm"),
                    LanguageService.T("Health_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            RunHealthToolAsync("Health_ChkdskBtn", (ct, percent) => HealthCleanupService.RunChkdskAsync(ct, percent));
        }

        private void BtnWinSxsCleanup_Click(object sender, RoutedEventArgs e) => RunHealthToolAsync("Health_WinSxsBtn", (ct, percent) => HealthCleanupService.RunWinSxsCleanupAsync(ct, percent));

        private async void BtnRetrim_Click(object sender, RoutedEventArgs e)
        {
            if (_toolRunning) return;
            _toolRunning = true;
            SetBusyBar(BarHealthToolsProgress, true);
            TxtHealthToolsStatus.Text = LanguageService.T("Health_RunningRetrim");
            using var busy = BusyScope.BeginKey("Health_OptimizingRetrim");
            try
            {
                var ok = await HealthCleanupService.OptimizeSsdRetrimAsync();
                TxtHealthToolsStatus.Text = LanguageService.T(ok ? "Health_RetrimDone" : "Health_RetrimFailed");
            }
            catch (Exception ex) { TxtHealthToolsStatus.Text = UserError.Text(ex); }
            finally { _toolRunning = false; SetBusyBar(BarHealthToolsProgress, false); }
        }

        private async void BtnFixShortcuts_Click(object sender, RoutedEventArgs e)
        {
            if (_toolRunning || sender is not Button button) return;
            _toolRunning = true;
            SetBusyBar(BarHealthToolsProgress, true);
            TxtHealthToolsStatus.Text = LanguageService.T("Health_ScanningShortcuts");
            using var busy = BusyScope.BeginKey("Health_FindingBrokenShortcuts");
            button.IsEnabled = false;
            try
            {
                var count = await HealthCleanupService.FixBrokenShortcutsAsync();
                TxtHealthToolsStatus.Text = count.HasValue
                    ? $"{LanguageService.T("Health_ItemsFoundPrefix")}{count.Value}{LanguageService.T("Health_ItemsFoundSuffix")}"
                    : LanguageService.T("PcmHome_Unknown");
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException
                                       or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                TxtHealthToolsStatus.Text = LanguageService.T("PcmHome_Unknown");
            }
            finally { button.IsEnabled = true; _toolRunning = false; SetBusyBar(BarHealthToolsProgress, false); }
        }

        private void BtnDotNetVersion_Click(object sender, RoutedEventArgs e) =>
            ThemedMessageBox.Show(HealthCleanupService.GetDotNetFrameworkVersionInfo(), LanguageService.T("Health_DotNetBtn"), MessageBoxButton.OK, MessageBoxImage.Information);

        // Shared because the findings collection survives navigation and view recreation.
        private static bool s_registryActionRunning;

        private async System.Threading.Tasks.Task RunRegistryActionAsync(Func<System.Threading.Tasks.Task> action)
        {
            if (s_registryActionRunning) return;
            s_registryActionRunning = true;
            SetBusyBar(BarRegistryProgress, true);
            BtnRegCleanScan.IsEnabled = false;
            BtnRegCleanDelete.IsEnabled = false;
            ListRegFindings.IsEnabled = false;
            ListRegBackups.IsEnabled = false;
            try { await action(); }
            catch (Exception ex)
            {
                _findings.Clear();
                TxtRegCleanStatus.Text = LanguageService.T("Health_DeletePartialFailed");
                s_regCleanStatusCache = TxtRegCleanStatus.Text;
                System.Diagnostics.Trace.TraceWarning("Registry action failed: " + ex.GetType().Name);
            }
            finally
            {
                s_registryActionRunning = false;
                SetBusyBar(BarRegistryProgress, false);
                BtnRegCleanScan.IsEnabled = true;
                BtnRegCleanDelete.IsEnabled = true;
                ListRegFindings.IsEnabled = true;
                ListRegBackups.IsEnabled = true;
                RefreshRegistrySummary();
            }
        }

        private async void BtnRegCleanScan_Click(object sender, RoutedEventArgs e)
            => await RunRegistryActionAsync(ScanRegistryForViewAsync);

        private async System.Threading.Tasks.Task ScanRegistryForViewAsync()
        {
            TxtRegCleanStatus.Text = LanguageService.T("Health_ScanInProgress");
            using var busy = BusyScope.BeginKey("Health_ScanningRegistry");
            _findings.Clear();

            var results = await HealthCleanupService.ScanRegistryAsync();
            foreach (var f in results) _findings.Add(new RegistryFindingRow(f));
            TxtRegCleanStatus.Text = results.Count == 0
                ? LanguageService.T("Health_NoCleanupItems")
                : $"{LanguageService.T("Health_ItemsFoundPrefix")}{results.Count}{LanguageService.T("Health_ItemsFoundSuffix")}";
            s_regCleanStatusCache = TxtRegCleanStatus.Text;
        }

        private async void BtnRegCleanDelete_Click(object sender, RoutedEventArgs e)
            => await RunRegistryActionAsync(DeleteRegistryForViewAsync);

        private async System.Threading.Tasks.Task DeleteRegistryForViewAsync()
        {
            var selected = _findings.Where(f => f.IsSelected && f.CanDelete).Select(f => f.Finding).ToList();
            if (selected.Count == 0)
            {
                // ΔΙΟΡΘΩΣΗ (εξονυχιστικός έλεγχος εντόπισε): σιωπηλό return, καμία ένδειξη στον χρήστη -
                // port του ps1's Show-CustomMessage "Δεν έχετε επιλέξει καμία εγγραφή...".
                ThemedMessageBox.Show(LanguageService.T("Health_NoSelectionMsg"), LanguageService.T("Health_RegCleanTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var confirm = ThemedMessageBox.Show(
                $"{LanguageService.T("Health_DeleteConfirmPrefix")}{selected.Count}{LanguageService.T("Health_DeleteConfirmSuffix")}",
                LanguageService.T("Health_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            // ΔΙΟΡΘΩΣΗ (εντοπίστηκε κατά την υλοποίηση του Registry Backup History παρακάτω): πριν, το
            // backup πήγαινε σε προσωρινό, χρονοσφραγισμένο φάκελο μέσα στο %TEMP% - χάνεται εύκολα
            // (Windows/Disk Cleanup καθαρίζουν το TEMP περιοδικά) ΚΑΙ δεν ήταν ορατό στη νέα λίστα
            // ιστορικού backup (που διαβάζει το ΙΔΙΟ μόνιμο φάκελο με το HealthCheckWindow's optimize
            // flow). Τώρα χρησιμοποιεί το ΙΔΙΟ μόνιμο HealthCleanupService.RegistryBackupsDir - όλα τα
            // registry backups (από ΟΠΟΙΟΔΗΠΟΤΕ σημείο της εφαρμογής) καταλήγουν πλέον σε ΕΝΑ μέρος.
            var backupDir = HealthCleanupService.RegistryBackupsDir;
            using var busy = BusyScope.BeginKey("Health_DeletingRegistryItems");
            // A requested restore point must not silently fail before registry mutations.
            if (await RestoreGuardService.EnsureRecentAsync() == RestoreGuardResult.Failed)
            {
                TxtRegCleanStatus.Text = LanguageService.T("Health_DeletePartialFailed");
                s_regCleanStatusCache = TxtRegCleanStatus.Text;
                return;
            }
            var ok = await HealthCleanupService.DeleteFindingsAsync(selected, backupDir);

            TxtRegCleanStatus.Text = ok
                ? $"{LanguageService.T("Health_DeletedItemsPrefix")}{selected.Count}{LanguageService.T("Health_DeletedItemsMid")}{backupDir}"
                : LanguageService.T("Health_DeletePartialFailed");
            s_regCleanStatusCache = TxtRegCleanStatus.Text;
            // Keep the actual remaining findings visible even if the operation partially failed.
            var remaining = await HealthCleanupService.ScanRegistryAsync();
            _findings.Clear();
            foreach (var finding in remaining) _findings.Add(new RegistryFindingRow(finding));
            await RefreshRegBackupsAsync();
        }

        private void RefreshRegistrySummary()
        {
            var total = _findings.Count;
            var eligible = _findings.Count(f => f.CanDelete);
            TxtRegistrySummary.Text = total == 0 ? "" : string.Format(LanguageService.T("Check_TraceCandidates"), eligible, total - eligible);
            BarRegistryEligible.Visibility = total > 0 ? Visibility.Visible : Visibility.Collapsed;
            BarRegistryEligible.Value = total > 0 ? 100.0 * eligible / total : 0;
        }

        private int _registryBackupRefreshVersion;

        private async System.Threading.Tasks.Task RefreshRegBackupsAsync()
        {
            int version = ++_registryBackupRefreshVersion;
            var token = _lifetime.Token;
            SetBusyBar(BarRegistryBackupProgress, true);
            _regBackups.Clear(); // stale rows must not authorize restore during refresh
            TxtRegBackupStatus.Text = LanguageService.T("Health_ScanInProgress");
            IReadOnlyList<RegistryBackupEntry> backups;
            try { backups = await HealthCleanupService.ListRegistryBackupsAsync(); }
            catch
            {
                if (!token.IsCancellationRequested && version == _registryBackupRefreshVersion)
                    TxtRegBackupStatus.Text = LanguageService.T("Health_RegVerifyFailed");
                return;
            }
            finally { if (version == _registryBackupRefreshVersion) SetBusyBar(BarRegistryBackupProgress, false); }
            if (token.IsCancellationRequested || version != _registryBackupRefreshVersion) return;
            _regBackups = new ObservableCollection<RegistryBackupRow>(backups.Select(b => new RegistryBackupRow(b)));
            ListRegBackups.ItemsSource = _regBackups;
            TxtRegBackupStatus.Text = backups.Count == 0
                ? LanguageService.T("Health_RegBackupEmpty")
                : $"{backups.Count} {LanguageService.T("Health_RegBackupCountSuffix")} · " +
                    string.Format(LanguageService.T("Health_RegReadyCount"), backups.Count(b => b.State == RegistryBackupState.Ready));
        }

        private async void BtnRefreshRegBackups_Click(object sender, RoutedEventArgs e) => await RefreshRegBackupsAsync();

        private void BtnOpenRegBackupFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var folder = HealthCleanupService.OpenableRegistryBackupDirectory();
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(OptimizerWpf.Services.SystemExecutables.Explorer, $"\"{folder}\"") { UseShellExecute = true });
            }
            catch
            {
                TxtRegBackupStatus.Text = LanguageService.T("Health_RegFolderUnavailable");
            }
        }

        private async void BtnRestoreRegBackup_Click(object sender, RoutedEventArgs e)
            => await RunRegistryActionAsync(() => RestoreRegistryForViewAsync(sender));

        private async System.Threading.Tasks.Task RestoreRegistryForViewAsync(object sender)
        {
            if (sender is not Button { Tag: RegistryBackupRow row } || !row.CanRestore || !_regBackups.Contains(row)) return;
            var confirm = ThemedMessageBox.Show(
                $"{LanguageService.T("Health_RestoreConfirmPrefix")}{row.DisplayName}{LanguageService.T("Health_RestoreConfirmSuffix")}",
                LanguageService.T("Health_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            using var busy = BusyScope.BeginKey("Health_RestoringBackup");
            var ok = await HealthCleanupService.RestoreRegistryBackupAsync(row.FullPath);
            await RefreshRegBackupsAsync();
            TxtRegBackupStatus.Text = LanguageService.T(ok ? "Health_RestoreDone" : "Health_RestoreFailed") +
                " · " + TxtRegBackupStatus.Text;
            if (ok)
            {
                // Invalidate stale selections before attempting a fresh inventory.
                _findings.Clear();
                s_regCleanStatusCache = null;
                await ScanRegistryForViewAsync();
                (Window.GetWindow(this) as OptimizerWpf.MainWindow)?.ShowToast(LanguageService.T("Health_RestoreDone"));
            }
        }

        private bool _browserCleanupRunning;
        private async void BtnClearBrowserCache_Click(object sender, RoutedEventArgs e)
        {
            if (_browserCleanupRunning || sender is not Button { Tag: BrowserRow row }) return;
            _browserCleanupRunning = true;
            ListBrowsers.IsEnabled = false;
            SetBusyBar(BarBrowserProgress, true);
            var browser = row.Entry;
            // ΝΕΟ (roadmap: "σύγκριση πριν/μετά σε καθαρισμούς") - ελεύθερος χώρος στον δίσκο συστήματος
            // πριν/μετά τον καθαρισμό, ώστε ο χρήστης να βλέπει το πραγματικό όφελος, όχι μόνο "έγινε".
            TxtBrowserCacheStatus.Text = $"{LanguageService.T("Health_ClearingCacheForPrefix")}{browser.Label}...";
            using var busy = BusyScope.BeginParts(StatusService.Part.Key("Health_ClearingCachePrefix"), StatusService.Part.Literal(browser.Label), StatusService.Part.Literal("..."));
            try
            {
                var removed = await HealthCleanupService.ClearBrowserCacheAsync(browser);
                if (removed > 0) ImpactTrackingService.RecordBytesFreed(removed);
                TxtBrowserCacheStatus.Text = string.Format(LanguageService.T("Health_LogicalRemoved"), browser.Label, QuickCleanService.FormatSize(removed));
            }
            catch (PartialCleanupException partial)
            {
                if (partial.BytesRemoved > 0) ImpactTrackingService.RecordBytesFreed(partial.BytesRemoved);
                TxtBrowserCacheStatus.Text = partial.Message;
            }
            catch (Exception ex) { TxtBrowserCacheStatus.Text = UserError.Text(ex); }
            finally { _browserCleanupRunning = false; ListBrowsers.IsEnabled = true; SetBusyBar(BarBrowserProgress, false); }
        }

        private async void BtnWinRERefresh_Click(object sender, RoutedEventArgs e) => await RefreshWinREAsync();

        private async void BtnWinREEnable_Click(object sender, RoutedEventArgs e)
        {
            var confirm = ThemedMessageBox.Show(
                LanguageService.T("Health_WinREEnableConfirm"),
                LanguageService.T("Health_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            using var busy = BusyScope.BeginKey("Health_EnablingWinRE");
            await HealthCleanupService.EnableWinREAsync();
            await RefreshWinREAsync();
        }

        private int _winReRefreshVersion;
        private async System.Threading.Tasks.Task RefreshWinREAsync()
        {
            int version = ++_winReRefreshVersion;
            SetBusyBar(BarWinREProgress, true);
            WinREStatus result;
            var token = _lifetime.Token;
            try { result = await HealthCleanupService.GetWinREStatusAsync(token); }
            catch (OperationCanceledException) { return; }
            catch { result = new WinREStatus(false, false); }
            finally { if (version == _winReRefreshVersion) SetBusyBar(BarWinREProgress, false); }
            if (token.IsCancellationRequested || version != _winReRefreshVersion) return;
            if (!result.Success)
            {
                TxtWinREStatus.Text = LanguageService.T("Health_WinREStatusUnknown");
                TxtWinREStatus.SetResourceReference(TextBlock.ForegroundProperty, "SubTextBrush");
                WinREStateMark.Text = "—";
            }
            else if (result.Enabled)
            {
                TxtWinREStatus.Text = LanguageService.T("Health_WinREStatusEnabled");
                TxtWinREStatus.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                WinREStateMark.Text = "✓";
            }
            else
            {
                TxtWinREStatus.Text = LanguageService.T("Health_WinREStatusDisabled");
                TxtWinREStatus.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                WinREStateMark.Text = "!";
            }
        }
    }

    // Εγγυάται SetIdle ακόμα κι αν ο handler πετάξει εξαίρεση (αλλιώς η status bar έμενε "busy").
    internal sealed class BusyScope : IDisposable
    {
        private readonly StatusService.Scope _scope;
        private BusyScope(StatusService.Scope scope) { _scope = scope; }
        public static BusyScope Begin(string label) => new BusyScope(StatusService.BeginScope(label));
        public static BusyScope BeginKey(string key) => new BusyScope(StatusService.BeginKeyScope(key));
        public static BusyScope BeginParts(params StatusService.Part[] parts) => new BusyScope(StatusService.BeginPartsScope(parts));
        public void Dispose() => _scope.Dispose();
    }

    public class RegistryFindingRow : INotifyPropertyChanged
    {
        public RegistryFinding Finding { get; }
        // ΝΕΟ - βελτίωση: η ακριβής registry τοποθεσία (+ValueName αν υπάρχει) που θα διαγραφεί -
        // βλ. σχόλιο στο HealthView.xaml.
        public string RegPathDisplay => string.IsNullOrEmpty(Finding.ValueName) ? Finding.RegPath : $"{Finding.RegPath}\\{Finding.ValueName}";
        public bool CanDelete => HealthCleanupService.CanDeleteFinding(Finding);
        public string ReviewLabel => CanDelete ? Finding.Category : Finding.Category + LanguageService.T("Health_ReviewOnlySuffix");
        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = CanDelete && value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected))); }
        }
        public RegistryFindingRow(RegistryFinding finding) => Finding = finding;
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class RegistryBackupRow
    {
        public string DisplayName { get; }
        public string SubText { get; }
        public string FullPath { get; }
        public bool CanRestore { get; }

        public RegistryBackupRow(RegistryBackupEntry entry)
        {
            CanRestore = entry.State == RegistryBackupState.Ready;
            var state = entry.State switch
            {
                RegistryBackupState.Ready => LanguageService.T("RegState_Ready"),
                RegistryBackupState.AlreadyRestored => LanguageService.T("RegState_Restored"),
                RegistryBackupState.Conflict => LanguageService.T("RegState_Conflict"),
                RegistryBackupState.Legacy => LanguageService.T("RegState_Legacy"),
                _ => LanguageService.T("RegState_Unverified")
            };
            DisplayName = (entry.TargetName ?? entry.FileName) + " · " + state;
            FullPath = entry.FullPath;
            SubText = $"{entry.CreatedAt:yyyy-MM-dd HH:mm}  •  {QuickCleanService.FormatSize(entry.SizeBytes)}  •  {entry.FileName}";
        }
    }

    // "Τυλίγει" ένα BrowserCacheEntry με το εικονίδιό του (ρητό αίτημα χρήστη - βλ.
    // AppIconService/LogoCacheService). Προτεραιότητα στο κατεβασμένο/cached λογότυπο του επίσημου
    // site (συνεπές με τις προτεινόμενες εφαρμογές) - το τοπικό εικονίδιο του εγκατεστημένου exe
    // παραμένει fallback αν η λήψη αποτύχει (π.χ. χωρίς σύνδεση).
    public class BrowserRow : INotifyPropertyChanged
    {
        public BrowserCacheEntry Entry { get; init; } = null!;
        public string Label => Entry.Label;

        private ImageSource? _icon;
        public ImageSource? Icon
        {
            get => _icon;
            set { _icon = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon))); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public static BrowserRow From(BrowserCacheEntry entry)
        {
            var row = new BrowserRow { Entry = entry };
            _ = LoadIconAsync(row);
            return row;
        }

        private static async System.Threading.Tasks.Task LoadIconAsync(BrowserRow row)
        {
            row.Icon = await LogoCacheService.GetLogoAsync(row.Entry.Name);
            if (row.Icon != null) return;
            if (HealthView.BrowserExeCandidates.TryGetValue(row.Entry.Name, out var candidates))
                row.Icon = candidates.Select(AppIconService.GetIconForFile).FirstOrDefault(i => i != null);
            // Unknown identity stays neutral, not a similarly named application.
        }
    }
}
