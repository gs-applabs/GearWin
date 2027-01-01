using System;
using System.ComponentModel;
using OptimizerWpf.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace OptimizerWpf.Views
{
    public partial class SplashWindow : Window
    {
        private readonly MainWindow _main;
        private readonly DispatcherTimer _delay = new() { Interval = TimeSpan.FromMilliseconds(1400) };
        private bool _closed, _landing;

        internal static bool CanLand(bool motion, bool visible, bool minimized, double width, double height) =>
            motion && visible && !minimized && double.IsFinite(width) && width > 0 && double.IsFinite(height) && height > 0;

        public SplashWindow(MainWindow main)
        {
            InitializeComponent();
            TxtSplashVersion.Text = App.DisplayVersion;
            _main = main;
            // 6.2.5 - η οθόνη εκκίνησης καλύπτει ΑΚΡΙΒΩΣ την περιοχή περιεχομένου του κύριου παραθύρου, είτε αυτό
            // έχει κανονικό πλαίσιο των Windows είτε είναι "χωρίς πλαίσιο": μετράμε το ριζικό στοιχείο
            // (main.Content), όχι το Window (το ActualWidth του Window περιλαμβάνει το πλαίσιο/τη γραμμή τίτλου).
            _root = main.Content as FrameworkElement ?? main;
            FitToMain();
            // Η κουρτίνα ακολουθεί το παράθυρο όσο είναι ορατή (αλλαγή μεγέθους/θέσης/DPI, κανονικό ή borderless).
            main.SizeChanged += OnMainGeometryChanged;
            main.LocationChanged += OnMainGeometryChanged;
            main.StateChanged += OnMainGeometryChanged;
            main.IsVisibleChanged += OnMainVisibilityChanged;
            SystemParameters.StaticPropertyChanged += OnSystemMotionChanged;
            PerformanceProfileService.Changed += OnMotionPolicyChanged;
            _delay.Tick += Delay_Tick;
            Closed += OnClosed;
            Loaded += SplashWindow_Loaded;
        }

        private readonly FrameworkElement _root = null!;

        private void OnMainGeometryChanged(object? sender, EventArgs e)
        {
            if (_closed) return;
            // Do not continue landing toward stale screen coordinates after a move/resize.
            if (_landing || !CanLand(VisualMotion.IsAllowed, _main.IsVisible,
                _main.WindowState == WindowState.Minimized, _root.ActualWidth, _root.ActualHeight))
            { Finish(); return; }
            FitToMain();
            if (IsLoaded) CenterGear();
        }

        private void OnMainVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) =>
            OnMainGeometryChanged(sender, EventArgs.Empty);

        private void OnSystemMotionChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SystemParameters.ClientAreaAnimation) ||
                e.PropertyName == nameof(SystemParameters.HighContrast)) OnMotionPolicyChanged();
        }

        private void OnMotionPolicyChanged()
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(OnMotionPolicyChanged)); return; }
            if (!VisualMotion.IsAllowed) Finish();
        }

        private void Finish()
        {
            if (_closed) return;
            Close();
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            _closed = true;
            _delay.Stop();
            _delay.Tick -= Delay_Tick;
            _main.SizeChanged -= OnMainGeometryChanged;
            _main.LocationChanged -= OnMainGeometryChanged;
            _main.StateChanged -= OnMainGeometryChanged;
            _main.IsVisibleChanged -= OnMainVisibilityChanged;
            SystemParameters.StaticPropertyChanged -= OnSystemMotionChanged;
            PerformanceProfileService.Changed -= OnMotionPolicyChanged;
            TitleBlock.BeginAnimation(OpacityProperty, null);
            SplashGearBorder.BeginAnimation(Canvas.LeftProperty, null);
            SplashGearBorder.BeginAnimation(Canvas.TopProperty, null);
            GearScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            GearScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            SplashBackground.Pause();
        }

        private void CenterGear()
        {
            Canvas.SetLeft(SplashGearBorder, (Width - SplashGearBorder.Width) / 2);
            Canvas.SetTop(SplashGearBorder, Math.Max(0, (Height - SplashGearBorder.Height) / 2 - 70));
        }

        private void Delay_Tick(object? sender, EventArgs e)
        {
            _delay.Stop();
            if (!_closed) AnimateIntoMainWindow();
        }

        // Τοποθετεί/μεγεθύνει την κουρτίνα ακριβώς πάνω στην περιοχή περιεχομένου του κύριου παραθύρου.
        private void FitToMain()
        {
            var origin = _root.PointToScreen(new Point(0, 0));
            var toDip = PresentationSource.FromVisual(_main)?.CompositionTarget?.TransformFromDevice;
            if (toDip != null) origin = toDip.Value.Transform(origin);
            Left = origin.X;
            Top = origin.Y;
            Width = _root.ActualWidth > 0 ? _root.ActualWidth : _main.ActualWidth;
            Height = _root.ActualHeight > 0 ? _root.ActualHeight : _main.ActualHeight;
        }

        private void SplashWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (!CanLand(VisualMotion.IsAllowed, _main.IsVisible, _main.WindowState == WindowState.Minimized,
                _root.ActualWidth, _root.ActualHeight)) { Finish(); return; }
            ThemeManager.AttachBackground(SplashBackground);
            CenterGear();
            _delay.Start();
        }

        // Το γρανάζι "προσγειώνεται" στη ΘΕΣΗ και το ΜΕΓΕΘΟΣ του πραγματικού γραναζιού του κύριου
        // παραθύρου (TitleGearBorder) - η μετάφραση (Canvas.Left/Top) χρησιμοποιεί ΠΑΝΤΑ το αρχικό,
        // αναλλοίωτο ActualWidth/Height του SplashGearBorder ώστε το ΚΕΝΤΡΟ του να παραμένει συνεπές
        // ενώ το ScaleTransform (γύρω από το ίδιο κέντρο, RenderTransformOrigin 0.5,0.5) το σμικρύνει
        // οπτικά - οι δύο κινήσεις δεν παρεμβαίνουν η μία στην άλλη.
        private void AnimateIntoMainWindow()
        {
            if (_closed || _landing) return;
            var target = _main.TitleGearBorder;
            if (!CanLand(VisualMotion.IsAllowed, target.IsVisible && _main.IsVisible,
                _main.WindowState == WindowState.Minimized, target.ActualWidth, target.ActualHeight) ||
                PresentationSource.FromVisual(target) == null)
            { Finish(); return; }
            _landing = true;
            var targetScreen = _main.TitleGearBorder.PointToScreen(
                new Point(_main.TitleGearBorder.ActualWidth / 2, _main.TitleGearBorder.ActualHeight / 2));
            var fromDevice = PresentationSource.FromVisual(_main)?.CompositionTarget?.TransformFromDevice;
            if (fromDevice != null) targetScreen = fromDevice.Value.Transform(targetScreen);
            var targetLocal = new Point(targetScreen.X - Left, targetScreen.Y - Top);
            var targetScale = _main.TitleGearBorder.ActualWidth / SplashGearBorder.Width;

            var duration = new Duration(TimeSpan.FromMilliseconds(650));
            var ease = new QuadraticEase { EasingMode = EasingMode.EaseInOut };

            TitleBlock.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, new Duration(TimeSpan.FromMilliseconds(350))));

            var moveX = new DoubleAnimation(Canvas.GetLeft(SplashGearBorder), targetLocal.X - SplashGearBorder.Width / 2, duration) { EasingFunction = ease };
            var moveY = new DoubleAnimation(Canvas.GetTop(SplashGearBorder), targetLocal.Y - SplashGearBorder.Height / 2, duration) { EasingFunction = ease };
            var scale = new DoubleAnimation(1, targetScale, duration) { EasingFunction = ease };
            scale.Completed += (_, _) => Finish();

            SplashGearBorder.BeginAnimation(Canvas.LeftProperty, moveX);
            SplashGearBorder.BeginAnimation(Canvas.TopProperty, moveY);
            GearScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
            GearScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, targetScale, duration) { EasingFunction = ease });
        }
    }
}
