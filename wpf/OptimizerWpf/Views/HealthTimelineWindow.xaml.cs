using System.Collections.Generic;
using System;
using System.Linq;
using System.Windows;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class HealthTimelineWindow : Window
    {
        private readonly ViewLifetime _lifetime;
        private TimelineSnapshot? _snapshot;
        private bool _renderingDays;
        private DateTime? _selectedDay;
        private IncidentReplayArchive.Document? _archive;
        private bool _archiveAvailable, _archiveSaving;
        private bool _archiveLoaded;
        private IncidentDiagnosticReport? _visibleReport;
        private bool _exportingReplay;

        public HealthTimelineWindow()
        {
            InitializeComponent();
            ThemeManager.AttachWindow(this);
            _lifetime = new ViewLifetime(this);
            CmbArchiveDays.ItemsSource = new[] { 1, 7, 30 };
            CmbArchiveDays.SelectedItem = 7;
            Loaded += async (_, _) => await LoadAsync();
            void RefreshLanguage() { if (Dispatcher.CheckAccess()) Render(); else Dispatcher.BeginInvoke(new Action(Render)); }
            LanguageService.Changed += RefreshLanguage;
            Closed += (_, _) => { LanguageService.Changed -= RefreshLanguage; _snapshot = null; };
        }

        private async System.Threading.Tasks.Task LoadAsync()
        {
            TxtStatus.Text = LanguageService.T("Timeline_Scanning");
            var token = _lifetime.Token;
            TimelineSnapshot snapshot;
            try { snapshot = await HealthTimelineService.ScanSnapshotAsync(ct: token); }
            catch (OperationCanceledException) { return; }
            if (token.IsCancellationRequested) return;
            IncidentReplayArchive.Readback archived;
            try { archived = await System.Threading.Tasks.Task.Run(() => IncidentReplayArchive.Load(DateTimeOffset.UtcNow), token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            if (token.IsCancellationRequested) return;
            _archive = archived.Data;
            _archiveAvailable = archived.Available;
            _archiveLoaded = true;
            CmbArchiveDays.SelectedItem = _archive?.RetentionDays ?? 7;
            _snapshot = snapshot;
            Render();
        }

        private async void SaveArchive_Click(object sender, RoutedEventArgs e)
        {
            if (_archiveSaving || _exportingReplay || !_archiveLoaded || !_archiveAvailable || CmbArchiveDays.SelectedItem is not int days) return;
            if (ThemedMessageBox.Show(LanguageService.T("Timeline_ArchiveConsent"), LanguageService.T("Timeline_ArchiveSave"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var token = _lifetime.Token;
            _archiveSaving = true;
            BtnSaveArchive.IsEnabled = BtnClearArchive.IsEnabled = BtnExportReplay.IsEnabled = CmbArchiveDays.IsEnabled = false;
            using var activity = StatusService.BeginKeyScope("Timeline_ArchiveSave");
            try
            {
                var history = IncidentObservationHistory.Capture();
                _archive = await System.Threading.Tasks.Task.Run(() => IncidentReplayArchive.Save(history, days, token), token);
                activity.EndKey("Adv_Completed");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { activity.EndKey("Err_Cancelled"); }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                if (!token.IsCancellationRequested)
                    ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _archiveSaving = false;
                if (!token.IsCancellationRequested)
                {
                    CmbArchiveDays.IsEnabled = true;
                    Render();
                }
            }
        }

        private async void ClearArchive_Click(object sender, RoutedEventArgs e)
        {
            if (_archiveSaving || _exportingReplay || !_archiveLoaded || !_archiveAvailable) return;
            if (ThemedMessageBox.Show(LanguageService.T("Timeline_ArchiveClearConsent"), LanguageService.T("Timeline_ArchiveClear"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var token = _lifetime.Token;
            if (token.IsCancellationRequested || _archiveSaving || _exportingReplay) return;
            _archiveSaving = true;
            BtnSaveArchive.IsEnabled = BtnClearArchive.IsEnabled = BtnExportReplay.IsEnabled = CmbArchiveDays.IsEnabled = false;
            using var activity = StatusService.BeginKeyScope("Timeline_ArchiveClear");
            try
            {
                _archive = await System.Threading.Tasks.Task.Run(() => IncidentReplayArchive.Clear(token), token);
                activity.EndKey("Adv_Completed");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { activity.EndKey("Err_Cancelled"); }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                if (!token.IsCancellationRequested)
                    ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _archiveSaving = false;
                if (!token.IsCancellationRequested)
                {
                    CmbArchiveDays.SelectedItem = _archive?.RetentionDays ?? 7;
                    CmbArchiveDays.IsEnabled = true;
                    Render();
                }
            }
        }

        private void FilterChanged(object sender, RoutedEventArgs e) => Render();

        private void DayChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_renderingDays) return;
            _selectedDay = (DayChart.SelectedItem as DayRow)?.Day;
            RenderRows();
        }

        private void ClearDay_Click(object sender, RoutedEventArgs e)
        {
            _selectedDay = null;
            if (DayChart != null) DayChart.SelectedItem = null;
            RenderRows();
        }

        internal sealed record DayRow(DateTime Day, int Count, double BarHeight, string DateLabel, string ProblemLabel, string Accessible);

        internal static IReadOnlyList<DayRow> DayRows(IEnumerable<TimelineEntry> entries)
        {
            var days = HealthTimelineService.SummarizeDays(entries);
            int maximum = days.Count == 0 ? 1 : days.Max(d => d.Count);
            return days.Select(d => new DayRow(d.Day, d.Count, 42d * d.Count / maximum,
                d.Day.ToString("d"), "! " + d.Problems,
                $"{d.Day:d}: {d.Count}; {LanguageService.T("Timeline_ProblemsOnly")}: {d.Problems}")).ToArray();
        }

        internal static IReadOnlyList<TimelineEntry> FilterEntries(IEnumerable<TimelineEntry> entries, bool problemsOnly, string query)
        {
            query = query.Trim();
            return entries.Where(e => (!problemsOnly || e.IsProblem) &&
                (query.Length == 0 || Label(e).Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                e.Time.ToString("g").Contains(query, StringComparison.CurrentCultureIgnoreCase))).ToArray();
        }

        private void Render()
        {
            if (_snapshot == null || TxtFilter == null || ChkProblems == null || DayChart == null) return;
            var missing = new List<string>();
            if (!_snapshot.SystemAvailable) missing.Add("System");
            if (!_snapshot.ApplicationAvailable) missing.Add("Application");
            var coverage = new List<string>();
            if (missing.Count != 0) coverage.Add(LanguageService.T("Timeline_Incomplete") + " " + string.Join(", ", missing));
            if (_snapshot.LimitReached) coverage.Add(LanguageService.T("Timeline_Limited"));
            TxtCoverage.Text = string.Join(" · ", coverage);
            if (_archiveLoaded)
            {
                TxtArchiveStatus.Text = _archiveAvailable
                    ? string.Format(LanguageService.T("Timeline_ArchiveStatus"), _archive?.Sessions.Length ?? 0, _archive?.RetentionDays ?? 7)
                    : LanguageService.T("Timeline_ArchiveUnavailable");
                BtnSaveArchive.IsEnabled = BtnClearArchive.IsEnabled = _archiveAvailable && !_archiveSaving && !_exportingReplay;
            }
            var days = DayRows(FilterEntries(_snapshot.Entries, ChkProblems.IsChecked == true, TxtFilter.Text));
            _renderingDays = true;
            try
            {
                DayChart.ItemsSource = days;
                var selection = days.FirstOrDefault(d => d.Day == _selectedDay);
                _selectedDay = selection?.Day;
                DayChart.SelectedItem = selection;
            }
            finally { _renderingDays = false; }
            RenderRows();
        }

        private void RenderRows()
        {
            if (_snapshot == null || DayChart == null || ListTimeline == null) return;
            var rows = FilterEntries(_snapshot.Entries, ChkProblems.IsChecked == true, TxtFilter.Text)
                .Where(e => !_selectedDay.HasValue || e.Time.Date == _selectedDay.Value).ToArray();
            TxtStatus.Text = rows.Length != 0 ? "" : _snapshot.Entries.Count == 0 && _snapshot.Complete
                ? LanguageService.T("Timeline_None") : LanguageService.T("Net_NoResults");
            var history = IncidentObservationHistory.Capture();
            var archive = _archive == null ? null : IncidentReplayArchive.Retain(_archive, DateTimeOffset.UtcNow, _archive.RetentionDays);
            ListTimeline.ItemsSource = rows.Select(e => Row(e, history, archive)).ToList();
            _visibleReport = IncidentDiagnosticReport.Create(_snapshot, rows, history, archive, DateTimeOffset.UtcNow);
            BtnExportReplay.IsEnabled = !_exportingReplay && !_archiveSaving && _visibleReport.Problems.Count > 0;
        }

        private async void ExportReplay_Click(object sender, RoutedEventArgs e)
        {
            if (_exportingReplay || _archiveSaving || _visibleReport is not { Problems.Count: > 0 } report) return;
            _exportingReplay = true;
            BtnExportReplay.IsEnabled = BtnSaveArchive.IsEnabled = BtnClearArchive.IsEnabled = false;
            var token = _lifetime.Token;
            try
            {
                if (ThemedMessageBox.Show(LanguageService.T("Timeline_ExportScope"), LanguageService.T("Drill_Export"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                var picker = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "JSON (*.json)|*.json", DefaultExt = ".json",
                    FileName = "GearWin-incidents-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"
                };
                if (picker.ShowDialog() != true || token.IsCancellationRequested || !ReferenceEquals(_visibleReport, report)) return;
                using var activity = StatusService.BeginKeyScope("Drill_Export");
                try
                {
                    await System.Threading.Tasks.Task.Run(() => report.Save(picker.FileName, token), token);
                    activity.EndKey("Adv_Completed");
                    if (!token.IsCancellationRequested)
                        ThemedMessageBox.Show(LanguageService.T("Adv_Completed"), LanguageService.T("Drill_Export"),
                            MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { activity.EndKey("Err_Cancelled"); }
                catch (Exception ex)
                {
                    activity.EndParts(UserError.StatusParts(ex));
                    if (!token.IsCancellationRequested)
                        ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Sys_ErrorTitle"),
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            finally
            {
                _exportingReplay = false;
                if (!token.IsCancellationRequested) Render();
            }
        }

        private static string Label(TimelineEntry e) => e.Kind switch
        {
            TimelineKind.Bsod => LanguageService.T("Timeline_Bsod") + (e.Text.Length > 0 ? " - " + e.Text : ""),
            TimelineKind.Unexpected => LanguageService.T("Timeline_Unexpected"),
            TimelineKind.AppCrash => string.Format(LanguageService.T("Timeline_AppCrash"), e.Text),
            TimelineKind.Driver => string.Format(LanguageService.T("Timeline_Driver"), e.Text),
            _ => string.Format(LanguageService.T("Timeline_Install"), e.Text),
        };


        private static string MetricLabel(MetricObservation metric) => metric.Metric switch
        {
            IncidentMetric.Cpu => "CPU",
            IncidentMetric.Gpu => "GPU",
            IncidentMetric.Ram => "RAM",
            _ => LanguageService.T("Timeline_ReplayDisk") + " " + metric.Scope
        };

        // Absolute 0–100 percent, not normalized to the largest observation.
        // Missing observations remain in the replay text and have no bar.
        internal sealed record MetricVisual(string ObservationLabel, int Percent, string BaselineLabel,
            Visibility BaselineVisibility, GridLength BeforeRange, GridLength Range, GridLength AfterRange);

        internal static IReadOnlyList<MetricVisual> BuildMetricVisuals(IncidentEvidence evidence)
        {
            static GridLength Star(double value) => new(value, GridUnitType.Star);
            var result = new List<MetricVisual>();
            foreach (var metric in evidence.Metrics)
            {
                if (metric.Percent is not int percent || percent is < 0 or > 100) continue;
                var baseline = evidence.Baselines.FirstOrDefault(b => b.Metric == metric.Metric &&
                    string.Equals(b.Scope, metric.Scope, StringComparison.OrdinalIgnoreCase) &&
                    b.Count >= 3 && b.Minimum >= 0 && b.Maximum <= 100 && b.Minimum <= b.Maximum &&
                    double.IsFinite(b.Mean) && b.Mean >= b.Minimum && b.Mean <= b.Maximum);
                string observation = $"{MetricLabel(metric)}: {percent}% · {metric.At.LocalDateTime:T}";
                string label = baseline == null ? "" : string.Format(LanguageService.T("Timeline_ObservedBaseline"),
                    baseline.Count, baseline.Minimum, baseline.Maximum, baseline.Mean, percent - baseline.Mean);
                // An equal min/max is still meaningful: its precise value is
                // shown in text, without inventing a nonzero interval width.
                result.Add(new(observation, percent, label, baseline == null ? Visibility.Collapsed : Visibility.Visible,
                    Star(baseline?.Minimum ?? 0), Star(baseline == null ? 0 : baseline.Maximum - baseline.Minimum),
                    Star(baseline == null ? 100 : 100 - baseline.Maximum)));
            }
            return result.AsReadOnly();
        }

        internal static string ReplayText(IncidentEvidence evidence)
        {
            if (evidence.Metrics.Count == 0 && evidence.Processes == null)
                return LanguageService.T("Timeline_ReplayMissing");
            var lines = new List<string>();
            foreach (var metric in evidence.Metrics)
            {
                var label = MetricLabel(metric);
                lines.Add($"{label}: {(metric.Percent.HasValue ? metric.Percent + "%" : "—")} · {metric.At.LocalDateTime:T}");
                var baseline = evidence.Baselines.FirstOrDefault(b => b.Metric == metric.Metric &&
                    string.Equals(b.Scope, metric.Scope, StringComparison.OrdinalIgnoreCase));
                if (baseline != null)
                    lines.Add(string.Format(LanguageService.T("Timeline_ObservedBaseline"), baseline.Count,
                        baseline.Minimum, baseline.Maximum, baseline.Mean, metric.Percent!.Value - baseline.Mean));
            }
            if (evidence.Processes is { } batch)
            {
                lines.Add(LanguageService.T("Timeline_ReplayProcesses") + $" · {batch.At.LocalDateTime:T}");
                if (batch.Processes.Count == 0) lines.Add("—");
                foreach (var p in batch.Processes)
                    lines.Add($"{p.Name} (PID {p.Pid}) · {p.WorkingSetMb:0.0} MB");
            }
            return string.Join(Environment.NewLine, lines);
        }

        private static object Row(TimelineEntry e, IncidentObservationHistory.Snapshot history, IncidentReplayArchive.Document? archive)
        {
            // Use one evidence instance for the visible text and chart; no
            // additional sampling, archive read, or causal inference.
            var replay = e.IsProblem ? IncidentReplayArchive.Replay(history, archive, new DateTimeOffset(e.Time))
                : (Evidence: new IncidentEvidence(Array.Empty<MetricObservation>(), null), Archived: false);
            return new
            {
                When = e.Time.ToString("g"),
                Label = Label(e),
                ProblemVisibility = e.IsProblem ? Visibility.Visible : Visibility.Collapsed,
                Suspect = e.Suspect == null ? "" : string.Format(LanguageService.T("Timeline_Suspect"), Label(e.Suspect), e.Suspect.Time.ToString("g")),
                SuspectVisibility = e.Suspect == null ? Visibility.Collapsed : Visibility.Visible,
                Replay = e.IsProblem ? (replay.Archived ? LanguageService.T("Timeline_ArchiveReplay") + "\n" : "") + ReplayText(replay.Evidence) : "",
                MetricVisuals = BuildMetricVisuals(replay.Evidence),
            };
        }
    }
}
