using System;
using System.Collections.Generic;
using System.Threading;
using System.Linq;
using System.Windows;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class DiskDrilldownWindow : Window
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        private IReadOnlyList<string> _roots;
        private readonly Stack<IReadOnlyList<string>> _history = new();
        private const int MaxDepth = 32;
        private readonly IReadOnlyList<string> _excludedRoots;
        private CancellationTokenSource? _scan;
        private bool _closed;
        private DiskDrilldownSnapshot? _snapshot;
        private IReadOnlyList<DiskSubfolderSize> _visible = Array.Empty<DiskSubfolderSize>();

        public DiskDrilldownWindow(string categoryLabel, IReadOnlyList<string> roots, IReadOnlyList<string>? excludedRoots = null)
        {
            InitializeComponent();
            ThemeManager.AttachWindow(this);
            Title = $"{LanguageService.T("Drilldown_Title")}: {categoryLabel}";
            _roots = roots;
            _excludedRoots = excludedRoots ?? Array.Empty<string>();
            Mode.ItemsSource = new[] { LanguageService.T("Drill_Folders"), LanguageService.T("Drill_Files"), LanguageService.T("Drill_Types") };
            FilterText.ToolTip = LanguageService.T("Drill_FilterTip");
            System.Windows.Automation.AutomationProperties.SetName(FilterText, LanguageService.T("Drill_Filter"));
            System.Windows.Automation.AutomationProperties.SetName(Mode, LanguageService.T("Drill_Category"));
            ExportButton.Content = LanguageService.T("Drill_Export");
            BackButton.Content = LanguageService.T("Drill_Back");
            OpenFolderItem.Header = LanguageService.T("Drill_Analyze");
            CopyPathItem.Header = LanguageService.T("Drill_CopyPath");
            ListResults.ContextMenu.Opened += (_, _) =>
            {
                var row = ListResults.SelectedItem as DiskSubfolderSize;
                OpenFolderItem.IsEnabled = CanNavigate(row);
                CopyPathItem.IsEnabled = row != null && !string.IsNullOrEmpty(row.FullPath);
            };
            Mode.SelectedIndex = 0;
            Loaded += async (_, _) => await RunScanAsync();
            Closed += (_, _) => { _closed = true; _scan?.Cancel(); };
        }

        // ΔΙΟΡΘΩΣΗ (γενικός έλεγχος γραμμής κατάστασης, ρητό αίτημα χρήστη) - η σάρωση είχε ήδη το
        // δικό της τοπικό TxtStatus, αλλά ΔΕΝ άγγιζε καθόλου το κυκλάκι της κύριας γραμμής κατάστασης
        // (StatusService) - ασυνεπές με κάθε άλλη σάρωση της εφαρμογής.
        private async System.Threading.Tasks.Task RunScanAsync()
        {
            if (_closed || _scan != null) return;
            using var scan = new CancellationTokenSource();
            _scan = scan;
            using var activity = StatusService.BeginKeyScope("Drilldown_InProgress");
            _snapshot = null;
            _visible = Array.Empty<DiskSubfolderSize>();
            ListResults.ItemsSource = _visible;
            FilterPanel.IsEnabled = false;
            BackButton.IsEnabled = false;
            TxtScope.Text = string.Join(" · ", _roots);
            TxtStatus.Text = LanguageService.T("Drilldown_InProgress");
            DrawMap();
            try
            {
                var limit = PerformanceProfileService.Current.Tier == PerformanceTier.Low ? 40 : 100;
                var results = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                    () => DiskAnalysisService.DetailedDrilldownAsync(_roots, scan.Token, _excludedRoots, limit), ct: scan.Token);
                if (_closed || scan.IsCancellationRequested)
                {
                    activity.EndKey("Err_Cancelled");
                    return;
                }
                _snapshot = results;
                FilterPanel.IsEnabled = true;
                RefreshResults();
                // Global outcome must not imply a complete inventory when paths were skipped.
                if (results.SkippedFolders > 0)
                    activity.EndFormat("Disk_Skipped", results.SkippedFolders.ToString());
                else
                    activity.EndFormat("Drill_Summary", QuickCleanService.FormatSize(results.ObservedBytes),
                        results.FileCount.ToString(), _visible.Count.ToString(),
                        (Mode.SelectedIndex switch { 1 => results.Files.Count, 2 => results.Types.Count, _ => results.Folders.Count }).ToString(),
                        results.RetainedLimit.ToString());
            }
            catch (OperationCanceledException) when (_closed || scan.IsCancellationRequested)
            {
                activity.EndKey("Err_Cancelled");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError(ex.Message);
                activity.EndKey("Drill_Failed");
                if (!_closed) TxtStatus.Text = LanguageService.T("Drill_Failed");
            }
            finally
            {
                _scan = null;
                if (!_closed) BackButton.IsEnabled = _history.Count > 0;
            }
        }

        private void FiltersChanged(object sender, RoutedEventArgs e) => RefreshResults();
        private void Map_SizeChanged(object sender, SizeChangedEventArgs e) => DrawMap();

        private void RefreshResults()
        {
            if (_snapshot == null || _closed) return;
            var rows = Mode.SelectedIndex switch { 1 => _snapshot.Files, 2 => _snapshot.Types, _ => _snapshot.Folders };
            var filter = FilterText.Text.Trim();
            _visible = rows.Select(row => Mode.SelectedIndex == 2 ? row with
            {
                Name = row.Name == "" ? LanguageService.T("Drill_NoExtension") :
                    row.Name == "*" ? LanguageService.T("Drill_OtherTypes") : row.Name
            } : row).Where(row => filter.Length == 0 || row.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                row.FullPath.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray();
            ListResults.ItemsSource = _visible;
            TxtStatus.Text = string.Format(LanguageService.T("Drill_Summary"), QuickCleanService.FormatSize(_snapshot.ObservedBytes),
                _snapshot.FileCount, _visible.Count, rows.Count, _snapshot.RetainedLimit);
            if (_snapshot.SkippedFolders > 0)
                TxtStatus.Text += " " + string.Format(LanguageService.T("Disk_Skipped"), _snapshot.SkippedFolders);
            DrawMap();
        }

        // Slice-and-dice treemap: area is proportional to the displayed space on
        // disk only. No minimum width that would inflate tiny entries.
        private void DrawMap()
        {
            if (MapCanvas == null) return;
            MapCanvas.Children.Clear();
            if (_snapshot == null || _visible.Count == 0 || MapCanvas.ActualWidth <= 0) return;
            double total = _visible.Sum(row => (double)row.Bytes);
            if (total <= 0) return;
            double left = 0;
            int index = 0;
            foreach (var row in _visible.Where(row => row.Bytes > 0))
            {
                double width = MapCanvas.ActualWidth * row.Bytes / total;
                var block = new System.Windows.Controls.Border
                {
                    Width = width, Height = MapCanvas.ActualHeight,
                    Background = (System.Windows.Media.Brush)FindResource("AccentBrush"),
                    Opacity = 0.45 + (index++ % 4) * 0.15,
                    ToolTip = row.Name + " · " + QuickCleanService.FormatSize(row.Bytes),
                    ClipToBounds = true
                };
                if (width > 54) block.Child = new System.Windows.Controls.TextBlock
                {
                    Text = row.Name, TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = (System.Windows.Media.Brush)FindResource("TextBrush"), Margin = new Thickness(4)
                };
                if (Mode.SelectedIndex == 0)
                {
                    block.Cursor = System.Windows.Input.Cursors.Hand;
                    block.MouseLeftButtonUp += async (_, e) =>
                    {
                        e.Handled = true;
                        await NavigateAsync(row);
                    };
                }
                System.Windows.Controls.Canvas.SetLeft(block, left);
                MapCanvas.Children.Add(block);
                left += width;
            }
        }

        internal static bool IsChildScope(string? candidate, IReadOnlyList<string> roots, IReadOnlyList<string> excluded)
        {
            if (string.IsNullOrWhiteSpace(candidate)) return false;
            try
            {
                var full = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(candidate));
                return roots.Any(root => MaintenancePaths.IsWithin(root, full) &&
                        !string.Equals(System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(root)), full, StringComparison.OrdinalIgnoreCase)) &&
                    !excluded.Any(root => string.Equals(System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(root)), full, StringComparison.OrdinalIgnoreCase) ||
                        MaintenancePaths.IsWithin(root, full));
            }
            catch { return false; }
        }

        private bool CanNavigate(DiskSubfolderSize? row) =>
            !_closed && _scan == null && _snapshot != null && Mode.SelectedIndex == 0 &&
            row != null && _visible.Contains(row) && _history.Count < MaxDepth &&
            IsChildScope(row.FullPath, _roots, _excludedRoots);

        private async System.Threading.Tasks.Task NavigateAsync(DiskSubfolderSize? row)
        {
            if (!CanNavigate(row)) return;
            if (!MaintenancePaths.IsOrdinaryLocalPath(row!.FullPath, allowRemovable: true) ||
                !System.IO.Directory.Exists(row.FullPath))
            {
                TxtStatus.Text = LanguageService.T("Drill_FolderUnavailable");
                return;
            }
            _history.Push(_roots);
            _roots = new[] { row.FullPath };
            FilterText.Clear();
            await RunScanAsync();
        }

        private async void Back_Click(object sender, RoutedEventArgs e)
        {
            if (_closed || _scan != null || _history.Count == 0) return;
            _roots = _history.Pop();
            FilterText.Clear();
            await RunScanAsync();
        }

        private async void OpenFolder_Click(object sender, RoutedEventArgs e) =>
            await NavigateAsync(ListResults.SelectedItem as DiskSubfolderSize);

        private async void Results_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source &&
                System.Windows.Controls.ItemsControl.ContainerFromElement(ListResults, source) is System.Windows.Controls.ListBoxItem item)
                await NavigateAsync(item.DataContext as DiskSubfolderSize);
        }

        private async void Results_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Enter || !CanNavigate(ListResults.SelectedItem as DiskSubfolderSize)) return;
            e.Handled = true;
            await NavigateAsync(ListResults.SelectedItem as DiskSubfolderSize);
        }

        private void Results_RightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source &&
                System.Windows.Controls.ItemsControl.ContainerFromElement(ListResults, source) is System.Windows.Controls.ListBoxItem item)
                ListResults.SelectedItem = item.DataContext;
            else ListResults.SelectedIndex = -1;
        }

        private void CopyPath_Click(object sender, RoutedEventArgs e)
        {
            if (ListResults.SelectedItem is not DiskSubfolderSize row || string.IsNullOrEmpty(row.FullPath)) return;
            try { Clipboard.SetText(row.FullPath); }
            catch (Exception ex) { TxtStatus.Text = UserError.Text(ex); }
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            if (_snapshot == null || _closed) return;
            try
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "JSON (*.json)|*.json", DefaultExt = ".json",
                    FileName = "GearWin-disk-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"
                };
                if (dialog.ShowDialog(this) != true) return;
                var parent = System.IO.Path.GetDirectoryName(dialog.FileName);
                if (parent == null || !MaintenancePaths.IsOrdinaryLocalPath(parent, allowRemovable: true))
                    throw new System.IO.IOException("Unsafe or unavailable export folder.");
                using var output = new System.IO.FileStream(dialog.FileName, System.IO.FileMode.CreateNew, System.IO.FileAccess.Write, System.IO.FileShare.None);
                System.Text.Json.JsonSerializer.Serialize(output, new
                {
                    scope = "Accessible logical bytes; skipped/unavailable paths and capped result lists are not a complete disk inventory",
                    roots = _roots, excludedRoots = _excludedRoots, snapshot = _snapshot
                }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                TxtStatus.Text = LanguageService.T("Drill_Exported");
            }
            catch (Exception ex) { TxtStatus.Text = UserError.Text(ex); }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}
