#if OPSIS_NOTIFICATION_CANDIDATE
using Opsis.UI;

namespace OptimizerWpf.Services;

// Application adapter, not another renderer or timer. The common library
// owns the window and dispatch; GearWin owns trusted actions and preferences.
internal sealed class SharedNotificationSession : IDisposable
{
    private readonly NotificationRouter router = new();
    private readonly CustomBalloonPresenter custom = new();

    internal SharedNotificationSession()
    {
        ApplyTheme();
        ApplyLanguage();
        ThemeManager.Changed += ApplyTheme;
        LanguageService.Changed += ApplyLanguage;
    }

    private static System.Drawing.Color Convert(System.Windows.Media.Color c) =>
        System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);

    private static void ApplyTheme()
    {
        var t = ThemeManager.CurrentTheme;
        OpsisTheme.Use(new OpsisPalette(ThemeManager.IsDarkMode, Convert(t.MainBg), Convert(t.CardBg),
            Convert(t.CardBorder), Convert(t.Text), Convert(t.SubText), Convert(t.Accent)));
    }

    private static void ApplyLanguage() => OpsisStrings.Language = LanguageService.Current;

    internal bool PresentRelease(ReleaseCheckOutcome outcome, OncePerVersionStore store,
        System.Drawing.Icon icon, Func<NotificationMessage, Action, bool> native)
    {
        if (outcome.Latest is null) return false;
        var latest = outcome.Latest;
        var title = LanguageService.T("SelfUpdate_NotifyTitle");
        var message = new NotificationMessage("gearwin.release:" + latest, title,
            string.Format(LanguageService.T("SelfUpdate_NotifyBodyPage"), latest));
        Action open = outcome.CanInstallInApp ? TrayIconService.OpenSettings :
            () => ReleaseCheckService.OpenReleasePage(outcome.PageUrl);
        var actions = new NotificationAction[]
        {
            new(LanguageService.T("Update_Install"), open, true),
            new(LanguageService.T("Update_Later"), () => { }),
            new(LanguageService.T("Update_Skip"), () => store.MarkSeen(Views.UpdateAnnounceWindow.SkippedKey, latest)),
            new(LanguageService.T("Update_WhatsNew"), () => ReleaseCheckService.OpenReleasePage(outcome.PageUrl))
                { CloseOnInvoke = false }
        };
        var channel = AppSettingsService.Current.SelfUpdateUseWindowsNotification
            ? NotificationChannel.WindowsBalloon : NotificationChannel.Custom;
        return router.Present(message, channel,
            m => custom.TryShow(m, "GearWin", icon, actions),
            m => native(m, open)) is NotificationResult.Accepted or NotificationResult.Duplicate;
    }

    public void Dispose()
    {
        ThemeManager.Changed -= ApplyTheme;
        LanguageService.Changed -= ApplyLanguage;
        custom.Dispose();
    }
}
#endif
