using System;
using System.ComponentModel;
using System.Windows;

namespace OptimizerWpf.Services;

/// <summary>Presentation-only motion policy; no timer, task or new settings store.</summary>
public static class VisualMotion
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(VisualMotion), new FrameworkPropertyMetadata(false));

    public static bool GetEnabled(DependencyObject target) => (bool)target.GetValue(EnabledProperty);
    public static void SetEnabled(DependencyObject target, bool value) => target.SetValue(EnabledProperty, value);

    internal static bool Allows(bool systemAnimation, bool profileAnimation, bool highContrast = false) =>
        systemAnimation && profileAnimation && !highContrast;

    internal static bool IsAllowed => Allows(SystemParameters.ClientAreaAnimation, PerformanceProfileService.Current.AnimationsEnabled, SystemParameters.HighContrast);

    internal static void Attach(Application app)
    {
        void Apply()
        {
            if (app.Dispatcher.HasShutdownStarted || app.Dispatcher.HasShutdownFinished) return;
            if (!app.Dispatcher.CheckAccess()) { app.Dispatcher.BeginInvoke(new Action(Apply)); return; }
            var allowed = IsAllowed;
            app.Resources["GearWinMotionEnabled"] = allowed;
            app.Resources["GearWinPopupAnimation"] = allowed ? System.Windows.Controls.Primitives.PopupAnimation.Fade : System.Windows.Controls.Primitives.PopupAnimation.None;
        }

        void OnSystemChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SystemParameters.ClientAreaAnimation) || e.PropertyName == nameof(SystemParameters.HighContrast))
                Apply();
        }

        PerformanceProfileService.Changed += Apply;
        SystemParameters.StaticPropertyChanged += OnSystemChanged;
        app.Exit += (_, _) =>
        {
            PerformanceProfileService.Changed -= Apply;
            SystemParameters.StaticPropertyChanged -= OnSystemChanged;
        };
        Apply();
    }
}
