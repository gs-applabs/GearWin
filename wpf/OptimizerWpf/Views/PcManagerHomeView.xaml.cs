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

        // Presentation only; both Home variants use the same bounded sensor provider.
        private readonly System.Windows.Threading.DispatcherTimer _thermalTimer = new()
        {
            Interval = TimeSpan.FromSeconds(20)
        };
        private System.Threading.CancellationTokenSource? _thermalLifetime;
        private IDisposable? _thermalDemand;
        private IDisposable? _thermalGpuDemand;
        private Window? _thermalHost;
        private bool _thermalReading;
        internal bool IsThermalRefreshActive => _thermalTimer.IsEnabled;

        private void AttachThermalHost()
        {
            DetachThermalHost();
            _thermalHost = Window.GetWindow(this);
            if (_thermalHost != null)
            {
                _thermalHost.StateChanged += ThermalHostStateChanged;
                _thermalHost.IsVisibleChanged += ThermalVisibilityChanged;
            }
            SynchronizeThermals();
        }

        private void DetachThermalHost()
        {
            if (_thermalHost != null)
            {
                _thermalHost.StateChanged -= ThermalHostStateChanged;
                _thermalHost.IsVisibleChanged -= ThermalVisibilityChanged;
            }
            _thermalHost = null;
            StopThermals();
        }

        private void ThermalHostStateChanged(object? sender, EventArgs e) => SynchronizeThermals();
        private void ThermalVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) => SynchronizeThermals();

        private void ClearThermals()
        {
            foreach (var target in new[] { TxtCpuTemp, TxtGpuTemp, TxtRamTemp, TxtDiskTemp })
            {
                target.Text = "—";
                target.ToolTip = null;
            }
            TrendCpu.Clear(); TrendGpu.Clear(); TrendRam.Clear(); TrendDisk.Clear();
            ThermalCpu.Clear(); ThermalGpu.Clear(); ThermalRam.Clear(); ThermalDisk.Clear();
            SetUsage(TxtCpuPercent, BarCpu, null);
            SetUsage(TxtGpuPercent, BarGpu, null);
            SetUsage(TxtRamPercent, BarRam, null);
            SetUsage(TxtDiskPercent, BarDisk, null);
        }

        private void StopThermals()
        {
            _thermalTimer.Stop();
            _thermalLifetime?.Cancel();
            _thermalLifetime?.Dispose();
            _thermalLifetime = null;
            _thermalDemand?.Dispose();
            _thermalDemand = null;
            _thermalGpuDemand?.Dispose();
            _thermalGpuDemand = null;
            _thermalReading = false;
            ClearThermals();
        }

        private void SynchronizeThermals()
        {
            if (!IsLoaded || !IsVisible || _thermalHost == null ||
                !_thermalHost.IsVisible || _thermalHost.WindowState == WindowState.Minimized)
            {
                StopThermals();
                return;
            }
            if (_thermalLifetime != null) return;
            _thermalLifetime = new System.Threading.CancellationTokenSource();
            _thermalDemand = SensorService.Subscribe();
            _thermalGpuDemand = SharedTelemetryService.SubscribeGpu();
            _thermalTimer.Start();
            _ = RefreshThermalsAsync();
        }

        private static void SetUsage(TextBlock text, ProgressBar bar, int? value, HardwareSparkline? trend = null)
        {
            bool valid = value is >= 0 and <= 100;
            text.Text = valid ? $"{value}%" : "—";
            bar.Value = valid ? value!.Value : 0;
            bar.Visibility = valid ? Visibility.Visible : Visibility.Hidden;
            trend?.Push(value);
        }

        private async System.Threading.Tasks.Task RefreshThermalsAsync()
        {
            var lifetime = _thermalLifetime;
            if (lifetime == null || _thermalReading || !_thermalTimer.IsEnabled) return;
            _thermalReading = true;
            var ct = lifetime.Token;
            var topology = HomeDiskMetadataService.TopologyGeneration;
            bool Current() => ReferenceEquals(_thermalLifetime, lifetime) && !ct.IsCancellationRequested &&
                IsLoaded && IsVisible && _thermalHost?.IsVisible == true &&
                _thermalHost.WindowState != WindowState.Minimized;
            try
            {
                var drive = HomeDiskMetadataService.NormalizeDrive(System.IO.Path.GetPathRoot(Environment.SystemDirectory));
                TxtThermalDrive.Text = drive ?? "—";
                var cpu = PerformanceProfileService.SampleCpu();
                int? cpuUsage = double.IsFinite(cpu) && cpu >= 0 && cpu <= 100 ? (int)Math.Round(cpu) : null;
                int? ramUsage = NativeMethods.GlobalMemoryStatusEx(out var mem) && mem.dwMemoryLoad <= 100 ? (int)mem.dwMemoryLoad : null;
                SetUsage(TxtCpuPercent, BarCpu, cpuUsage, TrendCpu);
                SetUsage(TxtRamPercent, BarRam, ramUsage, TrendRam);
                if (Current())
                {
                    IncidentObservationHistory.Record(IncidentMetric.Cpu, cpuUsage);
                    IncidentObservationHistory.Record(IncidentMetric.Ram, ramUsage);
                }
                var sampleTask = SensorService.ReadHomeTemperaturesAsync();
                var sample = await sampleTask.WaitAsync(ct);
                if (!Current()) return;
                if (topology != HomeDiskMetadataService.TopologyGeneration) { ClearThermals(); return; }
                HomeView.SetTempText(TxtCpuTemp, sample.Cpu, "CPU", sample.Pawn, ThermalCpu);
                HomeView.SetTempText(TxtGpuTemp, sample.Gpu, "GPU", sample.Pawn, ThermalGpu);
                HomeView.SetTempText(TxtRamTemp, sample.Ram, "RAM", sample.Pawn, ThermalRam);
                var disk = drive == null ? null : await SensorService.ReadHomeDiskAsync(drive).WaitAsync(ct);
                if (!Current()) return;
                if (topology != HomeDiskMetadataService.TopologyGeneration) { ClearThermals(); return; }
                HomeView.SetTempText(TxtDiskTemp, disk, "Disk", null, ThermalDisk);
                var capacity = drive == null ? null : await HomeView.ReadSharedDiskCapacityAsync(drive, ct);
                if (!Current()) return;
                if (topology != HomeDiskMetadataService.TopologyGeneration) { ClearThermals(); return; }
                int? diskUsage = capacity is { } data ? HomeView.DiskUsedPercent(data.Total, data.Free) : null;
                SetUsage(TxtDiskPercent, BarDisk, diskUsage, TrendDisk);
                if (drive != null) IncidentObservationHistory.Record(IncidentMetric.DiskCapacity, diskUsage, drive);
                var gpu = await SharedTelemetryService.ReadGpuAsync().WaitAsync(ct);
                if (!Current()) return;
                if (topology != HomeDiskMetadataService.TopologyGeneration) { ClearThermals(); return; }
                SetUsage(TxtGpuPercent, BarGpu, gpu, TrendGpu);
                IncidentObservationHistory.Record(IncidentMetric.Gpu, gpu);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (Current()) ClearThermals();
                System.Diagnostics.Trace.TraceWarning("Thermal presentation: " + ex.GetType().Name);
            }
            finally
            {
                if (ReferenceEquals(_thermalLifetime, lifetime)) _thermalReading = false;
            }
        }

        private HardwareDashboardLayout? _hardwareLayout;
        internal void RefreshHardwareLayout() => _hardwareLayout?.RefreshHardwareLayout();

        public PcManagerHomeView()
        {
            InitializeComponent();
            _hardwareLayout = new HardwareDashboardLayout(HardwareCardsGrid, BtnHardwareLayout);
            _thermalTimer.Tick += (_, _) => _ = RefreshThermalsAsync();
            Loaded += (_, _) => AttachThermalHost();
            Unloaded += (_, _) => DetachThermalHost();
            IsVisibleChanged += ThermalVisibilityChanged;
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
                    else { TxtScore.Text = "—"; TxtScore.ToolTip = null; ScoreArc.Data = Geometry.Empty; TxtHeadline.Text = LanguageService.T("PcmHome_Unknown"); TxtDetail.Text = ""; }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch
            {
                if (!IsLoaded || generation != _scoreGeneration) return;
                TxtScore.Text = "—";
                TxtScore.ToolTip = null;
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
            TxtScore.ToolTip = string.Join(Environment.NewLine, new[] { result.CoverageDescription, result.ScoreExplanation }.Where(s => s.Length > 0));
            if (result.HasCriticalIssue)
                ScoreArc.Stroke = new SolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35));
            else if (!result.IsComplete)
                ScoreArc.Stroke = Brushes.Gray;
            else if (result.Score >= 80)
                ScoreArc.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "AccentBrush");
            else
                ScoreArc.Stroke = new SolidColorBrush(result.Score >= 60 ? Color.FromRgb(0xF5, 0x9E, 0x0B) : Color.FromRgb(0xE5, 0x39, 0x35));
            TxtHeadline.Text = LanguageService.T(result.HasCriticalIssue ? "PcmHome_NeedsAttention" : !result.IsComplete ? "PcmHome_Unknown" : result.Issues.Count == 0 ? "PcmHome_Healthy" : "PcmHome_NeedsAttention");
            if (result.HasCriticalIssue && !result.IsComplete) TxtHeadline.Text += " · " + LanguageService.T("PcmHome_Unknown");
            TxtDetail.Text = result.IsComplete && result.Issues.Count == 0
                ? LanguageService.T("PcmHome_HealthyDetail")
                : string.Join("  •  ", result.Issues.Select(i => i.TitleFor(LanguageService.Current)));
            if (result.CoverageDescription.Length > 0)
                TxtDetail.Text += Environment.NewLine + result.CoverageDescription;
            if (!result.IsComplete && result.Components.Count > 0)
                TxtDetail.Text += " · " + result.EvidenceRange;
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
