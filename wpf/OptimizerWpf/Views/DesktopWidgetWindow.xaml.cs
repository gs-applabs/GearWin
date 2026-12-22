using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class DesktopWidgetWindow : Window
    {
        private IDisposable? _gpuSubscription;
        private IDisposable? _sensorSubscription;
        private readonly System.Threading.CancellationTokenSource _lifetime = new();
        private bool _gpuReading;
        private long _lastOverlayAttempt;
        private readonly DispatcherTimer _timer;
        private int _currentGamePid = -1;
        private bool _voltageQueryInFlight;
        private bool _closed;
        private long _lastNetworkCheck;
        private long _lastVoltageCheck;
        private int _overlayGeneration;
        private int _visibilityGeneration;
        private bool _initialized;

        public DesktopWidgetWindow()
        {
            InitializeComponent();
            ThemeManager.AttachWindow(this);
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            _timer.Tick += OnTick;
        }

        private void OnTick(object? sender, EventArgs e) => Refresh();

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            var settings = AppSettingsService.Current;
            // ΝΕΟ - θέση null (πρώτη φορά) -> ίδια προεπιλογή κάτω-δεξιά με το tray popup (DPI-ασφαλής, βλ.
            // PopupPlacement). Αλλιώς επαναφέρει την τελευταία θέση όπου το άφησε ο χρήστης (Window_Closing).
            if (settings.DesktopWidgetX is { } wx && settings.DesktopWidgetY is { } wy) { Left = wx; Top = wy; }
            else PopupPlacement.PlaceBottomRightOnCursorMonitor(this);

            if (!_initialized)
            {
                _initialized = true;
                IsVisibleChanged += OnVisibilityChanged;
                PerformanceProfileService.Changed += OnPerformanceChanged;
            }
            OnPerformanceChanged();
            if (IsVisible) { Refresh(); _timer.Start(); }
        }

        private void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_closed) return;
            ++_visibilityGeneration;
            if (!IsVisible) { _timer.Stop(); ReleaseOverlay(); }
            else { _timer.Start(); Refresh(); }
        }

        private void OnPerformanceChanged()
        {
            if (_closed || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(OnPerformanceChanged)); return; }
            _timer.Interval = TimeSpan.FromSeconds(Math.Max(1.5, PerformanceProfileService.Current.HomeRefreshSeconds));
        }

        private void ReleaseOverlay()
        {
            ++_overlayGeneration;
            _gpuSubscription?.Dispose();
            _gpuSubscription = null;
            _sensorSubscription?.Dispose();
            _sensorSubscription = null;
            if (_currentGamePid != -1) GameOverlayService.RequestTarget(null);
            _currentGamePid = -1;
            ClearPresentHistory();
        }

        private void ClearPresentHistory()
        {
            TrendPresentRate.Clear();
            TxtPresentScale.Text = "0–60/s";
            TxtFps.Text = "--";
            RenderPresentTiming(null);
        }

        private async System.Threading.Tasks.Task RefreshGpuAsync()
        {
            if (_gpuReading || _gpuSubscription == null) return;
            _gpuReading = true;
            int generation = _overlayGeneration;
            try
            {
                var value = await SharedTelemetryService.ReadGpuAsync().WaitAsync(_lifetime.Token);
                if (!_closed && IsVisible && generation == _overlayGeneration && _gpuSubscription != null) TxtGpu.Text = value.HasValue ? $"{value}%" : "--";
            }
            catch { }
            finally { _gpuReading = false; }
        }

        private bool _networkCheckInFlight;

        private void Refresh()
        {
            if (_closed || !IsVisible) return;
            int visibilityGeneration = _visibilityGeneration;
            var cpu = PerformanceProfileService.SampleCpu();
            TxtCpu.Text = cpu >= 0 ? $"{cpu:0}%" : "--";

            if (NativeMethods.GlobalMemoryStatusEx(out var mem) && mem.ullTotalPhys > 0)
                TxtRam.Text = $"{mem.dwMemoryLoad}%";

            // Network checks must not postpone overlay polling.
            _ = RefreshNetworkAsync(visibilityGeneration);
            RefreshGameOverlay();
        }

        private async System.Threading.Tasks.Task RefreshNetworkAsync(int visibilityGeneration)
        {
            // 6.9.1: ποτέ επικαλυπτόμενα pings (αργό δίκτυο) και καμία εξαίρεση από async void (θα έφτανε στον global handler κάθε tick)
            if (!_networkCheckInFlight && (_lastNetworkCheck == 0 || Environment.TickCount64 - _lastNetworkCheck >= 20000))
            {
                _lastNetworkCheck = Environment.TickCount64;
                _networkCheckInFlight = true;
                try
                {
                    var (connected, latency) = await NetworkService.CheckInternetAsync().WaitAsync(_lifetime.Token);
                    if (_closed || !IsVisible || visibilityGeneration != _visibilityGeneration) return;
                    TxtNetwork.Text = connected
                        ? $"{LanguageService.T("Tray_Connected")}{(latency.HasValue ? $" ({latency} ms)" : "")}"
                        : LanguageService.T("Tray_Disconnected");
                }
                catch (OperationCanceledException) when (_closed) { }
                catch (Exception ex) { CrashLogService.Write("Widget network check", ex); }
                finally { _networkCheckInFlight = false; }
            }

        }

        // ΝΕΟ - ρητό αίτημα χρήστη: "κάνε πάλι ως widget το FPS/in-game overlay που θα επεκτείνει το
        // Widget Επιφάνειας Εργασίας". Εντοπίζει fullscreen παιχνίδι (ίδιο heuristic με το
        // AutoGamingModeService, βλ. GameOverlayService.GetForegroundFullscreenProcess) - όταν
        // εντοπιστεί, εμφανίζει GPU%/FPS και ξεκινά/σταματά τη μέτρηση DXGI Present events για το
        // συγκεκριμένο PID (ξεκινά ξανά μόνο όταν αλλάξει το PID, όχι σε κάθε tick).
        private void RefreshGameOverlay()
        {
            var game = GameOverlayService.GetForegroundFullscreenProcess();
            if (game == null)
            {
                ReleaseOverlay();
                RowGpu.Visibility = Visibility.Collapsed;
                RowGpuVoltage.Visibility = Visibility.Collapsed;
                RowFps.Visibility = Visibility.Collapsed;
                TxtGameName.Visibility = Visibility.Collapsed;
                return;
            }

            RowGpu.Visibility = Visibility.Visible;
            RowGpuVoltage.Visibility = Visibility.Visible;
            RowFps.Visibility = Visibility.Visible;
            TxtGameName.Visibility = Visibility.Visible;
            TxtGameName.Text = $"{LanguageService.T("Widget_MonitoringPrefix")}{game.Value.Name}";

            if (_currentGamePid != game.Value.Pid)
            {
                ++_overlayGeneration;
                TxtGpu.Text = TxtGpuVoltage.Text = "--";
                ClearPresentHistory();
            }
            _gpuSubscription ??= SharedTelemetryService.SubscribeGpu();
            _sensorSubscription ??= SensorService.Subscribe();
            _ = RefreshGpuAsync();
            RefreshGpuVoltageAsync();

            if (_currentGamePid != game.Value.Pid || (!GameOverlayService.IsRunning && Environment.TickCount64 - _lastOverlayAttempt >= 30000))
            {
                _currentGamePid = game.Value.Pid;
                _lastOverlayAttempt = Environment.TickCount64;
                GameOverlayService.RequestTarget(game.Value.Pid);
            }
            var observation = GameOverlayService.SamplePresent(game.Value.Pid);
            var fps = observation?.Rate;
            TxtFps.Text = fps?.ToString() ?? "--";
            RenderPresentTiming(observation);
            TrendPresentRate.Push(fps);
            TxtPresentScale.Text = $"0–{TrendPresentRate.ScaleMaximum:0}/s";
        }

        // ΝΕΟ - ρητό αίτημα χρήστη: "πρόσθεσε και το voltage της GPU" - SensorService.GetGpuVoltageVolts
        // κάνει Update() σε LibreHardwareMonitorLib hardware objects, ίδιο σκεπτικό "όχι στο UI thread"
        // με το HomeView's RefreshGpuTemperatureAsync (βλ. HomeView.xaml.cs) - Task.Run εδώ ομοίως.
        // _voltageQueryInFlight αποτρέπει επικαλυπτόμενα queries αν ο tick (1.5s) είναι πιο γρήγορος από
        // την επιστροφή του προηγούμενου query.
        private void RenderPresentTiming(GamePresentWindow.Observation? observation)
        {
            static string Format(double? value) => value.HasValue ? $"{value.Value:N1} ms" : "—";
            TxtPresentP50.Text = Format(observation?.P50);
            TxtPresentP95.Text = Format(observation?.P95);
            TxtPresentMax.Text = Format(observation?.Maximum);
            TxtPresentIntervals.Text = observation is { Intervals: > 0 }
                ? string.Format(LanguageService.T("GamePresent_Intervals"), observation.Intervals) : LanguageService.T("Opt_Unknown");
        }

        private async void RefreshGpuVoltageAsync()
        {
            if (_closed || _voltageQueryInFlight || (_lastVoltageCheck != 0 && Environment.TickCount64 - _lastVoltageCheck < 3000)) return;
            _lastVoltageCheck = Environment.TickCount64;
            _voltageQueryInFlight = true;
            int generation = _overlayGeneration;
            try
            {
                var volts = await System.Threading.Tasks.Task.Run(SensorService.GetGpuVoltageVolts).WaitAsync(_lifetime.Token);
                if (_closed || generation != _overlayGeneration || _sensorSubscription == null || !IsVisible) return;
                TxtGpuVoltage.Text = volts.HasValue ? $"{volts.Value:0.000} V" : "--";
            }
            catch (OperationCanceledException) when (_closed) { }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Widget voltage query: " + ex.Message); }
            finally
            {
                _voltageQueryInFlight = false;
            }
        }

        private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => DesktopWidgetService.Stop(persistDisabled: true);

        // ΝΕΟ - θυμάται τη θέση όπου το άφησε ο χρήστης, ώστε να ξανανοίξει ΕΚΕΙ (όχι πάντα στην ίδια
        // προεπιλεγμένη γωνία) στην επόμενη εκκίνηση της εφαρμογής.
        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // An unshown window reports NaN; never poison JSON settings.
            if (double.IsFinite(Left) && double.IsFinite(Top))
            {
                AppSettingsService.Current.DesktopWidgetX = Left;
                AppSettingsService.Current.DesktopWidgetY = Top;
            }
            AppSettingsService.Save();
            _closed = true;
            _timer.Stop();
            _timer.Tick -= OnTick;
            IsVisibleChanged -= OnVisibilityChanged;
            PerformanceProfileService.Changed -= OnPerformanceChanged;
            _lifetime.Cancel();
            _lifetime.Dispose();
            ReleaseOverlay();
        }
    }
}
