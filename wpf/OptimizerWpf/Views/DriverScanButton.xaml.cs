using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace OptimizerWpf.Views
{
    public partial class DriverScanButton : UserControl
    {
        public event RoutedEventHandler? Click;

        public DriverScanButton()
        {
            InitializeComponent();
            IsEnabledChanged += (_, _) => { Root.Opacity = IsEnabled ? 1.0 : 0.82; CircularAction.Cursor = IsEnabled ? Cursors.Hand : Cursors.Arrow; };
            Unloaded += (_, _) => StopMotion();
            Gear.Loaded += (_, _) => Gear.StopSpin();
        }

        // Retain the public API, backed by WPF's real enabled state.
        public new bool IsEnabled
        {
            get => base.IsEnabled;
            set { base.IsEnabled = value; }
        }

        private void CircularAction_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (IsEnabled) Click?.Invoke(this, new RoutedEventArgs());
        }

        public void SetScanning(bool scanning, bool rescan = false)
        {
            var caption = scanning ? Services.LanguageService.T("Opt_ScanInProgress") : Services.LanguageService.T(rescan ? "Opt_Rescan" : "Opt_ScanCaps");
            TxtCaption.Text = scanning ? Services.LanguageService.T("Opt_ScanCaps") : caption;
            TxtCaption.FontSize = rescan ? 13 : 17;
            System.Windows.Automation.AutomationProperties.SetName(CircularAction, caption);
            CircularAction.ToolTip = caption;
            ProgressArc.Visibility = scanning ? Visibility.Visible : Visibility.Collapsed;
            Gear.Opacity = scanning ? 1.0 : 0.55;
            if (scanning && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
            {
                Gear.StartSpin();
                var anim = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(1.4))) { RepeatBehavior = RepeatBehavior.Forever };
                ArcRotate.BeginAnimation(RotateTransform.AngleProperty, anim);
            }
            else
            {
                StopMotion();
            }
        }
        private void StopMotion()
        {
            Gear.StopSpin();
            ArcRotate.BeginAnimation(RotateTransform.AngleProperty, null);
        }
    }
}
