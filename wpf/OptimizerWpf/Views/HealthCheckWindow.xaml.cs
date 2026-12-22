using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    // ΝΕΟ - ρητό αίτημα χρήστη: "θέλω αντίστοιχο γραφικό με το Health Check του PC Manager" +
    // "το 'PC status can be optimized' σε δευτερεύον παράθυρο". Δύο φάσεις: σάρωση (πραγματικά scans
    // από ήδη υπάρχοντα services, ΕΝΑ pill φωτίζεται τη φορά) -> αποτελέσματα (κάρτες σύνοψης +
    // Βελτιστοποίηση Τώρα). Καλείται από το Home tab.
    public partial class HealthCheckWindow : Window
    {
        private readonly ObservableCollection<ScanChecklistRow> _checklist = new();
        private readonly ObservableCollection<ResultCardVm> _results = new();
        private bool _cancelled;
        private bool _scanning;
        private bool _applying;
        private bool _hasCompleteScan;
        private bool _initialScanStarted;
        private bool _cleanupInventoryComplete;
        private CancellationTokenSource? _scanCancellation;
        private CancellationToken ScanToken => _scanCancellation?.Token ?? CancellationToken.None;
        private bool CanOptimize => _hasCompleteScan && !_applying && !_scanning && _results.Any(r => r.CanSelect && r.IsSelected);
        internal static bool IsMemoryInventoryComplete(MemoryCleanerService.MemoryStats memory) =>
            memory.TotalBytes > 0 && memory.AvailableBytes >= 0 && memory.AvailableBytes <= memory.TotalBytes;
        private int _eligibleTraceCount;
        private MemoryCleanerService.MemoryStats _memory;
        private (int? Cpu, int? Gpu, int? Ram) _thermalSnapshot;

        // Ευρήματα από τη σάρωση - διατηρούνται για να τα εφαρμόσει το BtnOptimizeNow_Click.
        private IReadOnlyList<QuickCleanItem> _spaceItems = Array.Empty<QuickCleanItem>();
        private IReadOnlyList<RegistryFinding> _traceFindings = Array.Empty<RegistryFinding>();

        // ΝΕΟ - ρητό αίτημα χρήστη: το γράφημα/παράθυρο αποτελεσμάτων να προσθέσει κάτι πέρα από την
        // απλή αντιγραφή του PC Manager's "PC status can be optimized" pill layout. Το ήδη υπάρχον,
        // ήδη δοκιμασμένο HealthScoreService (χρησιμοποιείται αλλού στην Αρχική) υπολογίζει ΜΙΑ
        // πραγματική 0-100 βαθμολογία υγείας από 5 ανεξάρτητους ελέγχους (χώρος δίσκου, εκκρεμής
        // επανεκκίνηση, Defender, πλήθος εκκίνησης, σημεία επαναφοράς) - επαναχρησιμοποιείται εδώ ΩΣ
        // ΕΧΕΙ (καμία διπλή υλοποίηση) για να δώσει στο αποτέλεσμα μια συγκεκριμένη αριθμητική
        // βαθμολογία αντί του γενικού στατικού "!" εικονιδίου, ΚΑΙ μια επιπλέον κάρτα για τυχόν
        // ευρήματα που δεν καλύπτονται ήδη από τα 5 στάδια σάρωσης (π.χ. Defender off, reboot pending).
        private HealthResult? _scoreResult;

        public HealthCheckWindow() : this(true) { }

        // Native visual acceptance can host this window without running any inventory or cleanup.
        internal HealthCheckWindow(bool autoScan)
        {
            InitializeComponent();
            BarScanProgress.ValueChanged += (_, _) => TxtScanProgress.Text = $"{ScanProgressPercent(BarScanProgress.Value, BarScanProgress.Maximum)}%";
            ThemeManager.AttachWindow(this);
            ListScanChecklist.ItemsSource = _checklist;
            ListResultCards.ItemsSource = _results;
            Loaded += async (_, _) =>
            {
                if (!autoScan || _initialScanStarted) return;
                _initialScanStarted = true;
                await RunScanAsync();
            };
            // Κλείσιμο με το X (όχι μόνο το Ακύρωση) πρέπει επίσης να σταματά τη σάρωση/ενημέρωση UI.
            Closed += (_, _) => { _cancelled = true; BoardScan.SetActive(BoardScanRegion.None); _scanCancellation?.Cancel(); };
            Closing += (_, e) => { if (_applying) e.Cancel = true; };
        }

        internal static int ScanProgressPercent(double completed, double maximum) =>
            double.IsFinite(completed) && double.IsFinite(maximum) && maximum > 0
                ? (int)Math.Clamp(Math.Floor(100 * (completed / maximum)), 0, 100) : 0;

        internal static bool CompactHeaderFor(double width) => !double.IsFinite(width) || width < 900;

        internal static void ReflowHeader(FrameworkElement actions, double width)
        {
            if (!double.IsFinite(width) || width <= 0) return;
            bool compact = CompactHeaderFor(width);
            Grid.SetRow(actions, compact ? 1 : 0);
            Grid.SetColumn(actions, compact ? 0 : 2);
            Grid.SetColumnSpan(actions, compact ? 3 : 1);
            actions.Margin = compact ? new Thickness(0, 10, 0, 0) : new Thickness(12, 0, 0, 0);
        }

        private void Header_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!e.WidthChanged || sender is not Grid grid) return;
            var actions = grid == ScanHeader ? ScanHeaderActions : grid == ResultHeader ? ResultHeaderActions : null;
            if (actions != null) ReflowHeader(actions, e.NewSize.Width);
        }

        private void ShowStage(ScanChecklistRow row)
        {
            TxtStageDetailTitle.Text = row.Title;
            TxtStageDetailState.Text = row.StatusText;
            TxtStageDetailBody.Text = row.Description;
            TxtStageDetailValue.Text = row.Detail;
        }

        private void StartStage(int index)
        {
            var row = _checklist[index];
            row.MarkRunning();
            ShowStage(row);
        }

        private void FinishStage(int index, string detail, bool complete = true)
        {
            var row = _checklist[index];
            row.MarkFinished(detail, complete);
            ShowStage(row);
        }

        private (string Detail, bool Complete) StageObservation(string key) => key switch
        {
            "HealthCheck_StageNetwork" => (_networkStatus.Connected
                ? LanguageService.T("HealthCheck_CardNetworkOk") +
                  (_networkStatus.LatencyMs is int ms ? $" ({ms} ms)" : "")
                : LanguageService.T("HealthCheck_CardNetworkFail"), true),
            "HealthCheck_StageSpace" => (_cleanupInventoryComplete
                ? LanguageService.T("HealthCheck_CardSpaceTitlePrefix") + QuickCleanService.FormatSize(_spaceFreeableBytes)
                : LanguageService.T("Check_NoCompleteData"), _cleanupInventoryComplete),
            "HealthCheck_StageTraces" => ($"{_tracesCount} {LanguageService.T("HealthCheck_CardTracesTitleSuffix")}", true),
            "HealthCheck_StageRestore" => ($"{_restorableCount} {LanguageService.T("HealthCheck_CardRestoreTitleSuffix")}", true),
            "HealthCheck_StageApps" => ($"{_appsCount} {LanguageService.T("HealthCheck_CardAppsTitleSuffix")}", true),
            _ => (LanguageService.T("Sys_NotAvailable"), false)
        };

        private async Task RunScanAsync()
        {
            if (_scanning || _applying || _cancelled) return;
            _hasCompleteScan = false;
            RenderMaintenanceSequence(null);
            _cleanupReceipt = null;
            CleanupReceiptPanel.Visibility = Visibility.Collapsed;
            ResultReviewBody.Visibility = Visibility.Visible;
            BtnExportReport.IsEnabled = false;
            BtnRescanResult.IsEnabled = false;
            _cleanupInventoryComplete = false;
            _spaceFreeableBytes = _browserCacheBytes = 0;
            _tracesCount = _eligibleTraceCount = _restorableCount = _appsCount = 0;
            BtnOptimizeNow.IsEnabled = false;
            BtnOptimizeNow.Content = LanguageService.T("HealthCheck_OptimizeNow");
            ScanPanel.Visibility = Visibility.Visible;
            ResultPanel.Visibility = Visibility.Collapsed;
            _scoreResult = null;
            _memory = default;
            _thermalSnapshot = default;
            _networkStatus = default;
            ListDiagnosticCoverage.ItemsSource = null;
            TxtDiagnosticCoverage.Text = "";
            _spaceItems = Array.Empty<QuickCleanItem>();
            ClearResultCards();
            ListCleanupReview.ItemsSource = null;
            TxtOptimizeResult.Text = "";
            _traceFindings = Array.Empty<RegistryFinding>();
            _scanning = true;
            using var cancellation = new CancellationTokenSource();
            _scanCancellation = cancellation;
            using var busy = StatusService.BeginKeyScope("HealthCheck_Scanning");
            try
            {
                await RunScanCoreAsync();
                busy.EndKey(_cancelled ? "Err_Cancelled" :
                    !_hasCompleteScan || !IsDiagnosticComplete ? "Check_Incomplete" : "Adv_Completed");
            }
            catch (OperationCanceledException) when (_cancelled || ScanToken.IsCancellationRequested)
            {
                busy.EndKey("Err_Cancelled");
            }
            catch (Exception ex)
            {
                busy.EndParts(UserError.StatusParts(ex));
                if (!_cancelled)
                {
                    TxtCurrentStage.Text = UserError.Text(ex);
                    var activeRow = _checklist.FirstOrDefault(row => row.IsActive);
                    if (activeRow != null)
                    {
                        activeRow.MarkFailed(UserError.Text(ex));
                        ShowStage(activeRow);
                    }
                    BtnRetryScan.Visibility = Visibility.Visible;
                    ScanPanel.Visibility = Visibility.Visible;
                    ResultPanel.Visibility = Visibility.Collapsed;
                }
            }
            finally
            {
                BoardScan.SetActive(BoardScanRegion.None);
                _scanCancellation = null;
                _scanning = false;
                if (!_cancelled)
                {
                    BtnOptimizeNow.IsEnabled = CanOptimize;
                    BtnExportReport.IsEnabled = _hasCompleteScan;
                    BtnRescanResult.IsEnabled = true;
                    ListResultCards.IsEnabled = _hasCompleteScan;
                }
            }
        }

        private async Task RunScanCoreAsync()
        {
            var stages = new (string TitleKey, string DescKey, Func<Task> Run)[]
            {
                ("HealthCheck_StageNetwork", "HealthCheck_DescNetwork", ScanNetworkAsync),
                ("HealthCheck_StageSpace", "HealthCheck_DescSpace", ScanSpaceAsync),
                ("HealthCheck_StageTraces", "HealthCheck_DescTraces", ScanTracesAsync),
                ("HealthCheck_StageRestore", "HealthCheck_DescRestore", ScanRestoreAsync),
                ("HealthCheck_StageApps", "HealthCheck_DescApps", ScanAppsAsync),
            };

            // ΔΙΟΡΘΩΣΗ - roadmap "Καμία επαναφορά progress bar σε exception": χωρίς αυτό, ένα Retry
            // μετά από αποτυχία θα διπλασίαζε τις γραμμές του checklist (το foreach παρακάτω τις
            // προσθέτει ξανά χωρίς Clear).
            _checklist.Clear();
            BtnRetryScan.Visibility = Visibility.Collapsed;
            foreach (var stage in stages)
                _checklist.Add(new ScanChecklistRow(LanguageService.T(stage.TitleKey), LanguageService.T(stage.DescKey)));
            _checklist.Add(new ScanChecklistRow(LanguageService.T("Home_HealthScore"), LanguageService.T("HealthCheck_CardScoreDesc")));
            _checklist.Add(new ScanChecklistRow(LanguageService.T("Sys_RamTitle"), LanguageService.T("Check_MemoryDesc")));
            _checklist.Add(new ScanChecklistRow(string.Join(" / ", LanguageService.T("Sys_CpuTitle"),
                LanguageService.T("Sys_GpuTitle"), LanguageService.T("Sys_RamTitle")), ""));

            BarScanProgress.Maximum = stages.Length + 3;
            BarScanProgress.Value = 0;
            TxtScanProgress.Text = "0%";
            for (var i = 0; i < stages.Length; i++)
            {
                if (_cancelled) return;
                var stage = stages[i];
                TxtCurrentStage.Text = $"{LanguageService.T("HealthCheck_Scanning")}{LanguageService.T(stage.TitleKey)}...";
                StartStage(i);
                BoardScan.SetActive(BoardScanVisual.RegionForStage(stage.TitleKey));


                // ΔΙΟΡΘΩΣΗ - roadmap "Καμία επαναφορά progress bar σε exception": πριν, μια εξαίρεση
                // σε ΟΠΟΙΟΔΗΠΟΤΕ στάδιο (π.χ. QuickCleanService.ScanAsync μέσα στο ScanSpaceAsync)
                // άφηνε το BarScanProgress παγωμένο, το pill μόνιμα φωτισμένο, και το παράθυρο ΠΟΤΕ
                // δεν έφτανε στη φάση αποτελεσμάτων - μόνο το καθολικό DispatcherUnhandledException
                // έδειχνε ένα message box, χωρίς να αγγίζει καθόλου την τοπική κατάσταση UI εδώ.
                try
                {
                    await stage.Run();
                }
                catch (Exception ex)
                {
                    BoardScan.SetActive(BoardScanRegion.None);
                    if (_cancelled) return;
                    _checklist[i].MarkFailed(UserError.Text(ex));
                    ShowStage(_checklist[i]);
                    TxtCurrentStage.Text = $"{LanguageService.T("HealthCheck_StageFailedPrefix")}{LanguageService.T(stage.TitleKey)}{LanguageService.T("HealthCheck_StageFailedSuffix")}{UserError.Text(ex)}";
                    BtnRetryScan.Visibility = Visibility.Visible;
                    return;
                }

                BoardScan.SetActive(BoardScanRegion.None);
                if (_cancelled) return;
                var observation = StageObservation(stage.TitleKey);
                FinishStage(i, observation.Detail, observation.Complete);
                BarScanProgress.Value = i + 1;
            }

            if (_cancelled) return;
            TxtCurrentStage.Text = LanguageService.T("Home_HealthScore");
            StartStage(stages.Length);
            try
            {
                var score = await HealthScoreService.ComputeAsync(fresh: true).WaitAsync(ScanToken);
                _scoreResult = HealthScoreService.IsCurrent(score) ? score : null;
            }
            catch (OperationCanceledException) when (ScanToken.IsCancellationRequested) { throw; }
            catch { _scoreResult = null; }
            if (_cancelled) return;
            FinishStage(stages.Length, _scoreResult?.DisplayScore ?? LanguageService.T("Check_NoCompleteData"),
                _scoreResult?.IsComplete == true);
            BarScanProgress.Value = stages.Length + 1;
            // ΝΕΟ - roadmap ιδέα #7 (ρητό αίτημα χρήστη: "κάνε τα 4-7") - βλ.
            // Services/HealthScoreDailyHistoryService.cs (ΞΕΧΩΡΙΣΤΟ από το ήδη υπάρχον, in-memory
            // HealthScoreHistoryService που τροφοδοτεί το sparkline της Αρχικής), ίδιο μοτίβο με το
            // Disk Trend (Health tab).
            // Persist only after the remaining probes and the generation check complete.
            TxtCurrentStage.Text = LanguageService.T("Sys_RamTitle");
            StartStage(stages.Length + 1);
            BoardScan.SetActive(BoardScanRegion.Memory);
            try { _memory = await Task.Run(MemoryCleanerService.Snapshot).WaitAsync(ScanToken); }
            catch (OperationCanceledException) when (ScanToken.IsCancellationRequested) { throw; }
            catch { _memory = default; }
            finally { BoardScan.SetActive(BoardScanRegion.None); }
            if (_cancelled) return;
            bool memoryKnown = IsMemoryInventoryComplete(_memory);
            FinishStage(stages.Length + 1, memoryKnown
                ? LanguageService.T("Mem_AvailableRam") + $": {_memory.AvailableGb:0.0} GB / {_memory.TotalBytes / (1024d * 1024d * 1024d):0.0} GB"
                : LanguageService.T("Sys_NotAvailable"), memoryKnown);
            BarScanProgress.Value = stages.Length + 2;
            StartStage(stages.Length + 2);
            await ReadThermalSnapshotAsync();
            if (_cancelled) return;
            bool thermalKnown = IsThermalInventoryComplete(_thermalSnapshot);
            FinishStage(stages.Length + 2, ThermalSummary(), thermalKnown);
            BarScanProgress.Value = stages.Length + 3;
            ClearResultCards();
            BuildResults();
            ScanPanel.Visibility = Visibility.Collapsed;
            ResultPanel.Visibility = Visibility.Visible;

            // ΝΕΟ - roadmap "Προγραμματισμένος Πλήρης Έλεγχος Υγείας" - καταγράφει ΠΟΤΕ ολοκληρώθηκε
            // μια σάρωση, ώστε η Αρχική να μπορεί να υπενθυμίσει αν έχουν περάσει 7+ μέρες.
            _hasCompleteScan = true;
            // The score uses its own weighted evidence contract; missing optional
            // hardware sensors must not corrupt a complete score's daily series.
            if (_scoreResult?.IsComplete == true && HealthScoreService.IsCurrent(_scoreResult))
                HealthScoreDailyHistoryService.RecordIfNeeded(_scoreResult.Score, _scoreResult.Issues.Count);
            if (IsDiagnosticComplete)
            {
                var settings = AppSettingsService.Current;
                var previous = settings.LastHealthCheckRunAt;
                settings.LastHealthCheckRunAt = DateTime.Now;
                if (!AppSettingsService.TrySave()) settings.LastHealthCheckRunAt = previous;
            }
        }

        // The Home temperature provider already coalesces overlapping reads,
        // owns the demand lease and handles unavailable sensors. Cancellation
        // stops this window's wait, not the shared native operation.
        private async Task ReadThermalSnapshotAsync()
        {
            TxtCurrentStage.Text = string.Join(" / ", LanguageService.T("Sys_CpuTitle"),
                LanguageService.T("Sys_GpuTitle"), LanguageService.T("Sys_RamTitle"));
            BoardScan.SetActive(BoardScanVisual.ThermalSnapshotRegions);
            try
            {
                var reading = await SensorService.ReadHomeTemperaturesAsync().WaitAsync(ScanToken);
                _thermalSnapshot = (reading.Cpu, reading.Gpu, reading.Ram);
            }
            catch (OperationCanceledException) when (ScanToken.IsCancellationRequested) { }
            catch (Exception ex) { Trace.TraceWarning("Health check thermal snapshot: " + ex.GetType().Name); }
            finally { BoardScan.SetActive(BoardScanRegion.None); }
        }

        private string ThermalSummary()
        {
            string Format(int? value) => value.HasValue && SensorService.IsValidTemperature(value.Value)
                ? $"{value.Value} °C" : LanguageService.T("Sys_NotAvailable");
            return string.Join("  ·  ",
                LanguageService.T("Sys_CpuTitle") + ": " + Format(_thermalSnapshot.Cpu),
                LanguageService.T("Sys_GpuTitle") + ": " + Format(_thermalSnapshot.Gpu),
                LanguageService.T("Sys_RamTitle") + ": " + Format(_thermalSnapshot.Ram));
        }

        private async void BtnRetryScan_Click(object sender, RoutedEventArgs e) => await RunScanAsync();

        private (bool Connected, int? LatencyMs) _networkStatus;
        private long _spaceFreeableBytes;
        private long _browserCacheBytes;
        private int _tracesCount;
        private int _restorableCount;
        private int _appsCount;

        private async Task ScanNetworkAsync() => _networkStatus = await NetworkService.CheckInternetAsync().WaitAsync(ScanToken);

        private async Task ScanSpaceAsync()
        {
            _spaceItems = await QuickCleanService.ScanHealthCheckAsync(ScanToken);
            _cleanupInventoryComplete = IsCleanupInventoryComplete(_spaceItems);
            _browserCacheBytes = _spaceItems.FirstOrDefault(i => i.Key == "BrowserCache")?.SizeBytes ?? 0;
            _spaceFreeableBytes = _spaceItems.Where(i => SystemMaintenanceService.BuildCleanupPlan(new[] { i }, true, false).Count > 0).Sum(i => i.SizeBytes);
        }

        private async Task ScanTracesAsync()
        {
            _traceFindings = await HealthCleanupService.ScanRegistryAsync(ScanToken);
            _tracesCount = _traceFindings.Count;
            _eligibleTraceCount = _traceFindings.Count(HealthCleanupService.CanDeleteFinding);
        }

        private async Task ScanRestoreAsync() => _restorableCount = await Task.Run(TweakService.CountRestorableTweaks).WaitAsync(ScanToken);

        private async Task ScanAppsAsync()
        {
            var apps = await BloatwareService.ScanUwpAppsAsync().WaitAsync(ScanToken);
            _appsCount = apps.Count;
        }

        // Read-only view of the existing execution policy. The two cleanup groups
        // remain the sole selection controls; no additional categories become eligible.
        internal sealed record CleanupReviewRow(string Label, string Size, double Share, string Mark, Visibility ShareVisibility);
        internal sealed record CleanupReview(IReadOnlyList<CleanupReviewRow> Rows, long? Available, long? Selected);

        internal static CleanupReview BuildCleanupReview(IReadOnlyList<QuickCleanItem> items, bool space, bool browser, bool complete)
        {
            var allowed = SystemMaintenanceService.BuildCleanupPlan(items, true, true).ToHashSet(StringComparer.Ordinal);
            var chosen = SystemMaintenanceService.BuildCleanupPlan(items, space, browser).ToHashSet(StringComparer.Ordinal);
            bool known = complete && items.Count > 0 && items.All(i => i.IsComplete && i.SizeBytes >= 0);
            long? total = known ? items.Where(i => allowed.Contains(i.Key)).Sum(i => i.SizeBytes) : null;
            long? selected = known ? items.Where(i => chosen.Contains(i.Key)).Sum(i => i.SizeBytes) : null;
            var rows = items.OrderByDescending(i => i.SizeBytes).Select(i => new CleanupReviewRow(
                i.Label,
                i.IsComplete && i.SizeBytes >= 0 ? QuickCleanService.FormatSize(i.SizeBytes) : "—",
                total is > 0 && allowed.Contains(i.Key) ? Math.Clamp(100.0 * i.SizeBytes / total.Value, 0, 100) : 0,
                known && chosen.Contains(i.Key) ? "✓" : "—",
                known && allowed.Contains(i.Key) ? Visibility.Visible : Visibility.Hidden)).ToArray();
            return new(rows, total, selected);
        }

        private CleanupReview CurrentCleanupReview() => BuildCleanupReview(_spaceItems,
            _results.Any(r => r.Key == "Space" && r.CanSelect && r.IsSelected),
            _results.Any(r => r.Key == "Browser" && r.CanSelect && r.IsSelected), _cleanupInventoryComplete);

        private void RefreshCleanupReview()
        {
            var review = CurrentCleanupReview();
            TxtCleanupAvailable.Text = review.Available is long total ? QuickCleanService.FormatSize(total) : "—";
            TxtCleanupSelected.Text = review.Selected is long selected ? QuickCleanService.FormatSize(selected) : "—";
            TxtCleanupScope.Text = review.Available.HasValue ? LanguageService.T("HealthCheck_CardSpaceDesc")
                : LanguageService.T("Check_CleanupInventoryIncomplete").Trim();
            BarSelectedCleanup.Visibility = review.Available.HasValue && review.Selected.HasValue ? Visibility.Visible : Visibility.Hidden;
            BarSelectedCleanup.Value = review.Available is > 0 && review.Selected is long chosen
                ? Math.Clamp(100.0 * chosen / review.Available.Value, 0, 100) : 0;
            ListCleanupReview.ItemsSource = review.Rows;
            BtnOptimizeNow.IsEnabled = CanOptimize;
        }

        private void ResultSelectionChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ResultCardVm.IsSelected)) RefreshCleanupReview();
        }

        private void ClearResultCards()
        {
            foreach (var card in _results) card.PropertyChanged -= ResultSelectionChanged;
            _results.Clear();
        }

        internal static bool IsCleanupInventoryComplete(IReadOnlyList<QuickCleanItem> items)
        {
            var required = QuickCleanService.HealthCheckCategories();
            return required.Count > 0 && items.Count == required.Count &&
                items.Select(item => item.Key).ToHashSet(StringComparer.Ordinal).SetEquals(required) &&
                items.All(item => item.IsComplete && item.SizeBytes >= 0);
        }

        internal static bool IsThermalInventoryComplete((int? Cpu, int? Gpu, int? Ram) temperatures) =>
            new[] { temperatures.Cpu, temperatures.Gpu, temperatures.Ram }
                .All(value => value.HasValue && SensorService.IsValidTemperature(value.Value));

        internal static bool HasCompleteDiagnosticEvidence(bool scoreCurrentAndComplete, bool cleanupComplete,
            bool memoryComplete, bool thermalComplete) =>
            scoreCurrentAndComplete && cleanupComplete && memoryComplete && thermalComplete;

        private bool IsDiagnosticComplete => HasCompleteDiagnosticEvidence(
            _scoreResult?.IsComplete == true && HealthScoreService.IsCurrent(_scoreResult),
            _cleanupInventoryComplete, IsMemoryInventoryComplete(_memory), IsThermalInventoryComplete(_thermalSnapshot));

        internal sealed record DiagnosticRow(string Label, string Points, double Percent, Visibility BarVisibility);

        internal static IReadOnlyList<DiagnosticRow> DiagnosticRows(HealthResult? result)
        {
            if (result == null) return Array.Empty<DiagnosticRow>();
            return result.Components.Select(component => new DiagnosticRow(
                LanguageService.T(component.SubjectKey),
                component.Points is int points ? $"{points}/{component.Maximum}" : "—",
                component.Points is int value && component.Maximum > 0 ? Math.Clamp(100d * value / component.Maximum, 0, 100) : 0,
                component.Points.HasValue && component.Maximum > 0 ? Visibility.Visible : Visibility.Hidden)).ToArray();
        }

        // Summary cards and exported report must not turn a partial scan into a
        // verified zero. The execution policy and detailed review remain unchanged.
        internal static string CleanupAmountLabel(long bytes, bool complete) =>
            complete && bytes >= 0 ? QuickCleanService.FormatSize(bytes) : LanguageService.T("Opt_Unknown");

        internal static string ScoreFindingLabel(HealthResult? result) =>
            result?.IsComplete == true
                ? $"{result.Issues.Count} {LanguageService.T("HealthCheck_CardScoreTitleSuffix")}"
                : LanguageService.T("Check_NoCompleteData");

        private void BuildResults()
        {
            if (_scoreResult != null && !HealthScoreService.IsCurrent(_scoreResult)) _scoreResult = null;
            TxtThermalSnapshot.Text = ThermalSummary();
            ListDiagnosticCoverage.ItemsSource = DiagnosticRows(_scoreResult);
            TxtDiagnosticCoverage.Text = _scoreResult == null || _scoreResult.Components.Count == 0
                ? LanguageService.T("Check_NoCompleteData")
                : string.Format(LanguageService.T("Visual_DiagnosticCoverageSummary"),
                    _scoreResult.Components.Count(component => component.Points.HasValue),
                    _scoreResult.Components.Count, _scoreResult.EvidenceRange);
            bool memoryKnown = IsMemoryInventoryComplete(_memory);
            bool memoryPressure = memoryKnown && MemoryCleanerService.NeedsMaintenance(_memory);
            var anyIssue = _spaceFreeableBytes > 1024 * 1024 || _tracesCount > 0 || memoryPressure || (_scoreResult?.Issues.Count ?? 0) > 0;
            TxtResultHeadline.Text = LanguageService.T(anyIssue ? "HealthCheck_HeadlineIssues" : "HealthCheck_HeadlineGood");

            var score = _scoreResult?.Score ?? 0;
            TxtScoreBadge.Text = _scoreResult?.DisplayScore ?? "—";
            ScoreBadge.BorderBrush = _scoreResult?.HasCriticalIssue == true ? new SolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35)) : _scoreResult?.IsComplete != true ? (Brush)FindResource("CardBorderBrush") : new SolidColorBrush(score >= 80 ? Color.FromRgb(0x4C, 0xAF, 0x50) : score >= 50 ? Color.FromRgb(0xFF, 0x98, 0x00) : Color.FromRgb(0xE5, 0x39, 0x35));
            TxtScoreLine.Text = _scoreResult?.IsComplete != true ? LanguageService.T("Check_ScoreUnavailable") : $"{LanguageService.T("HealthCheck_ScorePrefix")}{score}/100";
            if (_scoreResult?.ScoreExplanation is string explanation && explanation.Length > 0) TxtScoreLine.Text += " · " + explanation;
            if (!IsDiagnosticComplete) TxtResultHeadline.Text = LanguageService.T("Check_Incomplete");
            if (_scoreResult?.HasCriticalIssue == true && !IsDiagnosticComplete)
                TxtResultHeadline.Text = LanguageService.T("HealthCheck_HeadlineIssues") + " · " + TxtResultHeadline.Text;

            _results.Add(new ResultCardVm("Space", LanguageService.T("HealthCheck_CardSpaceTitlePrefix") + CleanupAmountLabel(_spaceFreeableBytes, _cleanupInventoryComplete),
                LanguageService.T("HealthCheck_CardSpaceDesc") + (!_cleanupInventoryComplete ? LanguageService.T("Check_CleanupInventoryIncomplete") : ""), _spaceFreeableBytes > 1024 * 1024 || !_cleanupInventoryComplete, canSelect: _cleanupInventoryComplete && _spaceFreeableBytes > 0, isSelected: _cleanupInventoryComplete && _spaceFreeableBytes > 1024 * 1024,
                actionLabel: null));

            _results.Add(new ResultCardVm("Browser", string.Format(LanguageService.T("Check_BrowserCache"), CleanupAmountLabel(_browserCacheBytes, _cleanupInventoryComplete)),
                LanguageService.T("Check_BrowserCacheDesc") + (!_cleanupInventoryComplete ? LanguageService.T("Check_CleanupInventoryIncomplete") : ""),
                !_cleanupInventoryComplete, canSelect: _cleanupInventoryComplete && _browserCacheBytes > 0, isSelected: false, actionLabel: null));
            _results.Add(new ResultCardVm("Memory", LanguageService.T("Mem_AvailableRam") + ": " +
                (memoryKnown ? $"{_memory.AvailableGb:0.0} GB" : LanguageService.T("Opt_Unknown")),
                LanguageService.T("Check_MemoryDesc"),
                memoryPressure || !memoryKnown, canSelect: memoryPressure, isSelected: false, actionLabel: null));

            _results.Add(new ResultCardVm("Traces", $"{_tracesCount} {LanguageService.T("HealthCheck_CardTracesTitleSuffix")}",
                LanguageService.T("HealthCheck_CardTracesDesc") + " " +
                string.Format(LanguageService.T("Check_TraceCandidates"), _eligibleTraceCount, _tracesCount - _eligibleTraceCount),
                _tracesCount > 0, canSelect: false, isSelected: false,
                actionLabel: LanguageService.T("HealthCheck_CardScoreAction")));

            _results.Add(new ResultCardVm("Restore", $"{_restorableCount} {LanguageService.T("HealthCheck_CardRestoreTitleSuffix")}",
                LanguageService.T("HealthCheck_CardRestoreDesc"), false, canSelect: false, isSelected: false,
                actionLabel: LanguageService.T("HealthCheck_CardScoreAction")));

            _results.Add(new ResultCardVm("Apps", $"{_appsCount} {LanguageService.T("HealthCheck_CardAppsTitleSuffix")}",
                LanguageService.T("HealthCheck_CardAppsDesc"), false, canSelect: false, isSelected: false,
                actionLabel: LanguageService.T("HealthCheck_CardAppsAction")));

            var netLabel = _networkStatus.Connected
                ? $"{LanguageService.T("HealthCheck_CardNetworkOk")}{(_networkStatus.LatencyMs.HasValue ? $" ({_networkStatus.LatencyMs} ms)" : "")}"
                : LanguageService.T("HealthCheck_CardNetworkFail");
            _results.Add(new ResultCardVm("Network", netLabel, LanguageService.T("HealthCheck_CardNetworkDesc"), false, canSelect: false, isSelected: false,
                actionLabel: null));

            // ΝΕΟ - βλ. σχόλιο στο _scoreResult field: ευρήματα του HealthScoreService (Defender off,
            // εκκρεμής επανεκκίνηση, πολλά προγράμματα εκκίνησης, χωρίς πρόσφατο σημείο επαναφοράς)
            // που ΔΕΝ καλύπτονται ήδη από τα 5 στάδια σάρωσης παραπάνω - μόνο ενημερωτική κάρτα (χωρίς
            // CheckBox/επιλογή), ίδιο πνεύμα ασφάλειας με την κάρτα "Apps": καμία αυτόματη ενέργεια σε
            // ρυθμίσεις ασφαλείας/συστήματος χωρίς ρητή επιβεβαίωση του χρήστη στην αντίστοιχη καρτέλα.
            var extraIssues = _scoreResult?.Issues ?? Array.Empty<HealthIssue>();
            var scoreDesc = extraIssues.Count > 0
                ? $"{LanguageService.T("HealthCheck_CardScoreDesc")} {string.Join("  •  ", extraIssues.Select(i => i.Title))}"
                : _scoreResult?.IsComplete != true ? LanguageService.T("Check_NoCompleteData") : LanguageService.T("HealthCheck_CardScoreAllGood");
            // ΝΕΟ - roadmap "HealthScoreService ευρήματα - ενέργεια διόρθωσης": ίδιο πνεύμα με την
            // κάρτα "Apps" - κουμπί που πηγαίνει κατευθείαν στην καρτέλα Σύστημα (καλύπτει Startup Apps
            // + Σημεία Επαναφοράς, 2 από τα 4 πιθανά είδη ευρήματος) αντί για καμία ενέργεια. Το Defender
            // ΔΕΝ ελέγχεται από καμία καρτέλα της εφαρμογής (μόνο εμφανίζεται, ΠΟΤΕ αλλάζεται αυτόματα -
            // βλ. Help_Home_HealthScore) - η καρτέλα Σύστημα παραμένει ο πιο λογικός γενικός προορισμός.
            _results.Add(new ResultCardVm("Score", ScoreFindingLabel(_scoreResult),
                scoreDesc, extraIssues.Count > 0 || _scoreResult?.IsComplete != true, canSelect: false, isSelected: false,
                actionLabel: extraIssues.Count > 0 ? LanguageService.T("HealthCheck_CardScoreAction") : null));
            foreach (var card in _results) card.PropertyChanged += ResultSelectionChanged;
            RefreshCleanupReview();
        }

        private async void BtnExportReport_Click(object sender, RoutedEventArgs e)
        {
            BtnExportReport.IsEnabled = false;
            try
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"{LanguageService.T("HealthCheck_ScorePrefix")}{(_scoreResult?.IsComplete != true ? "—" : _scoreResult.Score + "/100")}");
                sb.AppendLine();
                sb.AppendLine(ThermalSummary());
                sb.AppendLine();
                sb.AppendLine(LanguageService.T("Visual_DiagnosticCoverage"));
                sb.AppendLine(TxtDiagnosticCoverage.Text);
                foreach (var row in DiagnosticRows(_scoreResult))
                    sb.AppendLine($"{row.Label}: {row.Points}");
                sb.AppendLine();
                if (_cleanupReceipt != null)
                {
                    sb.AppendLine(TxtReceiptStatus.Text);
                    sb.AppendLine($"{LanguageService.T("DryRun_Title")}: {TxtReceiptEstimate.Text}");
                    sb.AppendLine(TxtReceiptRemoved.Text);
                    sb.AppendLine($"{LanguageService.T("Opt_Rescan")}: {TxtReceiptRemaining.Text}");
                    sb.AppendLine();
                }
                foreach (var card in _results)
                {
                    sb.AppendLine($"=== {card.Headline} ===");
                    sb.AppendLine(card.Description);
                    sb.AppendLine();
                }

                // ΝΕΟ - roadmap ιδέα #7 (ρητό αίτημα χρήστη: "κάνε τα 4-7" - "αρχείο τάσης στον
                // χρόνο") - το PDF εξαγόμενο εδώ πλέον περιλαμβάνει ΟΛΟΚΛΗΡΟ το ιστορικό βαθμολογιών
                // (όχι μόνο το τρέχον στιγμιότυπο παραπάνω), ίδιο πνεύμα με το Disk Trend section.
                var history = HealthScoreDailyHistoryService.GetHistory();
                if (history.Count > 1)
                {
                    sb.AppendLine($"=== {LanguageService.T("HealthCheck_TrendSectionTitle")} ===");
                    foreach (var snap in history)
                        sb.AppendLine($"{snap.Date}   {snap.Score}/100   ({snap.IssueCount} {LanguageService.T("HealthCheck_TrendIssuesSuffix")})");
                    sb.AppendLine();
                }

                var path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    $"HealthCheck_Report_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");
                await Task.Run(() => PdfExportService.ExportTextReport(path, LanguageService.T("HealthCheck_Title"), sb.ToString()));
                Process.Start(new ProcessStartInfo(OptimizerWpf.Services.SystemExecutables.Explorer, $"/select,\"{path}\"") { UseShellExecute = true });
                TxtOptimizeResult.Text = $"{LanguageService.T("HealthCheck_ExportReportSaved")}{path}";
            }
            catch (Exception ex)
            {
                TxtOptimizeResult.Text = $"{LanguageService.T("HealthCheck_ExportReportFailed")} {UserError.Text(ex)}";
            }
            finally
            {
                BtnExportReport.IsEnabled = true;
            }
        }

        // Receipt tracks confirmed logical bytes independently of estimated inventory.
        // A later failure must not erase a successful earlier cleanup.
        internal sealed record CleanupReceiptState(long? Estimated, long? Removed, long? Remaining, bool Complete)
        {
            internal static double Share(long? value, long? maximum) =>
                value is >= 0 && maximum is > 0 ? Math.Clamp(100.0 * value.Value / maximum.Value, 0, 100) : 0;
            internal long? Scale => Estimated.HasValue && Remaining.HasValue
                ? Math.Max(Estimated.Value, Remaining.Value) : null;
        }
        private CleanupReceiptState? _cleanupReceipt;

        internal void ShowCleanupReceipt(CleanupReceiptState receipt)
        {
            _cleanupReceipt = receipt;
            CleanupReceiptPanel.Visibility = Visibility.Visible;
            TxtReceiptStatus.Text = LanguageService.T(receipt.Complete ? "Sys_Completed" : "Check_Incomplete");
            ReceiptStatusMark.Text = receipt.Complete ? "✓" : "!";
            CleanupReceiptPanel.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty,
                receipt.Complete ? "AccentBrush" : "CardBorderBrush");
            if (!receipt.Complete) CleanupReceiptPanel.BorderBrush = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06));
            TxtReceiptEstimate.Text = receipt.Estimated is long estimate ? QuickCleanService.FormatSize(estimate) : "—";
            TxtReceiptRemoved.Text = receipt.Removed is long removed
                ? string.Format(LanguageService.T("Health_LogicalRemoved"), LanguageService.T("Core_Cleanup"), QuickCleanService.FormatSize(removed))
                : LanguageService.T("Adv_OpNotConfirmed");
            TxtReceiptRemaining.Text = receipt.Remaining is long remaining ? QuickCleanService.FormatSize(remaining) : "—";
            var scale = receipt.Scale;
            BarReceiptBefore.Visibility = BarReceiptAfter.Visibility = scale is > 0 ? Visibility.Visible : Visibility.Hidden;
            BarReceiptBefore.Value = CleanupReceiptState.Share(receipt.Estimated, scale);
            BarReceiptAfter.Value = CleanupReceiptState.Share(receipt.Remaining, scale);
        }

        internal void InvalidateResultReview()
        {
            _hasCompleteScan = false;
            BtnOptimizeNow.IsEnabled = false;
            BtnExportReport.IsEnabled = false;
            ResultReviewBody.Visibility = Visibility.Collapsed;
            TxtResultHeadline.Text = LanguageService.T("Check_Incomplete");
            TxtScoreBadge.Text = "—";
            ScoreBadge.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, "CardBorderBrush");
            TxtScoreLine.Text = LanguageService.T("Check_ScoreUnavailable");
            TxtThermalSnapshot.Text = "";
        }

        private async void BtnRescanResult_Click(object sender, RoutedEventArgs e) => await RunScanAsync();

        private void RenderMaintenanceSequence(MaintenanceStageReceipt? receipt)
        {
            var rows = receipt?.Snapshot();
            ListMaintenanceStages.ItemsSource = rows?.Select((row, i) => new
            {
                Number = i + 1,
                Label = LanguageService.T(MaintenanceStageReceipt.StageKey(row.Stage)),
                Status = LanguageService.T(MaintenanceStageReceipt.StateKey(row.State))
            }).ToArray();
            MaintenanceSequencePanel.Visibility = rows is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void BtnOptimizeNow_Click(object sender, RoutedEventArgs e)
        {
            if (_applying || _scanning || _cancelled || !CanOptimize) return;
            var planned = _results.Where(r => r.IsSelected && r.CanSelect && r.Key is "Space" or "Browser" or "Memory").ToList();
            if (planned.Count == 0) { TxtOptimizeResult.Text = LanguageService.T("HealthCheck_NothingSelected"); return; }
            HealthMaintenancePlan proposal;
            try
            {
                proposal = HealthMaintenancePlan.Build(_spaceItems,
                    planned.Any(r => r.Key == "Space"), planned.Any(r => r.Key == "Browser"), planned.Any(r => r.Key == "Memory"));
            }
            catch (Exception ex)
            {
                TxtOptimizeResult.Text = UserError.Text(ex);
                InvalidateResultReview();
                return;
            }

            // Each operation is separately approved before any mutation.
            var accepted = new List<HealthMaintenanceOperation>();
            foreach (var operation in proposal.Reviews)
            {
                var card = planned.Single(r => r.Key == operation.Operation.ToString());
                var preview = new System.Text.StringBuilder(card.Headline).AppendLine().AppendLine(card.Description).AppendLine();
                foreach (var item in _spaceItems.Where(i => operation.Categories.ContainsKey(i.Key)))
                    preview.AppendLine($"• {item.Label}: {QuickCleanService.FormatSize(operation.Categories[item.Key])}");
                preview.AppendLine(LanguageService.T(operation.Operation == HealthMaintenanceOperation.Memory
                    ? "Plan_MemoryRisk" : "Plan_CleanupRisk"));
                preview.AppendLine().Append(LanguageService.T("DryRun_Footer"));
                if (ThemedMessageBox.Show(preview.ToString(), LanguageService.T("DryRun_Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    accepted.Add(operation.Operation);
            }
            var plan = proposal.Select(accepted);
            if (plan.Stages.Count == 0) { TxtOptimizeResult.Text = LanguageService.T("Health_ToolCancelled"); return; }
            var sequence = string.Join(Environment.NewLine, plan.Stages.Select((stage, index) =>
                $"{index + 1}. " + LanguageService.T(MaintenanceStageReceipt.StageKey(stage))));
            if (ThemedMessageBox.Show(LanguageService.T("Plan_Sequence") + "\n\n" + sequence + "\n\n" +
                    LanguageService.T("DryRun_Footer"), LanguageService.T("DryRun_Title"), MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            bool space = plan.Space;
            bool browser = plan.Browser;
            bool memory = plan.Memory;
            bool files = plan.Files;
            long? estimate = files ? plan.EstimatedBytes : null;
            long? confirmed = null, remaining = null;
            bool cleanupInFlight = false;
            var summary = new List<string>();

            var stageReceipt = new MaintenanceStageReceipt(plan.Stages);
            void StartApprovedStage(HealthMaintenanceStage stage)
            { stageReceipt.Start(stage); RenderMaintenanceSequence(stageReceipt); }
            void FinishApprovedStage(bool returned = true)
            { stageReceipt.Finish(returned); RenderMaintenanceSequence(stageReceipt); }

            _applying = true;
            RenderMaintenanceSequence(stageReceipt);
            _cleanupReceipt = null;
            CleanupReceiptPanel.Visibility = Visibility.Collapsed;
            ListResultCards.IsEnabled = false;
            BtnExportReport.IsEnabled = false;
            BtnRescanResult.IsEnabled = false;
            BarApplyProgress.Visibility = Visibility.Visible;
            BarApplyProgress.IsIndeterminate = true;
            BtnOptimizeNow.IsEnabled = false;
            TxtOptimizeResult.Text = LanguageService.T("HealthCheck_Optimizing");
            using var busy = StatusService.BeginKeyScope("HealthCheck_Optimizing");
            try
            {
                // Preserve the existing deletion policy and the confirmation boundary.
                if (files)
                {
                    StartApprovedStage(HealthMaintenanceStage.Cleanup);
                    cleanupInFlight = true;
                    confirmed = await SystemMaintenanceService.CleanReviewedSelectionAsync(plan.Categories);
                    cleanupInFlight = false;
                    FinishApprovedStage();
                    summary.Add(string.Format(LanguageService.T("Health_LogicalRemoved"), LanguageService.T("Core_Cleanup"), QuickCleanService.FormatSize(confirmed.Value)));
                    StartApprovedStage(HealthMaintenanceStage.CleanupReadback);
                    TxtOptimizeResult.Text = LanguageService.T("Core_CleanupScan");
                    await ScanSpaceAsync();
                    remaining = BuildCleanupReview(_spaceItems, space, browser, _cleanupInventoryComplete).Selected;
                    if (!remaining.HasValue)
                        throw new InvalidOperationException(LanguageService.T("Check_CleanupInventoryIncomplete").Trim());
                    FinishApprovedStage();
                }
                if (memory)
                {
                    StartApprovedStage(HealthMaintenanceStage.Memory);
                    TxtOptimizeResult.Text = LanguageService.T("Sys_RamTitle");
                    summary.Add(MemoryCleanerService.Describe(await MemoryCleanerService.CleanAsync()));
                    FinishApprovedStage();
                }
                StartApprovedStage(HealthMaintenanceStage.FinalReadback);
                TxtOptimizeResult.Text = LanguageService.T("Home_HealthScore");
                _memory = await Task.Run(MemoryCleanerService.Snapshot);
                _scoreResult = await HealthScoreService.ComputeAsync(fresh: true);
                // The previously observed thermal stage cannot certify post-maintenance conditions.
                _thermalSnapshot = default;
                await ReadThermalSnapshotAsync();
                ClearResultCards();
                BuildResults();
                foreach (var card in _results) card.IsSelected = false;
                TxtOptimizeResult.Text = summary.Count > 0 ? string.Join("  •  ", summary) : LanguageService.T("HealthCheck_NothingSelected");
                if (files) ShowCleanupReceipt(new(estimate, confirmed, remaining, true));
                FinishApprovedStage(IsDiagnosticComplete);
                busy.EndKey(IsDiagnosticComplete ? "Adv_Completed" : "Check_Incomplete");
                BtnOptimizeNow.Content = LanguageService.T("HealthCheck_OptimizeNow");
            }
            catch (Exception ex)
            {
                FinishApprovedStage(false);
                if (cleanupInFlight && ex is PartialCleanupException p) confirmed = p.BytesRemoved;
                if (confirmed.HasValue && !summary.Any() && files)
                    summary.Add(string.Format(LanguageService.T("Health_LogicalRemoved"), LanguageService.T("Core_Cleanup"), QuickCleanService.FormatSize(confirmed.Value)));
                TxtOptimizeResult.Text = string.Format(LanguageService.T("Check_OptimizeIncomplete"), UserError.Text(ex)) +
                    (summary.Count > 0 ? " · " + string.Join("  •  ", summary) : "");
                busy.EndParts(UserError.StatusParts(ex));
                InvalidateResultReview();
                if (files) ShowCleanupReceipt(new(estimate, confirmed, remaining, false));
                // Keep the receipt and actual failure visible, rather than returning to a stale 100% scan.
                ScanPanel.Visibility = Visibility.Collapsed;
                ResultPanel.Visibility = Visibility.Visible;
            }
            finally
            {
                _applying = false;
                BarApplyProgress.IsIndeterminate = false;
                BarApplyProgress.Visibility = Visibility.Collapsed;
                ListResultCards.IsEnabled = _hasCompleteScan;
                BtnExportReport.IsEnabled = _hasCompleteScan;
                BtnRescanResult.IsEnabled = true;
                if (_hasCompleteScan) RefreshCleanupReview();
            }
        }

        private void ResultCardAction_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.Button { Tag: string tag }) return;
            if ((Owner as MainWindow ?? Application.Current.MainWindow as MainWindow) is not MainWindow mw) return;
            if (_applying) return;
            switch (tag)
            {
                case "Traces":
                    mw.SelectTab("Health#2");
                    break;
                case "Restore":
                    mw.SelectTab("Tweaks");
                    break;
                case "Apps":
                    // "App Uninstall" ΔΕΝ απεγκαθιστά αυτόματα (μη αναστρέψιμη ενέργεια) - ανοίγει την
                    // καρτέλα Εφαρμογές & Bloat για έλεγχο/επιβεβαίωση από τον χρήστη, ίδιο πνεύμα
                    // ασφάλειας με όλες τις υπόλοιπες καταστροφικές ενέργειες της εφαρμογής.
                    mw.SelectTab("Bloatware#1");
                    break;
                case "Score":
                    // ΝΕΟ - βλ. σχόλιο στο BuildResults(): τα ευρήματα HealthScoreService (Defender/
                    // reboot/startup/restore point) ΔΕΝ διορθώνονται αυτόματα εδώ - πηγαίνει στην
                    // καρτέλα Σύστημα για χειροκίνητο έλεγχο/ενέργεια.
                    // Προορισμός ανάλογα με το πρώτο εύρημα: εκκίνηση -> Εκκίνηση, σημείο επαναφοράς -> Αντίγραφα, ασφάλεια -> Ασφάλεια.
                    var first = _scoreResult?.Issues.FirstOrDefault();
                    var leaf = first == null ? null : HealthAttentionState.Leaf(first);
                    mw.SelectTab(leaf == null ? "Health" : HealthAttentionState.Route(leaf) ?? "Health");
                    break;
                default:
                    return;
            }
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            if (_applying) return;
            _cancelled = true;
            _scanCancellation?.Cancel();
            Close();
        }
    }

    public class ScanChecklistRow : INotifyPropertyChanged
    {
        public string Title { get; }
        public string Description { get; }
        public string StatusText { get; private set; }
        public string Detail { get; private set; } = "";
        public string Symbol { get; private set; } = "○";
        public bool IsActive { get; private set; }
        public Visibility DoneVisibility { get; private set; } = Visibility.Collapsed;
        public event PropertyChangedEventHandler? PropertyChanged;

        public ScanChecklistRow(string title, string description)
        {
            Title = title;
            Description = description;
            StatusText = string.Format(LanguageService.T("Core_WaitingStatus"), title);
        }

        private void Change(string state, string symbol, string detail, bool active, bool completed)
        {
            StatusText = state;
            Symbol = symbol;
            Detail = detail;
            IsActive = active;
            DoneVisibility = completed ? Visibility.Visible : Visibility.Collapsed;
            // All bound properties change atomically from the point of view of the dispatcher.
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        }

        public void MarkRunning() => Change(LanguageService.T("HealthCheck_Scanning") + Title, "◉", "", true, false);
        public void MarkFinished(string detail, bool complete) => Change(
            LanguageService.T(complete ? "Adv_Completed" : "Check_Incomplete"),
            complete ? "✓" : "!", detail, false, complete);
        public void MarkFailed(string error) => Change(
            LanguageService.T("HealthCheck_StageFailedPrefix") + Title + LanguageService.T("HealthCheck_StageFailedSuffix"),
            "×", error, false, false);
        public void MarkDone() => MarkFinished("", true);
    }

    public class ResultCardVm : INotifyPropertyChanged
    {
        public string Key { get; }
        public GlyphKind IconKind => Key switch
        {
            "Space" => GlyphKind.Disk,
            "Browser" => GlyphKind.Globe,
            "Memory" => GlyphKind.Memory,
            "Traces" => GlyphKind.Broom,
            "Restore" => GlyphKind.Restore,
            "Apps" => GlyphKind.Package,
            "Network" => GlyphKind.Wifi,
            "Score" => GlyphKind.Heart,
            _ => GlyphKind.Info
        };
        public string Headline { get; }
        public Brush HeadlineColor { get; }
        public string Description { get; }
        public bool CanSelect { get; }
        public bool HasIssue { get; }
        public Visibility SelectionVisibility => CanSelect ? Visibility.Visible : Visibility.Hidden;
        public string? ActionLabel { get; }
        public Visibility ActionVisibility => string.IsNullOrEmpty(ActionLabel) ? Visibility.Collapsed : Visibility.Visible;

        private bool _isSelected;
        public bool IsSelected { get => _isSelected; set { _isSelected = value; PropertyChanged?.Invoke(this, new(nameof(IsSelected))); } }
        public event PropertyChangedEventHandler? PropertyChanged;

        public ResultCardVm(string key, string headline, string description, bool hasIssue, bool canSelect, bool isSelected, string? actionLabel)
        {
            Key = key;
            Headline = headline;
            Description = description;
            CanSelect = canSelect;
            HasIssue = hasIssue;
            _isSelected = isSelected;
            ActionLabel = actionLabel;
            HeadlineColor = hasIssue ? new SolidColorBrush(Color.FromRgb(0xFF, 0x98, 0x00)) : new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50));
        }
    }
}
