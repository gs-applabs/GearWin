#if OPSIS_WPF_CANDIDATE
using Opsis.UI.Wpf;

namespace OptimizerWpf.Services;

// The stable shared library owns exclusive event admission; GearWin keeps its
// already localized and branded custom WPF window, one native tray icon, and
// persistent user preferences. No extra presenter, timer or tray icon.
internal static class SharedNotificationSession
{
    private static readonly NotificationRouter Router = new();

    internal static bool PresentRelease(ReleaseCheckOutcome outcome, OncePerVersionStore store)
    {
        if (outcome.Latest is null) return false;
        var message = new NotificationMessage("gearwin.release:" + outcome.Latest,
            LanguageService.T("SelfUpdate_NotifyTitle"),
            string.Format(LanguageService.T("SelfUpdate_NotifyBodyPage"), outcome.Latest));
        var channel = AppSettingsService.Current.SelfUpdateUseWindowsNotification
            ? NotificationChannel.WindowsBalloon : NotificationChannel.Custom;
        return Router.Present(message, channel,
            _ => Views.UpdateAnnounceWindow.TryShowFor(outcome, store),
            m => TrayIconService.TryShowNotificationBalloon(m.Title, m.Body,
                outcome.CanInstallInApp ? TrayIconService.OpenSettings : () => ReleaseCheckService.OpenReleasePage(outcome.PageUrl)))
            is NotificationResult.Accepted or NotificationResult.Duplicate;
    }
}
#endif
