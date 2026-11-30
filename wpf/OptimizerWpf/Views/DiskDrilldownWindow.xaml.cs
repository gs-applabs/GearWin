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

        private readonly IReadOnlyList<string> _roots;
        private readonly IReadOnlyList<string> _excludedRoots;
        private CancellationTokenSource? _scan;
        private bool _closed;
        private DiskDrilldownSnapshot? _snapshot;
        private IReadOnlyList<DiskSubfolderSize> _visible = Array.Empty<DiskSubfolderSize>();
        private bool Greek => LanguageService.Current == "el";

        public DiskDrilldownWindow(string categoryLabel, IReadOnlyList<string> roots, IReadOnlyList<string>? excludedRoots = null)
        {
            InitializeComponent();
            ThemeManager.AttachWindow(this);
            Title = $"{LanguageService.T("Drilldown_Title")}: {categoryLabel}";
            _roots = roots;
            _excludedRoots = excludedRoots ?? Array.Empty<string>();
            Mode.ItemsSource = Greek ? new[] { "Φάκελοι", "Αρχεία", "Τύποι αρχείων" } : new[] { "Folders", "Files", "File types" };
            FilterText.ToolTip = Greek ? "Φίλτρο στα εμφανιζόμενα αποτελέσματα" : "Filter retained results";
            System.Windows.Automation.AutomationProperties.SetName(FilterText, Greek ? "Φίλτρο" : "Filter");
            System.Windows.Automation.AutomationProperties.SetName(Mode, Greek ? "Κατηγορία αποτελεσμάτων" : "Result category");
            ExportButton.Content = Greek ? "Εξαγωγή JSON" : "Export JSON";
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
            try
            {
                var limit = PerformanceProfileService.Current.Tier == PerformanceTier.Low ? 40 : 100;
                var results = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                    () => DiskAnalysisService.DetailedDrilldownAsync(_roots, scan.Token, _excludedRoots, limit), ct: scan.Token);
                if (_closed || scan.IsCancellationRequested) return;
                _snapshot = results;
                FilterPanel.IsEnabled = true;
                RefreshResults();
            }
            catch (OperationCanceledException) when (_closed || scan.IsCancellationRequested) { }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError(ex.Message);
                if (!_closed) TxtStatus.Text = LanguageService.Current == "el"
                    ? "Η ανάλυση δεν ολοκληρώθηκε." : "Analysis did not complete.";
            }
            finally { _scan = null; }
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
                Name = row.Name == "" ? (Greek ? "Χωρίς επέκταση" : "No extension") :
                    row.Name == "*" ? (Greek ? "Λοιποί τύποι (όριο απογραφής)" : "Other types (inventory cap)") : row.Name
            } : row).Where(row => filter.Length == 0 || row.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                row.FullPath.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray();
            ListResults.ItemsSource = _visible;
            TxtStatus.Text = Greek
                ? $"Προσβάσιμα λογικά δεδομένα: {QuickCleanService.FormatSize(_snapshot.ObservedBytes)} · {_snapshot.FileCount:N0} αρχεία · εμφανίζονται {_visible.Count}/{rows.Count}. Όριο {_snapshot.RetainedLimit} μεγαλύτερων φακέλων/αρχείων. Δεν είναι μέτρηση δεσμευμένου χώρου."
                : $"Accessible logical data: {QuickCleanService.FormatSize(_snapshot.ObservedBytes)} · {_snapshot.FileCount:N0} files · showing {_visible.Count}/{rows.Count}. Top {_snapshot.RetainedLimit} folder/file limit. Not allocated disk space.";
            DrawMap();
        }

        // Slice-and-dice treemap: area is proportional to the displayed logical
        // bytes only. No minimum width that would inflate tiny entries.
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
                System.Windows.Controls.Canvas.SetLeft(block, left);
                MapCanvas.Children.Add(block);
                left += width;
            }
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
                TxtStatus.Text = Greek ? "Η απογραφή εξήχθη." : "Inventory exported.";
            }
            catch (Exception ex) { TxtStatus.Text = ex.Message; }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}
