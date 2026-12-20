using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace OptimizerWpf.Views
{
    public partial class AppUpdateScanButton : UserControl
    {
        public event RoutedEventHandler? Click;

        public AppUpdateScanButton()
        {
            InitializeComponent();
            IsEnabledChanged += (_, _) => { Root.Opacity = IsEnabled ? 1.0 : 0.82; CircularAction.Cursor = IsEnabled ? Cursors.Hand : Cursors.Arrow; };
            Unloaded += (_, _) => StopMotion();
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

        // captionKey: κλειδί μετάφρασης για το κείμενο κάτω από το εικονίδιο κατά τη λειτουργία (π.χ.
        // "Opt_InstallingCaps" στην εγκατάσταση αντί του προεπιλεγμένου "Opt_ScanCaps" στη σάρωση) -
        // μικρότερο FontSize για λέξεις μεγαλύτερες από "ΣΑΡΩΣΗ"/"SCAN" ώστε να μη ξεχειλίζουν τον κύκλο.
        // 6.9.3: κουμπί «Ενημέρωση» (βέλος προς τα κάτω + παύλα) - εμφανίζεται όταν υπάρχουν αποτελέσματα· η σάρωση έχει το δικό της κουμπί με γρανάζι
        public bool IdleInstallMode { get; set; }

        public void SetScanning(bool scanning, string? captionKey = null)
        {
            if (IdleInstallMode && !scanning) captionKey = "Opt_UpdateCaps";
            ProgressArc.Visibility = scanning ? Visibility.Visible : Visibility.Collapsed;
            IconGroup.Opacity = scanning ? 1.0 : 0.55;
            // captionKey != null <=> εγκατάσταση (βλ. OptimizationView.SetBusy): βέλος προς τα ΚΑΤΩ + γραμμή αντί για βέλος αναβάθμισης.
            var installing = (scanning || IdleInstallMode) && captionKey != null;
            ScanArrow.Visibility = installing ? Visibility.Collapsed : Visibility.Visible;
            InstallIcon.Visibility = installing ? Visibility.Visible : Visibility.Collapsed;
            if (captionKey != null)
            {
                TxtCaption.Text = Services.LanguageService.T(captionKey);
                TxtCaption.FontSize = 13;
            }
            else
            {
                TxtCaption.Text = Services.LanguageService.T("Opt_ScanCaps");
                TxtCaption.FontSize = 17;
            }
            System.Windows.Automation.AutomationProperties.SetName(CircularAction, TxtCaption.Text);
            CircularAction.ToolTip = TxtCaption.Text;
            if (scanning && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
            {
                var arcAnim = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(1.4))) { RepeatBehavior = RepeatBehavior.Forever };
                ArcRotate.BeginAnimation(RotateTransform.AngleProperty, arcAnim);
                var bobAnim = new DoubleAnimation { From = 0, To = -8, Duration = TimeSpan.FromSeconds(0.55), AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut } };
                IconBob.BeginAnimation(TranslateTransform.YProperty, bobAnim);
                if (installing)
                {
                    // Το βέλος "πέφτει" προς τη γραμμή και επανέρχεται - λήψη/εγκατάσταση σε εξέλιξη.
                    var dropAnim = new DoubleAnimation { From = -3, To = 7, Duration = TimeSpan.FromSeconds(0.6), AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut } };
                    InstallBob.BeginAnimation(TranslateTransform.YProperty, dropAnim);
                    IconBob.BeginAnimation(TranslateTransform.YProperty, null); // η ομάδα εικονιδίων μένει σταθερή, κινείται μόνο το βέλος
                }
            }
            else
            {
                StopMotion();
            }
        }
        private void StopMotion()
        {
            ArcRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            IconBob.BeginAnimation(TranslateTransform.YProperty, null);
            InstallBob.BeginAnimation(TranslateTransform.YProperty, null);
        }
    }
}
