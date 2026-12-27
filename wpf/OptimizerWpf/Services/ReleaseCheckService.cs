using System;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace OptimizerWpf.Services
{
    public sealed record ReleaseCheckOutcome(ReleaseFetchStatus Status, string? Tag, ReleaseVersion? Latest, string PageUrl, bool CanInstallInApp, bool ShouldNotify);

    // Ειδοποίηση νέας έκδοσης του GearWin (balloon). Ανεξάρτητη από τις βαριές σαρώσεις (winget/οδηγοί/Windows Update) ώστε να μη
    // καθυστερεί λεπτά: πρώτος έλεγχος ~30 s μετά την εκκίνηση και μετά κάθε 24 ώρες. Ένα GET στο GitHub API με ETag (το 304 δεν μετράει στο όριο),
    // timeout 8 s, σιωπηλή αποτυχία. ΜΙΑ ειδοποίηση ανά έκδοση (OncePerVersionStore). Δεν ειδοποιεί όταν ο χρήστης παίζει/παρουσιάζει σε πλήρη οθόνη
    // (θα ξαναδοκιμάσει σε 30 λεπτά). Η εγκατάσταση παραμένει στο SelfUpdateService (υποχρεωτικό SHA-256, ρητή επιβεβαίωση)·
    // αν το release δεν έχει εγκαταστάσιμο asset με digest, το κλικ ανοίγει μόνο τη σελίδα του release.
    public static class ReleaseCheckService
    {
        private const string KeyEtag = "gearwin.etag", KeyTag = "gearwin.latest", KeyPage = "gearwin.page", KeyCan = "gearwin.cani", KeyBalloon = "gearwin.balloon";
        public static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(30);
        public static readonly TimeSpan Interval = TimeSpan.FromHours(24);
        public static readonly TimeSpan BusyRetry = TimeSpan.FromMinutes(30);

        private static DispatcherTimer? _timer;
        internal static bool IsRunning => _timer != null;
        private static bool _inFlight;
        private static CancellationTokenSource? _requestLifetime;

        // Καθαρός κανόνας: ειδοποίηση μόνο αν η νέα έκδοση είναι μεγαλύτερη από την τρέχουσα ΚΑΙ μεγαλύτερη από αυτήν για την οποία ειδοποιήθηκε ο χρήστης.
        public static bool ShouldNotify(ReleaseVersion current, ReleaseVersion latest, string? notifiedVersion, string? skippedVersion = null)
        {
            if (!(latest > current)) return false;
            var skipped = ReleaseVersion.ParseOrNull(skippedVersion);
            if (skipped != null && latest <= skipped) return false;   // «Παράλειψη έκδοσης»
            var seen = ReleaseVersion.ParseOrNull(notifiedVersion);
            return seen == null || latest > seen;
        }

        public static async Task<ReleaseCheckOutcome> CheckAsync(OncePerVersionStore store, ReleaseVersion current, HttpMessageHandler? handler = null, CancellationToken ct = default)
        {
            var cached = store.Snapshot();
            cached.TryGetValue(KeyEtag, out var etag);
            cached.TryGetValue(KeyTag, out var cachedTag);
            if (ReleaseVersion.ParseOrNull(cachedTag) is not { IsPrerelease: false } ||
                !cached.ContainsKey(KeyPage) ||
                !cached.TryGetValue(KeyCan, out var cachedInstallability) ||
                cachedInstallability is not ("0" or "1")) etag = null;
            if (!System.Net.Http.Headers.EntityTagHeaderValue.TryParse(etag, out var parsedEtag) || parsedEtag.Tag == "*") etag = null;
            var res = await GitHubReleaseClient.GetLatestAsync(SelfUpdateService.Owner, SelfUpdateService.Repo, etag, handler, ct: ct);
            ct.ThrowIfCancellationRequested();
            string? tag; string page; bool can;
            switch (res.Status)
            {
                case ReleaseFetchStatus.Ok when res.Release != null:
                    tag = res.Release.Tag;
                    page = res.Release.PageUrl;
                    var info = SelfUpdateService.SelectRelease(res.Release);
                    can = info?.Sha256 != null;   // χωρίς digest το SelfUpdateService δεν θα εγκαταστήσει τίποτα
                    if (!store.TrySetRawBatchIf(now => CacheMatchesRequest(cached, now),
                        (KeyEtag, res.ETag), (KeyTag, tag), (KeyPage, page), (KeyCan, can ? "1" : "0")))
                        return new ReleaseCheckOutcome(ReleaseFetchStatus.Failed, null, null, "", false, false);
                    break;
                case ReleaseFetchStatus.NotModified:
                    if (etag == null || cachedTag == null || !CacheMatchesRequest(cached, store.Snapshot()))
                        return new ReleaseCheckOutcome(ReleaseFetchStatus.Failed, null, null, "", false, false);
                    tag = cachedTag;
                    cached.TryGetValue(KeyPage, out var cachedPage);
                    page = GitHubReleaseClient.ExactReleasePage(SelfUpdateService.Owner, SelfUpdateService.Repo, tag, cachedPage);
                    can = SelfUpdateService.TryParseTag(tag, out _) && cached.TryGetValue(KeyCan, out var cachedCan) && cachedCan == "1";
                    break;
                case ReleaseFetchStatus.NoStableRelease:
                    // Only an actual no-release response can invalidate old
                    // conditional metadata. Keep unrelated user notification
                    // and skip preferences, and never overwrite a newer check.
                    if (!store.TrySetRawBatchIf(now => CacheMatchesRequest(cached, now),
                        (KeyEtag, null), (KeyTag, null), (KeyPage, null), (KeyCan, null)))
                        return new ReleaseCheckOutcome(ReleaseFetchStatus.Failed, null, null, "", false, false);
                    return new ReleaseCheckOutcome(res.Status, null, null, "", false, false);
                default:
                    return new ReleaseCheckOutcome(res.Status, null, null, "", false, false);
            }
            var latest = ReleaseVersion.ParseOrNull(tag);
            if (latest == null) return new ReleaseCheckOutcome(res.Status, tag, null, page, can, false);
            var notificationState = store.Snapshot();
            // The final notification decision must refer to the metadata
            // that actually remains current after the response was admitted.
            if (!notificationState.TryGetValue(KeyTag, out var finalTag) ||
                !string.Equals(finalTag, tag, StringComparison.Ordinal) ||
                !notificationState.TryGetValue(KeyCan, out var finalCan) ||
                finalCan != (can ? "1" : "0") ||
                !notificationState.TryGetValue(KeyPage, out var finalPage) ||
                GitHubReleaseClient.ExactReleasePage(SelfUpdateService.Owner, SelfUpdateService.Repo, tag!, finalPage) != page)
                return new ReleaseCheckOutcome(ReleaseFetchStatus.Failed, null, null, "", false, false);
            notificationState.TryGetValue(KeyBalloon, out var notified);
            notificationState.TryGetValue(Views.UpdateAnnounceWindow.SkippedKey, out var skipped);
            return new ReleaseCheckOutcome(res.Status, tag, latest, page, can, ShouldNotify(current, latest, notified, skipped));
        }

        internal static bool CacheMatchesRequest(System.Collections.Generic.Dictionary<string, string> requested,
            System.Collections.Generic.Dictionary<string, string> current)
        {
            foreach (var key in new[] { KeyEtag, KeyTag, KeyPage, KeyCan })
            {
                requested.TryGetValue(key, out var before);
                current.TryGetValue(key, out var after);
                if (!string.Equals(before, after, StringComparison.Ordinal)) return false;
            }
            return true;
        }

        public static void Start()
        {
            if (_timer != null || !AppSettingsService.Current.SelfUpdateCheckEnabled) return;
            _timer = new DispatcherTimer { Interval = FirstDelay };
            _timer.Tick += OnTick;
            _timer.Start();
        }

        private static int _generation;
        private static async void OnTick(object? sender, EventArgs e) => await TickAsync();

        public static void Stop()
        {
            _generation++;
            _requestLifetime?.Cancel();
            if (_timer != null) { _timer.Stop(); _timer.Tick -= OnTick; _timer = null; }
        }

        private static async Task TickAsync()
        {
            if (_timer == null || _inFlight) return;
            _timer.Stop();
            _inFlight = true;
            var generation = _generation;
            using var request = new CancellationTokenSource();
            _requestLifetime = request;
            var next = Interval;
            try
            {
                if (!AppSettingsService.Current.SelfUpdateCheckEnabled) return;
                var store = new OncePerVersionStore(OncePerVersionStore.DefaultPath());
                var outcome = await CheckAsync(store, SelfUpdateService.CurrentReleaseVersion, ct: request.Token);
                if (generation != _generation || !AppSettingsService.Current.SelfUpdateCheckEnabled || !outcome.ShouldNotify || outcome.Latest == null) return;
                if (UserIsBusy()) { next = BusyRetry; return; }
                var title = LanguageService.T("SelfUpdate_NotifyTitle");
                var body = string.Format(LanguageService.T("SelfUpdate_NotifyBodyPage"), outcome.Latest);
                next = BusyRetry; // refused or failed admission does not consume this release
                if (TryPresentRelease(store, outcome.Latest, AppSettingsService.Current.UseWindowsReleaseBalloon,
                    title, body, () => Views.UpdateAnnounceWindow.TryShowFor(outcome, store),
                    () => TrayIconService.TryShowNotificationBalloon(title, body,
                        outcome.CanInstallInApp ? TrayIconService.OpenSettings : () => OpenReleasePage(outcome.PageUrl))))
                    next = Interval;
            }
            catch { /* ο έλεγχος νέας έκδοσης δεν πρέπει ποτέ να ρίξει την εφαρμογή */ }
            finally
            {
                if (ReferenceEquals(_requestLifetime, request)) _requestLifetime = null;
                _inFlight = false;
                if (_timer != null && AppSettingsService.Current.SelfUpdateCheckEnabled)
                {
                    // A disable/enable during a request creates a fresh timer.
                    // Never let the old request impose its 24-hour delay on it.
                    _timer.Interval = generation == _generation ? next : FirstDelay;
                    _timer.Start();
                }
            }
        }

#if OPSIS_WPF_CANDIDATE
        private static readonly Opsis.UI.Wpf.NotificationRouter ReleaseNotifications = new();
#endif
        // Preserve the existing persistent version identity across both channels.
        // The unpromoted source candidate also uses shared OPSIS.UI admission.
        internal static bool TryPresentRelease(OncePerVersionStore store, ReleaseVersion version, bool native,
            string title, string body, Func<bool> custom, Func<bool> windows)
        {
            var seen = ReleaseVersion.ParseOrNull(store.Get(KeyBalloon));
            var skipped = ReleaseVersion.ParseOrNull(store.Get(Views.UpdateAnnounceWindow.SkippedKey));
            if ((seen != null && seen >= version) || (skipped != null && skipped >= version)) return true;
#if OPSIS_WPF_CANDIDATE
            var result = ReleaseNotifications.Present(new Opsis.UI.Wpf.NotificationMessage(
                "gearwin.release:" + version, title, body),
                native ? Opsis.UI.Wpf.NotificationChannel.WindowsBalloon : Opsis.UI.Wpf.NotificationChannel.Custom,
                _ => custom(), _ => windows());
            bool accepted = result is Opsis.UI.Wpf.NotificationResult.Accepted or Opsis.UI.Wpf.NotificationResult.Duplicate;
#else
            bool accepted = native ? windows() : custom();
#endif
            if (accepted) store.MarkSeen(KeyBalloon, version);
            return accepted;
        }

        public static void OpenReleasePage(string url)
        {
            if (!SuiteCatalogService.IsAllowedUrl(url)) return;
            ShellLauncher.Open(url);
        }

        // Πλήρης οθόνη / παιχνίδι D3D / παρουσίαση / κλειδωμένη οθόνη -> όχι ειδοποίηση τώρα.
        public static bool UserIsBusy()
        {
            try { return SHQueryUserNotificationState(out var s) == 0 && s is 1 or 2 or 3 or 4; }
            catch { return false; }
        }

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int state);
    }
}
