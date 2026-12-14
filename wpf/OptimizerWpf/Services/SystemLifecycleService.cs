using System;
using System.Windows;
using Microsoft.Win32;

namespace OptimizerWpf.Services;

// Sleep/resume and Windows session end. No timer and no polling. Resume only
// discards observations taken before sleep; it never starts or repeats an operation.
internal static class SystemLifecycleService
{
    private static readonly object Gate = new();
    private static Application? _application;

    internal static void Start(Application app)
    {
        app.Dispatcher.VerifyAccess();
        lock (Gate)
        {
            if (_application != null) return;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            try
            {
                app.SessionEnding += OnSessionEnding;
                _application = app;
            }
            catch
            {
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                throw;
            }
        }
    }

    private static void OnSessionEnding(object sender, SessionEndingCancelEventArgs e)
    {
        if (!ShouldDelaySessionEnd(GearWinCore.HasHeavyWork)) return;
        e.Cancel = true;
        var message = LanguageService.T("Tray_ExitBusy");
        StatusService.ReportKey("Tray_ExitBusy");
        TrayIconService.ShowNotificationBalloon("GearWin", message);
    }

    // Detach both event sources; repeated starts must never accumulate handlers.
    internal static void Stop()
    {
        lock (Gate)
        {
            var app = _application;
            if (app == null) return;
            app.Dispatcher.VerifyAccess();
            _application = null;
            app.SessionEnding -= OnSessionEnding;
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
