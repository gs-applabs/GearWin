using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media.Animation;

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

    // One finite transition per dedicated presentation target. The latest
    // base value is committed immediately; a retired clock cannot overwrite it.
    private sealed record TransitionToken(DependencyProperty Property);
    private static readonly DependencyProperty TransitionTokenProperty = DependencyProperty.RegisterAttached(
        "TransitionToken", typeof(TransitionToken), typeof(VisualMotion), new PropertyMetadata(null));

    internal static bool HasTransition(DependencyObject target) => target.GetValue(TransitionTokenProperty) != null;

    internal static void StopTransition(DependencyObject target, DependencyProperty property)
    {
        if (target is not IAnimatable animatable) return;
        if (target.GetValue(TransitionTokenProperty) is TransitionToken token && token.Property == property)
            target.ClearValue(TransitionTokenProperty);
        animatable.BeginAnimation(property, null);
    }

    internal static void Transition(DependencyObject target, DependencyProperty property, double from, double to,
        int milliseconds, bool animate, Action? completed = null)
    {
        if (target is not IAnimatable animatable) throw new ArgumentException("Animation target required.", nameof(target));
        if (target.GetValue(TransitionTokenProperty) is TransitionToken previous)
            StopTransition(target, previous.Property);
        StopTransition(target, property);
        target.SetCurrentValue(property, to);
        if (!animate || !IsAllowed || !double.IsFinite(from) || !double.IsFinite(to) || from == to)
        {
            completed?.Invoke();
            return;
        }
        var token = new TransitionToken(property);
        target.SetValue(TransitionTokenProperty, token);
        var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        animation.Completed += (_, _) =>
        {
            if (!ReferenceEquals(target.GetValue(TransitionTokenProperty), token)) return;
            StopTransition(target, property);
            completed?.Invoke();
        };
        animatable.BeginAnimation(property, animation);
    }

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
