using System;
using System.Windows;
using Microsoft.Win32;

namespace OptimizerWpf.Services;

// Sleep/resume and Windows session end. No timer and no polling. Resume only
// discards observations taken before sleep; it never starts or repeats an operation.
internal static class SystemLifecycleService
{
    private static readonly object Gate = new();
    private static bool _subscribed;

    internal static void Start(Application app)
    {
        lock (Gate)
        {
            if (_subscribed) return;
            _subscribed = true;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
        }
        app.SessionEnding += (_, e) =>
        {
            if (!ShouldDelaySessionEnd(GearWinCore.HasHeavyWork)) return;
            // Ask Windows to wait instead of cutting a repair, backup or driver change.
            e.Cancel = true;
            var message = LanguageService.T("Tray_ExitBusy");
            StatusService.Report(message);
            TrayIconService.ShowNotificationBalloon("GearWin", message);
        };
    }

    // SystemEvents is a static source: an unreleased handler outlives the application.
    internal static void Stop()
    {
        lock (Gate)
        {
            if (!_subscribed) return;
            _subscribed = false;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        }
    }

    internal static bool ShouldDelaySessionEnd(bool heavyWork) => heavyWork;

    private static void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) InvalidateAfterResume();
    }

    internal static void InvalidateAfterResume()
    {
        HomeDiskMetadataService.InvalidateTopology();
        MyDeviceService.ClearCache();
        HealthScoreService.Invalidate();
        SharedTelemetryService.Invalidate();
    }
}
