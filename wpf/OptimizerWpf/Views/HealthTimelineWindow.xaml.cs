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

        public HealthTimelineWindow()
        {
            InitializeComponent();
            ThemeManager.AttachWindow(this);
            _lifetime = new ViewLifetime(this);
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
            _snapshot = snapshot;
            Render();
        }

        private void FilterChanged(object sender, RoutedEventArgs e) => Render();

        internal static IReadOnlyList<TimelineEntry> FilterEntries(IEnumerable<TimelineEntry> entries, bool problemsOnly, string query)
        {
            query = query.Trim();
            return entries.Where(e => (!problemsOnly || e.IsProblem) &&
                (query.Length == 0 || Label(e).Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                e.Time.ToString("g").Contains(query, StringComparison.CurrentCultureIgnoreCase))).ToArray();
        }

        private void Render()
        {
            if (_snapshot == null || TxtFilter == null || ChkProblems == null) return;
            var missing = new List<string>();
            if (!_snapshot.SystemAvailable) missing.Add("System");
            if (!_snapshot.ApplicationAvailable) missing.Add("Application");
            TxtCoverage.Text = missing.Count == 0 ? "" : LanguageService.T("Timeline_Incomplete") + " " + string.Join(", ", missing);
            var rows = FilterEntries(_snapshot.Entries, ChkProblems.IsChecked == true, TxtFilter.Text);
            TxtStatus.Text = rows.Count != 0 ? "" : _snapshot.Entries.Count == 0 && missing.Count == 0
                ? LanguageService.T("Timeline_None") : LanguageService.T("Net_NoResults");
            ListTimeline.ItemsSource = rows.Select(Row).ToList();
        }

        private static string Label(TimelineEntry e) => e.Kind switch
        {
            TimelineKind.Bsod => LanguageService.T("Timeline_Bsod") + (e.Text.Length > 0 ? " - " + e.Text : ""),
            TimelineKind.Unexpected => LanguageService.T("Timeline_Unexpected"),
            TimelineKind.AppCrash => string.Format(LanguageService.T("Timeline_AppCrash"), e.Text),
            TimelineKind.Driver => string.Format(LanguageService.T("Timeline_Driver"), e.Text),
            _ => string.Format(LanguageService.T("Timeline_Install"), e.Text),
        };

        private static object Row(TimelineEntry e) => new
        {
            When = e.Time.ToString("g"),
            Label = Label(e),
            ProblemVisibility = e.IsProblem ? Visibility.Visible : Visibility.Collapsed,
            Suspect = e.Suspect == null ? "" : string.Format(LanguageService.T("Timeline_Suspect"), Label(e.Suspect), e.Suspect.Time.ToString("g")),
            SuspectVisibility = e.Suspect == null ? Visibility.Collapsed : Visibility.Visible,
        };
    }
}
