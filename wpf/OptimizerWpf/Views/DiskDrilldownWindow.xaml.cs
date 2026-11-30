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

        public DiskDrilldownWindow(string categoryLabel, IReadOnlyList<string> roots, IReadOnlyList<string>? excludedRoots = null)
        {
            InitializeComponent();
            ThemeManager.AttachWindow(this);
            Title = $"{LanguageService.T("Drilldown_Title")}: {categoryLabel}";
            _roots = roots;
            _excludedRoots = excludedRoots ?? Array.Empty<string>();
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
                var results = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                    () => DiskAnalysisService.DrilldownAsync(_roots, scan.Token, _excludedRoots), ct: scan.Token);
                if (_closed || scan.IsCancellationRequested) return;
                if (results.Count == 0)
                {
                    TxtStatus.Text = LanguageService.T("Drilldown_NoSubfolders");
                    return;
                }
                TxtStatus.Text = $"{LanguageService.T("Drilldown_SortedBySizePrefix")}{results.Count}):";
                ListResults.ItemsSource = results.ToList();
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

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}
