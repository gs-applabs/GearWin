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
        private readonly ObservableCollection<RegistryBackupRow> _regBackups = new();

        public HealthView()
        {
            InitializeComponent();
            ListRegFindings.ItemsSource = _findings;
            ListRegBackups.ItemsSource = _regBackups;
            if (s_regCleanStatusCache != null) TxtRegCleanStatus.Text = s_regCleanStatusCache;
            Loaded += async (_, _) =>
            {
                try
                {
                    if (ListBrowsers.IsVisible) ListBrowsers.ItemsSource = HealthCleanupService.DetectBrowsers().Select(BrowserRow.From).ToList();
                    if (ListDiskTrend.IsVisible) LoadDiskTrend();
                    if (TxtWinREStatus.IsVisible) await RefreshWinREAsync();
                    if (ListRegBackups.IsVisible) await RefreshRegBackupsAsync();
                }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Health view inventory: " + ex.GetType().Name); }
            };
        }

        // ΝΕΟ - roadmap "Τάση υγείας δίσκου (S.M.A.R.T.)" - δείχνει τα στιγμιότυπα που έχει ήδη
        // καταγράψει το SystemView (βλ. DiskHealthHistoryService) - αν ο χρήστης δεν έχει ανοίξει ποτέ
        // την καρτέλα Σύστημα, δεν υπάρχει ακόμα ιστορικό - honest empty state, όχι ψεύτικα δεδομένα.
        private void LoadDiskTrend()
        {
            var all = DiskHealthHistoryService.GetAll();
            var rows = all.Where(kv => kv.Value.Count > 0).Select(kv =>
            {
                var entries = kv.Value.TakeLast(10);
                var summary = string.Join("\n", entries.Select(s =>
                {
                    var healthText = s.Health switch { "Healthy" => LanguageService.T("Sys_DriveHealthy"), "Warning" => LanguageService.T("Sys_DriveWarning"), _ => LanguageService.T("Sys_DriveHealthUnknown") };
                    return $"{s.Date}  {healthText,-14}  {s.FreeGb:0.#}/{s.TotalGb:0.#} GB";
                }));
                return new DiskTrendRow(kv.Key, summary);
            }).ToList();

            ListDiskTrend.ItemsSource = rows;
            TxtNoDiskTrend.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private record DiskTrendRow(string Drive, string Summary);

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

        private bool _toolRunning;

        private System.Threading.CancellationTokenSource? _toolCts;

        private async void RunHealthToolAsync(string busyLabel, System.Func<System.Threading.CancellationToken, System.Threading.Tasks.Task<ServicingResult>> action)
        {
            if (_toolRunning) return;
            _toolRunning = true;
            TxtHealthToolsStatus.Text = $"{busyLabel}...";
            _toolCts = new System.Threading.CancellationTokenSource();
            BtnCancelHealthTool.Visibility = Visibility.Visible;
            BtnCancelHealthTool.IsEnabled = true;
            BtnCancelHealthTool.Content = LanguageService.Current == "el" ? "Ακύρωση αναμονής" : "Cancel pending";
            BtnCancelHealthTool.ToolTip = LanguageService.Current == "el"
                ? "Ακυρώνει εργασία που δεν ξεκίνησε. Η ενεργή επισκευή ολοκληρώνεται με ασφάλεια."
                : "Cancels work that has not started. An active repair is allowed to finish safely.";
            using var busy = BusyScope.Begin(busyLabel);
            ServicingResult result;
            try { result = await action(_toolCts.Token); }
            catch (OperationCanceledException) when (_toolCts.IsCancellationRequested)
            {
                TxtHealthToolsStatus.Text = $"{busyLabel}: {LanguageService.T("Health_ToolCancelled")}";
                return;
            }
            catch (Exception ex) { result = new ServicingResult(ServicingOutcome.Failed, ex.Message); }
            finally
            {
                _toolRunning = false;
                BtnCancelHealthTool.Visibility = Visibility.Collapsed;
                _toolCts.Dispose(); _toolCts = null;
            }
            TxtHealthToolsStatus.Text = result.Outcome switch
            {
                ServicingOutcome.Completed => busyLabel + LanguageService.T("Health_ToolCompletedSuffix"),
                ServicingOutcome.RestartRequired => busyLabel + LanguageService.T("Vive_RestartNeededSuffix"),
                ServicingOutcome.Unconfirmed => busyLabel + ": " + LanguageService.T("PcmHome_Unknown"),
                _ => busyLabel + LanguageService.T("Health_ToolFailedSuffix")
            };
            var output = result.Output;
            var shown = output.Length > 3000 ? output[..3000] + LanguageService.T("Health_OutputTruncatedSuffix") : output;
            ThemedMessageBox.Show(string.IsNullOrWhiteSpace(shown) ? LanguageService.T("Health_NoOutput") : shown, busyLabel, MessageBoxButton.OK,
                result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private void BtnCancelHealthTool_Click(object sender, RoutedEventArgs e)
        {
            _toolCts?.Cancel();
            BtnCancelHealthTool.IsEnabled = false;
            TxtHealthToolsStatus.Text = LanguageService.Current == "el"
                ? "Ζητήθηκε ακύρωση αναμονής. Εάν η επισκευή έχει ξεκινήσει, αναμένεται η ολοκλήρωσή της."
                : "Pending cancellation requested. If repair has started, waiting for completion.";
        }

        private void BtnSfc_Click(object sender, RoutedEventArgs e) => RunHealthToolAsync(LanguageService.T("Health_SfcBtn"), ct => HealthCleanupService.RunSfcScanAsync(ct));
        private void BtnDismCheckHealth_Click(object sender, RoutedEventArgs e) => RunHealthToolAsync("DISM CheckHealth", ct => HealthCleanupService.RunDismCheckHealthAsync(ct));

        private void BtnDismRestoreHealth_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Health_DismRestoreConfirm"),
                    LanguageService.T("Health_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            RunHealthToolAsync(LanguageService.T("Health_DismRestoreFullBtn"), ct => HealthCleanupService.RunDismRestoreHealthAsync(ct));
        }

        private void BtnChkdsk_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Health_ChkdskConfirm"),
                    LanguageService.T("Health_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            RunHealthToolAsync(LanguageService.T("Health_ChkdskBtn"), ct => HealthCleanupService.RunChkdskAsync(ct));
        }

        private void BtnWinSxsCleanup_Click(object sender, RoutedEventArgs e) => RunHealthToolAsync(LanguageService.T("Health_WinSxsBtn"), ct => HealthCleanupService.RunWinSxsCleanupAsync(ct));

        private async void BtnRetrim_Click(object sender, RoutedEventArgs e)
        {
            TxtHealthToolsStatus.Text = LanguageService.T("Health_RunningRetrim");
            using var busy = BusyScope.Begin(LanguageService.T("Health_OptimizingRetrim"));
            var ok = await HealthCleanupService.OptimizeSsdRetrimAsync();
            TxtHealthToolsStatus.Text = ok ? LanguageService.T("Health_RetrimDone") : LanguageService.T("Health_RetrimFailed");
        }

        private async void BtnFixShortcuts_Click(object sender, RoutedEventArgs e)
        {
            TxtHealthToolsStatus.Text = LanguageService.T("Health_ScanningShortcuts");
            using var busy = BusyScope.Begin(LanguageService.T("Health_FindingBrokenShortcuts"));
            if (sender is not Button button) return;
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
            finally { button.IsEnabled = true; }
        }

        private void BtnDotNetVersion_Click(object sender, RoutedEventArgs e) =>
            ThemedMessageBox.Show(HealthCleanupService.GetDotNetFrameworkVersionInfo(), LanguageService.T("Health_DotNetBtn"), MessageBoxButton.OK, MessageBoxImage.Information);

        // Shared because the findings collection survives navigation and view recreation.
        private static bool s_registryActionRunning;

        private async System.Threading.Tasks.Task RunRegistryActionAsync(Func<System.Threading.Tasks.Task> action)
        {
            if (s_registryActionRunning) return;
            s_registryActionRunning = true;
            try { await action(); }
            catch (Exception ex)
            {
                _findings.Clear();
                TxtRegCleanStatus.Text = LanguageService.T("Health_DeletePartialFailed");
                s_regCleanStatusCache = TxtRegCleanStatus.Text;
                System.Diagnostics.Trace.TraceWarning("Registry action failed: " + ex.GetType().Name);
            }
            finally { s_registryActionRunning = false; }
        }

        private async void BtnRegCleanScan_Click(object sender, RoutedEventArgs e)
            => await RunRegistryActionAsync(ScanRegistryForViewAsync);

        private async System.Threading.Tasks.Task ScanRegistryForViewAsync()
        {
            TxtRegCleanStatus.Text = LanguageService.T("Health_ScanInProgress");
            using var busy = BusyScope.Begin(LanguageService.T("Health_ScanningRegistry"));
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
            using var busy = BusyScope.Begin(LanguageService.T("Health_DeletingRegistryItems"));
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

        private int _registryBackupRefreshVersion;

        private async System.Threading.Tasks.Task RefreshRegBackupsAsync()
        {
            int version = ++_registryBackupRefreshVersion;
            _regBackups.Clear(); // stale rows must not authorize restore during refresh
            TxtRegBackupStatus.Text = LanguageService.T("Health_ScanInProgress");
            IReadOnlyList<RegistryBackupEntry> backups;
            try { backups = await HealthCleanupService.ListRegistryBackupsAsync(); }
            catch
            {
                if (version == _registryBackupRefreshVersion)
                    TxtRegBackupStatus.Text = LanguageService.Current == "el"
                        ? "Δεν ήταν δυνατή η επαλήθευση των αντιγράφων." : "Registry backups could not be verified.";
                return;
            }
            if (version != _registryBackupRefreshVersion) return;
            foreach (var b in backups) _regBackups.Add(new RegistryBackupRow(b));
            TxtRegBackupStatus.Text = backups.Count == 0
                ? LanguageService.T("Health_RegBackupEmpty")
                : $"{backups.Count} {LanguageService.T("Health_RegBackupCountSuffix")} · " +
                    (LanguageService.Current == "el" ? "Διαθέσιμα για επαναφορά: " : "Ready to restore: ") +
                    backups.Count(b => b.State == RegistryBackupState.Ready);
        }

        private async void BtnRefreshRegBackups_Click(object sender, RoutedEventArgs e) => await RefreshRegBackupsAsync();

        private void BtnOpenRegBackupFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var folder = HealthCleanupService.OpenableRegistryBackupDirectory();
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
            }
            catch
            {
                TxtRegBackupStatus.Text = LanguageService.Current == "el"
                    ? "Ο ασφαλής φάκελος αντιγράφων δεν είναι διαθέσιμος." : "The protected backup folder is unavailable.";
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

            using var busy = BusyScope.Begin(LanguageService.T("Health_RestoringBackup"));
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

        private async void BtnClearBrowserCache_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: BrowserRow row }) return;
            var browser = row.Entry;
            // ΝΕΟ (roadmap: "σύγκριση πριν/μετά σε καθαρισμούς") - ελεύθερος χώρος στον δίσκο συστήματος
            // πριν/μετά τον καθαρισμό, ώστε ο χρήστης να βλέπει το πραγματικό όφελος, όχι μόνο "έγινε".
            TxtBrowserCacheStatus.Text = $"{LanguageService.T("Health_ClearingCacheForPrefix")}{browser.Label}...";
            using var busy = BusyScope.Begin($"{LanguageService.T("Health_ClearingCachePrefix")}{browser.Label}...");
            try
            {
                var removed = await HealthCleanupService.ClearBrowserCacheAsync(browser);
                if (removed > 0) ImpactTrackingService.RecordBytesFreed(removed);
                TxtBrowserCacheStatus.Text = $"{browser.Label} · {QuickCleanService.FormatSize(removed)} " +
                    (LanguageService.Current == "el" ? "λογικού μεγέθους αρχείων αφαιρέθηκαν" : "logical bytes removed");
            }
            catch (PartialCleanupException partial)
            {
                if (partial.BytesRemoved > 0) ImpactTrackingService.RecordBytesFreed(partial.BytesRemoved);
                TxtBrowserCacheStatus.Text = partial.Message;
            }
            catch (Exception ex) { TxtBrowserCacheStatus.Text = ex.Message; }
        }

        private async void BtnWinRERefresh_Click(object sender, RoutedEventArgs e) => await RefreshWinREAsync();

        private async void BtnWinREEnable_Click(object sender, RoutedEventArgs e)
        {
            var confirm = ThemedMessageBox.Show(
                LanguageService.T("Health_WinREEnableConfirm"),
                LanguageService.T("Health_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;

            using var busy = BusyScope.Begin(LanguageService.T("Health_EnablingWinRE"));
            await HealthCleanupService.EnableWinREAsync();
            await RefreshWinREAsync();
        }

        private async System.Threading.Tasks.Task RefreshWinREAsync()
        {
            WinREStatus result;
            try { result = await HealthCleanupService.GetWinREStatusAsync(); }
            catch { result = new WinREStatus(false, false); }
            if (!result.Success)
            {
                TxtWinREStatus.Text = LanguageService.T("Health_WinREStatusUnknown");
                TxtWinREStatus.Foreground = (Brush)FindResource("SubTextBrush");
            }
            else if (result.Enabled)
            {
                TxtWinREStatus.Text = LanguageService.T("Health_WinREStatusEnabled");
                TxtWinREStatus.Foreground = new SolidColorBrush(Color.FromRgb(90, 200, 120));
            }
            else
            {
                TxtWinREStatus.Text = LanguageService.T("Health_WinREStatusDisabled");
                TxtWinREStatus.Foreground = new SolidColorBrush(Color.FromRgb(230, 90, 90));
            }
        }
    }

    // Εγγυάται SetIdle ακόμα κι αν ο handler πετάξει εξαίρεση (αλλιώς η status bar έμενε "busy").
    internal sealed class BusyScope : IDisposable
    {
        private readonly StatusService.Scope _scope;
        private BusyScope(string label) { _scope = StatusService.BeginScope(label); }
        public static BusyScope Begin(string label) => new BusyScope(label);
        public void Dispose() => _scope.End(LanguageService.T("Ready"));
    }

    public class RegistryFindingRow : INotifyPropertyChanged
    {
        public RegistryFinding Finding { get; }
        // ΝΕΟ - βελτίωση: η ακριβής registry τοποθεσία (+ValueName αν υπάρχει) που θα διαγραφεί -
        // βλ. σχόλιο στο HealthView.xaml.
        public string RegPathDisplay => string.IsNullOrEmpty(Finding.ValueName) ? Finding.RegPath : $"{Finding.RegPath}\\{Finding.ValueName}";
        public bool CanDelete => HealthCleanupService.CanDeleteFinding(Finding);
        public string ReviewLabel => CanDelete ? Finding.Category : Finding.Category + (LanguageService.Current == "el" ? " · Μόνο έλεγχος" : " · Review only");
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
            bool el = LanguageService.Current == "el";
            CanRestore = entry.State == RegistryBackupState.Ready;
            var state = entry.State switch
            {
                RegistryBackupState.Ready => el ? "Έτοιμο για επαναφορά" : "Ready to restore",
                RegistryBackupState.AlreadyRestored => el ? "Ήδη επαναφέρθηκε" : "Already restored",
                RegistryBackupState.Conflict => el ? "Υπάρχει διαφορετική τιμή" : "Existing value differs",
                RegistryBackupState.Legacy => el ? "Παλαιό / μόνο έλεγχος" : "Legacy / review only",
                _ => el ? "Μη επαληθευμένο" : "Not verified"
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
