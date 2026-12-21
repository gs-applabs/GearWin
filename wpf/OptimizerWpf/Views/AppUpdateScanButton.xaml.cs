using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class AppUpdateScanButton : UserControl
    {
        public event RoutedEventHandler? Click;
        private bool _busy, _motionRunning, _subscribed;
        private readonly Brush _faceFill, _faceStroke, _trackStroke, _ringStroke, _wellFill, _wellStroke;
        public AppUpdateScanButton()
        {
            InitializeComponent();
            _faceFill = Face.Fill; _faceStroke = Face.Stroke; _trackStroke = Track.Stroke;
            _ringStroke = RingSegment.Stroke; _wellFill = IconWell.Fill; _wellStroke = IconWell.Stroke;
            IsEnabledChanged += (_, _) => RefreshEnabled();
            IsVisibleChanged += (_, _) => SyncMotion();
            Loaded += (_, _) =>
            {
                if (!_subscribed)
                {
                    _subscribed = true;
                    SystemParameters.StaticPropertyChanged += OnSystemChanged;
                    PerformanceProfileService.Changed += OnMotionPolicyChanged;
                }
                ApplyContrast();
                RefreshEnabled();
                SyncMotion();
            };
            Unloaded += (_, _) =>
            {
                if (_subscribed)
                {
                    _subscribed = false;
                    SystemParameters.StaticPropertyChanged -= OnSystemChanged;
                    PerformanceProfileService.Changed -= OnMotionPolicyChanged;
                }
                StopMotion();
            };
            
        }

        public new bool IsEnabled
        {
            get => base.IsEnabled;
            set => base.IsEnabled = value;
        }

        private void CircularAction_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (IsEnabled) Click?.Invoke(this, new RoutedEventArgs());
        }

        private void RefreshEnabled()
        {
            // The busy button is intentionally disabled for re-entry, but stays
            // legible. A truly unavailable idle command is visually subdued.
            Root.Opacity = IsEnabled || _busy || SystemParameters.HighContrast ? 1 : 0.65;
            CircularAction.Cursor = IsEnabled ? Cursors.Hand : Cursors.Arrow;
        }

        private void OnSystemChanged(object? sender, PropertyChangedEventArgs e) => OnMotionPolicyChanged();
        private void OnMotionPolicyChanged()
        {
            if (!Dispatcher.CheckAccess())
            {
                if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(OnMotionPolicyChanged));
                return;
            }
            if (!_subscribed) return;
            ApplyContrast();
            RefreshEnabled();
            SyncMotion();
        }

        private void ApplyContrast()
        {
            var hc = SystemParameters.HighContrast;
            Face.Fill = hc ? SystemColors.WindowBrush : _faceFill;
            Face.Stroke = hc ? SystemColors.WindowTextBrush : _faceStroke;
            Track.Stroke = hc ? SystemColors.WindowTextBrush : _trackStroke;
            RingSegment.Stroke = hc ? SystemColors.HighlightBrush : _ringStroke;
            IconWell.Fill = hc ? SystemColors.WindowBrush : _wellFill;
            IconWell.Stroke = hc ? SystemColors.WindowTextBrush : _wellStroke;
            Sheen.Visibility = hc ? Visibility.Collapsed : Visibility.Visible;
            TxtCaption.Foreground = hc ? SystemColors.WindowTextBrush : Brushes.White;
            
        }

        public bool IdleInstallMode { get; set; }
        public void SetScanning(bool scanning, string? captionKey = null)
        {
            if (IdleInstallMode && !scanning) captionKey = "Opt_UpdateCaps";
            var installing = (scanning || IdleInstallMode) && captionKey != null;
            ScanArrow.Visibility = installing ? Visibility.Collapsed : Visibility.Visible;
            InstallIcon.Visibility = installing ? Visibility.Visible : Visibility.Collapsed;
            TxtCaption.Text = LanguageService.T(captionKey ?? "Opt_ScanCaps");
            TxtCaption.FontSize = captionKey != null ? 13 : 15;
            ApplyState(scanning, TxtCaption.Text);
        }

        private void ApplyState(bool busy, string caption)
        {
            _busy = busy;
            ProgressArc.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            System.Windows.Automation.AutomationProperties.SetName(CircularAction, caption);
            CircularAction.ToolTip = caption;
            RefreshEnabled();
            SyncMotion();
        }

        private void SyncMotion()
        {
            if (!_busy || !IsLoaded || !IsVisible || !VisualMotion.IsAllowed)
            {
                StopMotion();
                return;
            }
            if (_motionRunning) return;
            _motionRunning = true;
            ArcRotate.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.8)) { RepeatBehavior = RepeatBehavior.Forever });
            // Keep the central icon still while the outer ring communicates activity.
        }

        private void StopMotion()
        {
            _motionRunning = false;
            ArcRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            ArcRotate.Angle = 0;
            IconBob.BeginAnimation(TranslateTransform.YProperty, null);
            InstallBob.BeginAnimation(TranslateTransform.YProperty, null);
        }
    }
}
