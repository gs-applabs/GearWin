using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class PcManagerHomeView : UserControl
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        private System.Threading.CancellationTokenSource? _scoreLifetime;
        private int _scoreGeneration;
        internal bool IsCompactHero { get; private set; }

        internal static bool UseCompactHero(double width) => width < 600;

        private void HeroLayout_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!e.WidthChanged || HeroScoreColumn == null || HeroDetailsPanel == null) return;
            bool compact = UseCompactHero(e.NewSize.Width);
            if (IsCompactHero == compact) return;
            IsCompactHero = compact;
            HeroScoreColumn.Width = compact ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            HeroDetailColumn.Width = compact ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            Grid.SetRow(HeroDetailsPanel, compact ? 1 : 0);
            Grid.SetColumn(HeroDetailsPanel, compact ? 0 : 1);
            HeroScorePanel.Margin = compact ? new Thickness(0, 0, 0, 16) : new Thickness(0, 0, 32, 0);
        }

        public PcManagerHomeView()
        {
            InitializeComponent();
            Loaded += async (_, _) =>
            {
                HealthScoreService.SnapshotAvailable -= OnSnapshot;
                HealthScoreService.SnapshotAvailable += OnSnapshot;
                _scoreLifetime?.Cancel();
                _scoreLifetime?.Dispose();
                _scoreLifetime = new System.Threading.CancellationTokenSource();
                int generation = ++_scoreGeneration;
                await RefreshScoreAsync(generation, _scoreLifetime.Token);
            };
            Unloaded += (_, _) =>
            {
                HealthScoreService.SnapshotAvailable -= OnSnapshot;
                ++_scoreGeneration;
                _scoreLifetime?.Cancel();
                _scoreLifetime?.Dispose();
                _scoreLifetime = null;
            };
        }

        private async System.Threading.Tasks.Task RefreshScoreAsync(int generation, System.Threading.CancellationToken ct)
        {
            try
            {
                var result = await HealthScoreService.ComputeAsync(priority: CorePriority.Background).WaitAsync(ct);
                if (IsLoaded && generation == _scoreGeneration && !ct.IsCancellationRequested)
                {
                    if (HealthScoreService.IsCurrent(result)) ShowScore(result);
                    else { TxtScore.Text = "—"; ScoreArc.Data = Geometry.Empty; TxtHeadline.Text = LanguageService.T("PcmHome_Unknown"); TxtDetail.Text = ""; }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch
            {
                if (!IsLoaded || generation != _scoreGeneration) return;
                TxtScore.Text = "—";
                ScoreArc.Data = Geometry.Empty;
                TxtHeadline.Text = LanguageService.T("PcmHome_Unknown");
                TxtDetail.Text = "";
            }
        }

        private void OnSnapshot(HealthResult result)
        {
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsLoaded && _scoreLifetime is { IsCancellationRequested: false } && HealthScoreService.IsCurrent(result)) ShowScore(result);
            }));
        }

        private void ShowScore(HealthResult result)
        {
            TxtScore.Text = result.DisplayScore;
            ScoreArc.Data = BuildArc(result.IsComplete ? result.Score / 100.0 : 0, 100, 93);
            if (result.Score >= 80)
                ScoreArc.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "AccentBrush");
            else
                ScoreArc.Stroke = new SolidColorBrush(result.Score >= 60 ? Color.FromRgb(0xF5, 0x9E, 0x0B) : Color.FromRgb(0xE5, 0x39, 0x35));
            TxtHeadline.Text = LanguageService.T(!result.IsComplete ? "PcmHome_Unknown" : result.Issues.Count == 0 ? "PcmHome_Healthy" : "PcmHome_NeedsAttention");
            TxtDetail.Text = result.IsComplete && result.Issues.Count == 0
                ? LanguageService.T("PcmHome_HealthyDetail")
                : string.Join("  •  ", result.Issues.Select(i => i.TitleFor(LanguageService.Current)));
        }

        // Τόξο που ξεκινά από την κορυφή και προχωρά δεξιόστροφα· fraction 1.0 = σχεδόν πλήρης κύκλος.
        public static Geometry BuildArc(double fraction, double center, double radius)
        {
            fraction = Math.Clamp(fraction, 0.0, 0.9999);
            if (fraction <= 0) return Geometry.Empty;
            var angle = fraction * 2 * Math.PI;
            var start = new Point(center, center - radius);
            var end = new Point(center + radius * Math.Sin(angle), center - radius * Math.Cos(angle));
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(start, false, false);
                ctx.ArcTo(end, new Size(radius, radius), 0, angle > Math.PI, SweepDirection.Clockwise, true, false);
            }
            geo.Freeze();
            return geo;
        }

        // Ενίσχυση (Boost): ΜΟΝΟ άμεση ελευθέρωση RAM (MemoryCleanerService) - βλ. HomeView.BtnBoost_Click. Ο καθαρισμός αρχείων
        // γίνεται από τον Πλήρη Έλεγχο Υγείας.
        private async void BtnBoost_Click(object sender, RoutedEventArgs e)
        {
            BtnBoost.IsEnabled = false;
            TxtBoostResult.Text = LanguageService.T("PcmHome_Boosting");
            using var activity = StatusService.BeginKeyScope("PcmHome_Boosting");
            try
            {
                var parts = MemoryCleanerService.DescribeParts(await MemoryCleanerService.CleanAsync());
                activity.EndParts(parts);
                if (IsLoaded)
                {
                    TxtBoostResult.Text = StatusService.RenderParts(parts);
                    (Window.GetWindow(this) as MainWindow)?.ShowToast(TxtBoostResult.Text);
                }
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                if (IsLoaded) TxtBoostResult.Text = UserError.Text(ex);
            }
            finally { BtnBoost.IsEnabled = true; }
        }

        private async void BtnFixAllHealth_Click(object sender, RoutedEventArgs e)
        {
            BtnFixAllHealth.IsEnabled = false;
            try { await HealthFixReview.RunAsync(() => IsLoaded); }
            finally { BtnFixAllHealth.IsEnabled = true; }
            if (IsLoaded && _scoreLifetime is { IsCancellationRequested: false } lifetime)
                await RefreshScoreAsync(++_scoreGeneration, lifetime.Token);
        }

        private void BtnHealthCheck_Click(object sender, RoutedEventArgs e) =>
            new HealthCheckWindow { Owner = Window.GetWindow(this) }.ShowDialog();

        private void QuickCard_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string tag }) (Window.GetWindow(this) as MainWindow)?.SelectTab(tag);
        }
    }
}
