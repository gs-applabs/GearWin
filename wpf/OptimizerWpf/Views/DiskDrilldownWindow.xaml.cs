using System;
using System.Collections.Generic;
using System.Threading;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
        private CancellationTokenSource? _export;
        private DateTimeOffset _capturedAt;
        private DiskInventoryTrendService.Receipt? _trend;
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
            AnalyzeSelectedButton.Content = LanguageService.T("Drill_Analyze");
            CopySelectedButton.Content = LanguageService.T("Drill_CopyPath");
            ListResults.ContextMenu.Opened += (_, _) =>
            {
                var row = ListResults.SelectedItem as DiskSubfolderSize;
                OpenFolderItem.IsEnabled = CanNavigate(row);
                CopyPathItem.IsEnabled = CanCopy(row);
            };
            Mode.SelectedIndex = 0;
            Loaded += async (_, _) => await RunScanAsync();
            ThemeManager.Changed += OnMapThemeChanged;
            Closed += (_, _) =>
            {
                _closed = true;
                ThemeManager.Changed -= OnMapThemeChanged;
                _scan?.Cancel();
                _export?.Cancel();
                MapCanvas.Children.Clear();
            };
        }

        // ΔΙΟΡΘΩΣΗ (γενικός έλεγχος γραμμής κατάστασης, ρητό αίτημα χρήστη) - η σάρωση είχε ήδη το
        // δικό της τοπικό TxtStatus, αλλά ΔΕΝ άγγιζε καθόλου το κυκλάκι της κύριας γραμμής κατάστασης
        // (StatusService) - ασυνεπές με κάθε άλλη σάρωση της εφαρμογής.
        private async System.Threading.Tasks.Task RunScanAsync()
        {
            if (_closed || _scan != null) return;
            _export?.Cancel();
            using var scan = new CancellationTokenSource();
            _scan = scan;
            using var activity = StatusService.BeginKeyScope("Drilldown_InProgress");
            _snapshot = null;
            _trend = null;
            RefreshTrendChart();
            _visible = Array.Empty<DiskSubfolderSize>();
            ListResults.ItemsSource = _visible;
            FilterPanel.IsEnabled = false;
            BackButton.IsEnabled = false;
            RefreshSelectionActions();
            TxtScope.Text = string.Join(" · ", _roots);
            TxtStatus.Text = LanguageService.T("Drilldown_InProgress");
            DrawMap();
            try
            {
                var limit = PerformanceProfileService.Current.Tier == PerformanceTier.Low ? 40 : 100;
                var roots = _roots.ToArray();
                var excluded = _excludedRoots.ToArray();
                var scope = await System.Threading.Tasks.Task.Run(() => DiskInventoryTrendService.ScopeKey(roots, excluded), scan.Token);
                var results = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                    () => DiskAnalysisService.DetailedDrilldownAsync(roots, scan.Token, excluded, limit), ct: scan.Token);
                if (_closed || scan.IsCancellationRequested)
                {
                    activity.EndKey("Err_Cancelled");
                    return;
                }
                _capturedAt = DateTimeOffset.UtcNow;
                _trend = await System.Threading.Tasks.Task.Run(() =>
                {
                    var currentScope = DiskInventoryTrendService.ScopeKey(roots, excluded);
                    return DiskInventoryTrendService.Record(scope == currentScope ? scope : null, results, _capturedAt, scan.Token);
                }, scan.Token);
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
                if (!_closed)
                {
                    BackButton.IsEnabled = _history.Count > 0;
                    RefreshSelectionActions();
                }
            }
        }

        private void FiltersChanged(object sender, RoutedEventArgs e) => RefreshResults();
        private void Map_SizeChanged(object sender, SizeChangedEventArgs e) => DrawMap();
        private void MapSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateMapSelection();
            RefreshSelectionActions();
        }

        private void RefreshSelectionActions()
        {
            if (AnalyzeSelectedButton == null || CopySelectedButton == null || ListResults == null) return;
            var row = ListResults.SelectedItem as DiskSubfolderSize;
            AnalyzeSelectedButton.IsEnabled = CanNavigate(row);
            CopySelectedButton.IsEnabled = CanCopy(row);
            ExportButton.IsEnabled = !_closed && _scan == null && _export == null && _snapshot != null;
        }

        internal static bool CanCopyVisiblePath(DiskSubfolderSize? row, IReadOnlyList<DiskSubfolderSize> visible, bool ready) =>
            ready && row != null && visible.Any(item => ReferenceEquals(item, row)) && !string.IsNullOrWhiteSpace(row.FullPath);

        private bool CanCopy(DiskSubfolderSize? row) =>
            CanCopyVisiblePath(row, _visible, !_closed && _scan == null && _snapshot != null);

        private void OnMapThemeChanged()
        {
            if (_closed || Dispatcher.HasShutdownStarted) return;
            if (Dispatcher.CheckAccess()) DrawMap();
            else Dispatcher.BeginInvoke(new Action(() => { if (!_closed) DrawMap(); }));
        }

        internal static double DisplayedShare(long bytes, double total) =>
            bytes > 0 && double.IsFinite(total) && total > 0 && bytes <= total ? bytes / total : 0;

        internal static Color MapFill(Color surface, Color accent, int index)
        {
            double weight = 0.30 + (index % 4) * 0.20;
            byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * weight);
            return Color.FromRgb(Mix(surface.R, accent.R), Mix(surface.G, accent.G), Mix(surface.B, accent.B));
        }

        private void UpdateMapSelection()
        {
            if (MapCanvas == null || ListResults == null) return;
            foreach (var block in MapCanvas.Children.OfType<Button>())
            {
                bool selected = ReferenceEquals(block.Tag, ListResults.SelectedItem);
                block.BorderThickness = new Thickness(selected ? 2 : 0);
            }
        }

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
            if (_trend is { } trend)
            {
                string Signed(long bytes) => (bytes < 0 ? "−" : bytes > 0 ? "+" : "") + QuickCleanService.FormatSize(Math.Abs(bytes));
                TxtStatus.Text += "\n" + (trend.Change is { } delta
                    ? string.Format(LanguageService.T("Drill_TrendDelta"), delta.PreviousUtc.ToLocalTime().ToString("g"),
                        Signed(delta.Bytes), delta.FileCount.ToString("+0;-0;0"))
                    : LanguageService.T(trend.Saved ? "Drill_TrendFirst" : "Drill_TrendUnavailable"));
                if (trend.Change?.LargestMatched is { } folder)
                    TxtStatus.Text += "\n" + string.Format(LanguageService.T("Drill_TrendMatched"), folder.Name, Signed(folder.Bytes));
            }
            DrawMap();
            RefreshTrendChart();
            RefreshSelectionActions();
        }

        internal sealed record TrendBar(string Date, string Value, double Height, string Accessible);

        internal static IReadOnlyList<TrendBar> TrendBars(IReadOnlyList<DiskInventoryTrendService.TrendPoint> points)
        {
            if (points.Count == 0 || points.Count > DiskInventoryTrendService.MaxPerScope ||
                points.Any(p => p.Bytes < 0 || p.FileCount < 0 || p.CapturedAtUtc == default) ||
                points.Select(p => p.CapturedAtUtc).Distinct().Count() != points.Count)
                return Array.Empty<TrendBar>();
            double maximum = Math.Max(1d, points.Max(p => (double)p.Bytes));
            return points.OrderBy(p => p.CapturedAtUtc).Select(p => new TrendBar(
                p.CapturedAtUtc.ToLocalTime().ToString("d"), QuickCleanService.FormatSize(p.Bytes),
                42d * (p.Bytes / maximum),
                $"{p.CapturedAtUtc.ToLocalTime():g} · {QuickCleanService.FormatSize(p.Bytes)} · {p.FileCount:N0}")).ToArray();
        }

        private void RefreshTrendChart()
        {
            if (TrendPanel == null || TrendHistory == null) return;
            var bars = TrendBars(_trend?.Points ?? Array.Empty<DiskInventoryTrendService.TrendPoint>());
            TrendHistory.ItemsSource = bars;
            TrendPanel.Visibility = bars.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // Tiny tiles keep their true area and remain accessible in the existing result list.
        internal static bool MapTileKeyboardReachable(double width, double height) =>
            double.IsFinite(width) && double.IsFinite(height) && width >= 24 && height >= 24;

        // Two-dimensional treemap: area represents only the displayed
        // space on disk. Tiny entries remain selectable in the existing list.
        private void DrawMap()
        {
            if (MapCanvas == null) return;
            var focusedRow = MapCanvas.Children.OfType<Button>().FirstOrDefault(b => b.IsKeyboardFocused)?.Tag;
            MapCanvas.Children.Clear();
            if (_closed || _snapshot == null || _visible.Count == 0 || MapCanvas.ActualWidth <= 0) return;
            Button? restoreFocus = null;
            double total = _visible.Where(row => row.Bytes > 0).Sum(row => (double)row.Bytes);
            if (total <= 0) return;
            int index = 0;
            foreach (var tile in DiskTreemapLayout.Build(_visible.Select(row => row.Bytes).ToArray(),
                MapCanvas.ActualWidth, MapCanvas.ActualHeight))
            {
                var row = _visible[tile.Index];
                double share = DisplayedShare(row.Bytes, total);
                if (tile.Width <= 0 || tile.Height <= 0) continue;
                var surface = ((SolidColorBrush)FindResource("CardBgBrush")).Color;
                var accent = ((SolidColorBrush)FindResource("AccentBrush")).Color;
                var fill = MapFill(surface, accent, index++);
                var text = OpsisThemeBridge.ReadableText(((SolidColorBrush)FindResource("TextBrush")).Color, fill);
                var tooltip = row.Name + " · " + QuickCleanService.FormatSize(row.Bytes) + " / " +
                    (total < long.MaxValue ? QuickCleanService.FormatSize((long)total) : total.ToString("N0") + " B") + " · " + share.ToString("P1");
                bool reachable = MapTileKeyboardReachable(tile.Width, tile.Height);
                var block = new Button
                {
                    Style = (Style)FindResource("DiskMapTileStyle"),
                    Width = tile.Width, Height = tile.Height,
                    Focusable = reachable, IsTabStop = reachable,
                    Background = new SolidColorBrush(fill),
                    BorderBrush = new SolidColorBrush(text),
                    ToolTip = tooltip, Tag = row, ClipToBounds = true,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                System.Windows.Automation.AutomationProperties.SetName(block, tooltip);
                if (!string.IsNullOrWhiteSpace(row.FullPath))
                    System.Windows.Automation.AutomationProperties.SetHelpText(block, row.FullPath);
                if (reachable && ReferenceEquals(row, focusedRow)) restoreFocus = block;
                if (tile.Width > 64 && tile.Height >= 22)
                {
                    var labels = new StackPanel { Margin = new Thickness(4) };
                    labels.Children.Add(new TextBlock
                    {
                        Text = row.Name, TextTrimming = TextTrimming.CharacterEllipsis,
                        Foreground = new SolidColorBrush(text), FontWeight = FontWeights.SemiBold
                    });
                    if (tile.Height >= 44)
                        labels.Children.Add(new TextBlock
                        {
                            Text = share.ToString("P1") + " · " + QuickCleanService.FormatSize(row.Bytes),
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            Foreground = new SolidColorBrush(text), FontSize = 10
                        });
                    block.Content = labels;
                }
                block.Click += async (_, e) =>
                {
                    e.Handled = true;
                    if (_closed || !_visible.Any(item => ReferenceEquals(item, row))) return;
                    ListResults.SelectedItem = row;
                    ListResults.ScrollIntoView(row);
                    if (Mode.SelectedIndex == 0 && CanNavigate(row)) await NavigateAsync(row);
                    else ListResults.Focus();
                };
                System.Windows.Controls.Canvas.SetLeft(block, tile.X);
                System.Windows.Controls.Canvas.SetTop(block, tile.Y);
                MapCanvas.Children.Add(block);
            }
            UpdateMapSelection();
            if (restoreFocus != null) restoreFocus.Focus();
            else if (focusedRow != null) ListResults.Focus();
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
            if (ListResults.SelectedItem is not DiskSubfolderSize row || !CanCopy(row)) return;
            try { Clipboard.SetText(row.FullPath); }
            catch (Exception ex) { TxtStatus.Text = UserError.Text(ex); }
        }

        private async void Export_Click(object sender, RoutedEventArgs e)
        {
            if (_snapshot is not { } snapshot || _closed || _scan != null || _export != null) return;
            var roots = _roots.ToArray();
            var excludedRoots = _excludedRoots.ToArray();
            var captured = _capturedAt;
            using var export = new CancellationTokenSource();
            _export = export;
            RefreshSelectionActions();
            try
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "JSON (*.json)|*.json", DefaultExt = ".json",
                    FileName = "GearWin-disk-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"
                };
                if (dialog.ShowDialog(this) != true || _closed || _scan != null ||
                    export.IsCancellationRequested || !ReferenceEquals(_snapshot, snapshot)) return;
                var destination = dialog.FileName;
                await System.Threading.Tasks.Task.Run(() => DiskInventoryExport.Save(destination, roots, excludedRoots,
                    snapshot, captured, export.Token), export.Token);
                if (!_closed && ReferenceEquals(_snapshot, snapshot)) TxtStatus.Text = LanguageService.T("Drill_Exported");
            }
            catch (OperationCanceledException) when (export.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (!_closed && ReferenceEquals(_snapshot, snapshot)) TxtStatus.Text = UserError.Text(ex);
            }
            finally
            {
                _export = null;
                if (!_closed) RefreshSelectionActions();
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}
