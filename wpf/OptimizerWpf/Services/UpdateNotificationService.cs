using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace OptimizerWpf.Services
{
    // ΝΕΟ - ρητό αίτημα χρήστη: "όταν υπάρχουν updates σε εφαρμογές να εμφανίζεται παράθυρο πάνω από
    // την taskbar (όπως στα windows 10/11)... το ίδιο και για τους οδηγούς, όταν είναι minimized στην
    // taskbar" - περιοδική, background σάρωση (ο χρήστης δεν χρειάζεται να ανοίξει καν την καρτέλα
    // Βελτιστοποίηση) που ενημερώνει το ήδη υπάρχον UpdatesHubService (τροφοδοτεί την Αρχική) ΚΑΙ
    // δείχνει μια πραγματική ειδοποίηση Windows μέσω TrayIconService.ShowUpdateBalloon - στα Windows
    // 10/11 το NotifyIcon.ShowBalloonTip αποδίδεται ακριβώς ως το toast της περιοχής ειδοποιήσεων,
    // ορατό πάνω από τη γραμμή εργασιών ΑΝΕΞΑΡΤΗΤΑ αν το κύριο παράθυρο είναι ελαχιστοποιημένο/
    // κρυμμένο στο tray (ίδιο μηχανισμό ήδη χρησιμοποιεί το Quick Clean's balloon tip).
    //
    // ΣΗΜΕΙΩΣΗ ΕΙΛΙΚΡΙΝΕΙΑΣ σχεδιασμού: ΔΕΝ ειδοποιεί σε ΚΑΘΕ περιοδικό έλεγχο - μόνο όταν ο αριθμός
    // διαθέσιμων ενημερώσεων άλλαξε από την τελευταία φορά που πράγματι ειδοποιήθηκε ο χρήστης
    // (AppSettingsService.LastNotified*), ώστε να μην ξαναδείχνει το ΙΔΙΟ μήνυμα σε κάθε τικ του timer.
    public enum UpdateCheckOutcome { Completed, Incomplete, Cancelled }

    public static class UpdateNotificationService
    {
        private static DispatcherTimer? _timer;
        internal static bool IsRunning => _timer != null;
        private static bool _checkInFlight;
        private static long _lastAttempt;
        private static bool _retryIncomplete;
        private static bool _appsRetry, _driversRetry, _windowsRetry;
        private static bool _driverPolicyBlocked;
        private static bool _activeAutomaticRetryOnly;
        private static int _generation;
        private static System.Threading.CancellationTokenSource? _startupWait;
        private static bool _stopped;
        private static readonly object ScanGate = new();
        private static Task<UpdateCheckOutcome>? _activeScan;
        private static System.Threading.CancellationTokenSource? _automaticScanCancellation;
        private static readonly object LogGate = new();

        // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη, επαναλαμβανόμενο: "δεν βλέπω αυτόματο έλεγχο ενημερώσεων/
        // balloon tip") - μέχρι τώρα ΟΛΗ αυτή η ροή ήταν 100% αόρατη εκτός αν άλλαζε ο αριθμός
        // ενημερώσεων (ΚΑΙ εμφανιζόταν πραγματικά το Windows toast - που μπορεί να καταπνιγεί σιωπηλά
        // από Focus Assist/ανά-εφαρμογή ρυθμίσεις ειδοποιήσεων, εκτός ελέγχου της εφαρμογής). Κάθε
        // βήμα γράφεται εδώ ΜΕ timestamp - επιτρέπει να επιβεβαιωθεί τι ΠΡΑΓΜΑΤΙΚΑ συνέβη (έτρεξε/
        // απέτυχε/βρήκε Χ) χωρίς να χρειάζεται ζωντανή παρατήρηση της οθόνης.
        private static readonly string LogPath = Path.Combine(OncePerVersionStore.AppDataDir(), "update-check.log");

        private static void Log(string message)
        {
            try
            {
                lock (LogGate)
                {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                // Όριο μεγέθους: το αρχείο διαγνωστικών δεν πρέπει να μεγαλώνει επ' αόριστον (έλεγχος ανά ώρα, μήνες χρήσης).
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 256 * 1024)
                    File.Move(LogPath, LogPath + ".previous", overwrite: true);
                File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
                }
            }
            catch { /* η ίδια η καταγραφή δεν πρέπει ποτέ να ρίξει τον έλεγχο ενημερώσεων */ }
        }

        public static void Start()
        {
            if (_timer != null || !FeatureDemand.From(AppSettingsService.Current).UpdateTimer) return;
            _stopped = false;
            _generation++;
            // Ο ίδιος ο timer τρέχει συχνά (κάθε 2 λεπτά) αλλά το RunCheckIfDueAsync παρακάτω κάνει
            // πραγματική σάρωση μόνο όταν έχει περάσει το πραγματικό διάστημα (UpdateCheckIntervalHours,
            // προεπιλογή 6 ώρες) - φθηνός έλεγχος ρολογιού συχνά, ακριβή σάρωση winget/οδηγών σπάνια.
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
            _timer.Tick += OnTick;
            _timer.Start();
        }

        // 6.1.0 - ΑΥΤΟΜΑΤΟΣ έλεγχος ενημερώσεων σε ΚΑΘΕ εκκίνηση της εφαρμογής (tray ή κανονική), με
        // ειδοποίηση. Στην αυτόματη εκκίνηση με τα Windows το δίκτυο δεν είναι πάντα έτοιμο και ο
        // προηγούμενος άμεσος έλεγχος απέτυχε σιωπηλά (και μετά το διάστημα των 6 ωρών δεν ξαναδοκίμαζε) -
        // τώρα περιμένουμε σύνδεση (έως ~3 λεπτά) και ο έλεγχος γίνεται μία φορά με announce.
        public static async Task StartupCheckAsync()
        {
            if (_stopped || _checkInFlight || !AppSettingsService.Current.UpdateNotificationsEnabled) return;
            Log("StartupCheckAsync: starting, waiting 8s then for network (up to 3 min)");
            _checkInFlight = true;
            var generation = _generation;
            using var wait = new System.Threading.CancellationTokenSource();
            _startupWait = wait;
            // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "όταν γίνεται η διαδικασία θα φαίνεται στη γραμμή
            // κατάστασης, που δεν βλέπω κάτι") - μέχρι τώρα ΟΛΟ αυτό το 8s+έως 3' στάδιο αναμονής ΚΑΙ
            // η ίδια η σάρωση ήταν αόρατα στη γραμμή κατάστασης (μόνο το χειροκίνητο "Έλεγχος Τώρα" το
            // έκανε). SetBusy εδώ, SetIdle σε finally - ΠΑΝΤΑ καθαρίζει ακόμα κι αν πεταχτεί εξαίρεση.
            using var busy = StatusService.BeginKeyScope("UpdateNotify_AutoChecking", background: true);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(8), wait.Token);
                var waited = 0;
                while (!_stopped && generation == _generation && waited < 18 &&
                    !await Task.Run(System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable, wait.Token))
                {
                    await Task.Delay(TimeSpan.FromSeconds(10), wait.Token);
                    waited++;
                }
                if (_stopped || generation != _generation || !AppSettingsService.Current.UpdateNotificationsEnabled) return;
                var networkAvailable = await Task.Run(System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable, wait.Token);
                if (_stopped || generation != _generation || wait.IsCancellationRequested || !AppSettingsService.Current.UpdateNotificationsEnabled) return;
                Log($"StartupCheckAsync: network available={networkAvailable} after {waited * 10}s wait - running check");
                if (!networkAvailable)
                {
                    _appsRetry = _driversRetry = _windowsRetry = _retryIncomplete = true;
                    _lastAttempt = Environment.TickCount64;
                    return;
                }
                await RunCheckAsync(announce: true, background: true);
            }
            catch (OperationCanceledException) when (wait.IsCancellationRequested) { }
            catch (Exception ex) { Log($"StartupCheckAsync: unexpected exception - {ex}"); }
            finally
            {
                if (ReferenceEquals(_startupWait, wait)) _startupWait = null;
                _checkInFlight = false;
                if (wait.IsCancellationRequested && generation != _generation && IsRunning && !_stopped && AppSettingsService.Current.UpdateNotificationsEnabled)
                    _ = StartupCheckAsync();
            }
        }

        internal static void InvalidateAutomaticScan()
        {
            _generation++;
            _startupWait?.Cancel();
            lock (ScanGate) _automaticScanCancellation?.Cancel();
        }

        private static async void OnTick(object? sender, EventArgs e) => await RunCheckIfDueAsync();

        public static void Stop()
        {
            _stopped = true;
            InvalidateAutomaticScan();
            InvalidateLowDiskCheck();
            if (_timer != null) { _timer.Stop(); _timer.Tick -= OnTick; _timer = null; }
        }

        private static async Task RunCheckIfDueAsync()
        {
            if (_stopped) return;
            RequestLowDiskCheck();
            if (_checkInFlight || !AppSettingsService.Current.UpdateNotificationsEnabled) return;
            var last = AppSettingsService.Current.LastUpdateCheckAt;
            var intervalHours = Math.Max(1, AppSettingsService.Current.UpdateCheckIntervalHours);
            if (!IsCheckDue(DateTime.Now, last, intervalHours, _retryIncomplete, Environment.TickCount64, _lastAttempt)) return;

            _checkInFlight = true;
            Log("RunCheckIfDueAsync: interval elapsed, running periodic check");
            using var busy = StatusService.BeginKeyScope("UpdateNotify_AutoChecking", background: true);
            try
            {
                if (!await Task.Run(System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable))
                {
                    _retryIncomplete = true;
                    _lastAttempt = Environment.TickCount64;
                    return;
                }
                await RunCheckAsync(background: true);
            }
            catch (Exception ex)
            {
                _appsRetry = _driversRetry = _windowsRetry = _retryIncomplete = true;
                _lastAttempt = Environment.TickCount64;
                Log("Periodic update check failed: " + ex.GetType().Name);
                StatusService.ReportBackgroundParts(UserError.StatusParts(ex));
            }
            finally { _checkInFlight = false; }
        }

        internal static bool CanReuseProvider(int? count, DateTime? lastSuccess, DateTime now, int intervalHours) =>
            count is >= 0 && lastSuccess.HasValue && lastSuccess.Value <= now &&
            now - lastSuccess.Value < TimeSpan.FromHours(Math.Max(1, intervalHours));

        internal static bool IsCheckDue(DateTime now, DateTime? lastSuccess, int intervalHours, bool incomplete, long ticks, long lastAttempt)
        {
            if (incomplete) return lastAttempt == 0 || ticks < lastAttempt || ticks - lastAttempt >= 900000;
            return !lastSuccess.HasValue || lastSuccess.Value > now ||
                now - lastSuccess.Value >= TimeSpan.FromHours(Math.Max(1, intervalHours));
        }

        // Δημόσιο - χρησιμοποιείται ΚΑΙ από το κουμπί "Έλεγχος Τώρα" (Ρυθμίσεις Εμφάνισης), ώστε ο
        // χρήστης να μπορεί να ζητήσει άμεσο έλεγχο χωρίς να περιμένει το επόμενο περιοδικό τικ.
        public static Task<UpdateCheckOutcome> RunCheckAsync(bool announce = false, bool background = false)
        {
            // A second requester awaits the real existing scan instead of returning early.
            lock (ScanGate)
            {
                if (_activeScan is { IsCompleted: false } active)
                    return !background && _automaticScanCancellation != null
                        ? AwaitBackgroundForManualAsync(active, _generation, _automaticScanCancellation.Token, announce, _activeAutomaticRetryOnly) : active;
                return _activeScan = RunCoordinatedAsync(announce, background);
            }
        }

        private static async Task<UpdateCheckOutcome> AwaitBackgroundForManualAsync(Task<UpdateCheckOutcome> active, int generation, System.Threading.CancellationToken token, bool announce, bool retryOnly)
        {
            var outcome = await active;
            // Do not complete an explicit user request with an invalidated
            // automatic scan. Admission still goes through the shared gate.
            if (retryOnly || generation != _generation || token.IsCancellationRequested || outcome == UpdateCheckOutcome.Cancelled)
                return await RunCheckAsync(announce, background: false);
            return outcome;
        }

        private static async Task<UpdateCheckOutcome> RunCoordinatedAsync(bool announce, bool background)
        {
            if (background && (_stopped || !AppSettingsService.Current.UpdateNotificationsEnabled)) return UpdateCheckOutcome.Cancelled;
            using var cancellation = background ? new System.Threading.CancellationTokenSource() : null;
            if (background) _automaticScanCancellation = cancellation;
            _activeAutomaticRetryOnly = background && _retryIncomplete && !announce;
            try
            {
                return await RunCheckCoreAsync(announce, background ? CorePriority.Background : CorePriority.User, _generation,
                    cancellation?.Token ?? System.Threading.CancellationToken.None);
            }
            finally
            {
                lock (ScanGate)
                    if (ReferenceEquals(_automaticScanCancellation, cancellation)) { _automaticScanCancellation = null; _activeAutomaticRetryOnly = false; }
            }
        }

        private static async Task<UpdateCheckOutcome> RunCheckCoreAsync(bool announce, CorePriority priority, int generation, System.Threading.CancellationToken ct)
        {
            bool Stale() => ct.IsCancellationRequested || (priority == CorePriority.Background && (_stopped || generation != _generation || !AppSettingsService.Current.UpdateNotificationsEnabled));
            if (Stale()) return UpdateCheckOutcome.Cancelled;
            Log($"RunCheckAsync: starting (announce={announce})");
            _lastAttempt = Environment.TickCount64;
            bool retryOnly = priority == CorePriority.Background && _retryIncomplete && !announce;
            var now = DateTime.Now;
            int interval = Math.Max(1, AppSettingsService.Current.UpdateCheckIntervalHours);
            bool appsOk = retryOnly && !_appsRetry && CanReuseProvider(UpdatesHubService.AppUpdatesAvailable, UpdatesHubService.AppLastSuccess, now, interval);
            bool driversOk = retryOnly && !_driversRetry && CanReuseProvider(UpdatesHubService.DriverUpdatesAvailable, UpdatesHubService.DriverLastSuccess, now, interval);
            bool windowsOk = retryOnly && !_windowsRetry && CanReuseProvider(UpdatesHubService.WindowsUpdatesAvailable, UpdatesHubService.WindowsLastSuccess, now, interval);
            // A policy-blocked provider is not a failed query. Recheck policy on the next normal cycle, not every 15 minutes.
            if (retryOnly && _driverPolicyBlocked && DriverService.ReadWindowsDriverPolicy() == true) driversOk = true;
            DriverScanResult? combinedDrivers = null;

            // ΝΕΟ - roadmap ιδέα #3 (ρητό αίτημα χρήστη: "κάνε το 3 από τις ιδέες") - βλ.
            // Services/WindowsUpdateService.cs. Ίδιο μοτίβο best-effort/MaybeNotify με τα δύο παραπάνω.
            if (!windowsOk) try
            {
                if (Stale()) return UpdateCheckOutcome.Cancelled;
                WindowsUpdateScanResult scan;
                if (!driversOk)
                {
                    var combined = await WindowsUpdateService.ScanCombinedAsync(priority, ct);
                    scan = combined.Windows;
                    combinedDrivers = combined.Drivers;
                }
                else scan = await WindowsUpdateService.ScanCoordinatedAsync(priority, ct);
                if (Stale()) return UpdateCheckOutcome.Cancelled;
                var (success, allWinUpdates, winError) = (scan.Success, scan.Updates, scan.Error);
                // Οι προαιρετικές ενημερώσεις (π.χ. προεπισκοπήσεις) δεν ενοχλούν με ειδοποίηση - εμφανίζονται στη λίστα της καρτέλας.
                var winUpdates = allWinUpdates.Where(u => !u.IsOptional).ToList();
                Log($"RunCheckAsync: Windows Update scan success={success}, found {winUpdates.Count} update(s) (+{allWinUpdates.Count - winUpdates.Count} optional){(success ? "" : ", error: " + winError)}");
                if (success)
                {
                    windowsOk = true;
                    UpdatesHubService.ReportWindowsUpdateScan(winUpdates.Count);
                    MaybeNotify(winUpdates.Count,
                        () => AppSettingsService.Current.LastNotifiedWindowsUpdateCount,
                        v => AppSettingsService.Current.LastNotifiedWindowsUpdateCount = v,
                        LanguageService.T("UpdateNotify_WindowsTitle"),
                        string.Format(LanguageService.T("UpdateNotify_WindowsBody"), winUpdates.Count),
                        // Οι OS ενημερώσεις δεν έχουν δική τους διαχείριση μέσα στην εφαρμογή (σε
                        // αντίθεση με τις εφαρμογές/οδηγούς - καρτέλα Βελτιστοποίηση) - το κλικ πάει
                        // κατευθείαν στις πραγματικές Ρυθμίσεις Windows Update.
                        () => OptimizerWpf.Services.ShellLauncher.Open("ms-settings:windowsupdate"),
                        announce);
                }
                else UpdatesHubService.ReportWindowsUpdateScan(null);
            }
            catch (Exception ex) { windowsOk = false; if (!Stale()) UpdatesHubService.ReportWindowsUpdateScan(null); Log($"RunCheckAsync: Windows Update scan threw - {ex}"); }

            if (!appsOk) try
            {
                var evidence = await WingetService.ScanWithEvidenceAsync(ct, includeWindows: false, priority: priority);
                var appUpdates = evidence.Rows;
                if (Stale()) return UpdateCheckOutcome.Cancelled;
                Log($"RunCheckAsync: winget scan found {appUpdates.Count} app update(s)");
                appsOk = evidence.AppSourcesConfirmed;
                UpdatesHubService.ReportAppScan(appsOk ? appUpdates.Count : null);
                if (evidence.AppSourcesConfirmed) MaybeNotify(appUpdates.Count,
                    () => AppSettingsService.Current.LastNotifiedAppUpdateCount,
                    v => AppSettingsService.Current.LastNotifiedAppUpdateCount = v,
                    LanguageService.T("UpdateNotify_AppsTitle"),
                    string.Format(LanguageService.T("UpdateNotify_AppsBody"), appUpdates.Count), announce: announce);
            }
            // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη, επαναλαμβανόμενο) - πριν ήταν "catch { }" - μια πραγματική
            // αποτυχία εδώ (π.χ. αν το PATH fallback του WingetService δεν αρκεί σε κάποιο μηχάνημα)
            // ήταν ΑΔΥΝΑΤΟ να εντοπιστεί χωρίς αυτό το log.
            catch (Exception ex) { appsOk = false; if (!Stale()) UpdatesHubService.ReportAppScan(null); Log($"RunCheckAsync: winget scan threw - {ex}"); }

            if (!driversOk) try
            {
                if (Stale()) return UpdateCheckOutcome.Cancelled;
                var driverResult = combinedDrivers ?? await DriverService.ScanCoordinatedAsync(priority, ct);
                if (Stale()) return UpdateCheckOutcome.Cancelled;
                Log($"RunCheckAsync: driver scan found {driverResult.Updates.Count} update(s) (PolicyBlocked={driverResult.PolicyBlocked})");
                _driverPolicyBlocked = driverResult.PolicyBlocked;
                if (driverResult.PolicyBlocked)
                {
                    driversOk = true;
                    UpdatesHubService.ReportDriverScan(null, policyBlocked: true);
                }
                else if (driverResult.ScanSucceeded)
                {
                    driversOk = true;
                    UpdatesHubService.ReportDriverScan(driverResult.Updates.Count);
                    MaybeNotify(driverResult.Updates.Count,
                        () => AppSettingsService.Current.LastNotifiedDriverUpdateCount,
                        v => AppSettingsService.Current.LastNotifiedDriverUpdateCount = v,
                        LanguageService.T("UpdateNotify_DriversTitle"),
                        string.Format(LanguageService.T("UpdateNotify_DriversBody"), driverResult.Updates.Count), announce: announce);
                }
                else UpdatesHubService.ReportDriverScan(null);
            }
            catch (Exception ex) { driversOk = false; if (!Stale()) UpdatesHubService.ReportDriverScan(null); Log($"RunCheckAsync: driver scan threw - {ex}"); }

            // 6.6.0: η ειδοποίηση νέας έκδοσης του GearWin μεταφέρθηκε στο ReleaseCheckService (δικό του timer 30 s/24 ώρες, ETag,
            // μία φορά ανά έκδοση) - εδώ δεν περιμένει πια πίσω από τις σαρώσεις winget/οδηγών/Windows Update.

            if (Stale()) return UpdateCheckOutcome.Cancelled;
            _appsRetry = !appsOk; _driversRetry = !driversOk; _windowsRetry = !windowsOk;
            _retryIncomplete = _appsRetry || _driversRetry || _windowsRetry;
            _lastAttempt = Environment.TickCount64;
            if (!_retryIncomplete) AppSettingsService.Current.LastUpdateCheckAt = DateTime.Now;
            AppSettingsService.Save();

            // ΝΕΟ - roadmap ιδέα #4 (ρητό αίτημα χρήστη: "κάνε τα 4-7") - "Ειδοποίηση χαμηλού χώρου
            // δίσκου" - ίδιο περιοδικό tick, ξεχωριστό (χρονικό, όχι αριθμητικό) dedup - βλ. σχόλιο στο
            // AppSettingsService.LastLowDiskNotifyAt.
            RequestLowDiskCheck();
            Log("RunCheckAsync: finished");
            return ClassifyOutcome(appsOk, driversOk, windowsOk, _driverPolicyBlocked);
        }

        internal static UpdateCheckOutcome ClassifyOutcome(bool appsOk, bool driversOk, bool windowsOk, bool driversBlocked) =>
            appsOk && driversOk && windowsOk && !driversBlocked ? UpdateCheckOutcome.Completed : UpdateCheckOutcome.Incomplete;

        private static void MaybeNotify(int count, Func<int?> getLastNotified, Action<int?> setLastNotified, string title, string body, Action? onClick = null, bool announce = false)
        {
            if (count <= 0) { setLastNotified(0); return; }
            // announce=true (έλεγχος κατά την εκκίνηση): ο χρήστης θέλει να δει ΠΑΝΤΑ το μήνυμα όταν ανοίγει η
            // εφαρμογή, ακόμα κι αν ο αριθμός είναι ίδιος με την προηγούμενη ειδοποίηση.
            if (!announce && getLastNotified() == count) { Log($"MaybeNotify: '{title}' skipped, count unchanged ({count}) and announce=false"); return; }
            if (RecordSubmittedNotification(() => TrayIconService.TryShowNotificationBalloon(title, body, onClick),
                () => setLastNotified(count)))
                Log($"MaybeNotify: submitted balloon '{title}' ({body}); OS controls display");
            else Log($"MaybeNotify: '{title}' not submitted; notification marker retained");
        }

        internal static bool RecordSubmittedNotification(Func<bool> submit, Action record)
        {
            if (!submit()) return false;
            record();
            return true;
        }

        // ΝΕΟ - roadmap ιδέα #4 - ελέγχει ΟΛΟΥΣ τους τοπικούς σταθερούς δίσκους (DriveType.Fixed, ΟΧΙ
        // αφαιρούμενα/δικτυακά - ίδιο φιλτράρισμα λογικής με το SystemView's Αποθηκευτικός Χώρος).
        // Μία μόνο ειδοποίηση ανά κύκλο ελέγχου (return στην πρώτη αντιστοίχιση) - αν ΠΟΛΛΟΙ δίσκοι
        // είναι χαμηλοί ταυτόχρονα, οι υπόλοιποι θα ειδοποιήσουν στον ΕΠΟΜΕΝΟ κύκλο (24ωρο cooldown
        // εφαρμόζεται καθολικά, όχι ανά δίσκο - αποδεκτός συμβιβασμός για ένα "μέτριο" χαρακτηριστικό,
        // αποφεύγει σκάγιασμα πολλαπλών toast στην ίδια στιγμή).
        internal static void RequestLowDiskCheck()
        {
            if (_stopped || !AppSettingsService.Current.LowDiskNotificationsEnabled || _lowDiskInFlight) return;
            var last = AppSettingsService.Current.LastLowDiskNotifyAt;
            if (last.HasValue && DateTime.Now - last.Value < TimeSpan.FromHours(24)) return;
            long now = Environment.TickCount64;
            if (_lastLowDiskCheck != 0 && SharedTelemetryService.IsFresh(now, _lastLowDiskCheck, 300000)) return;
            _lastLowDiskCheck = now;
            _lowDiskInFlight = true;
            _ = CheckLowDiskAsync(_lowDiskGeneration, Math.Clamp(AppSettingsService.Current.LowDiskThresholdPercent, 1, 50));
        }

        private static long _lastLowDiskCheck;
        private static bool _lowDiskInFlight;
        private static int _lowDiskGeneration;

        internal static void InvalidateLowDiskCheck()
        {
            _lowDiskGeneration++;
            _lastLowDiskCheck = 0;
        }

        internal static bool LowDiskEligible(long free, long total, int threshold) =>
            total > 0 && free >= 0 && free <= total && (double)free / total * 100.0 < threshold;

        internal static bool CanPublishLowDisk(int requestGeneration, int currentGeneration, bool enabled, bool stopped) =>
            requestGeneration == currentGeneration && enabled && !stopped;

        private static async Task CheckLowDiskAsync(int generation, int threshold)
        {
            try
            {
                var result = await Task.Run(() =>
                {
                    using var lease = GearWinCore.TryEnterBackground(CoreWork.Diagnostics);
                    if (lease == null) return ((string Name, long Free, long Total)?)null;
                    foreach (var drive in DriveInfo.GetDrives())
                    {
                        try
                        {
                            if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                            long free = drive.AvailableFreeSpace, total = drive.TotalSize;
                            if (LowDiskEligible(free, total, threshold))
                                return (drive.Name.TrimEnd('\\'), free, total);
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                    return null;
                });
                var settings = AppSettingsService.Current;
                if (!CanPublishLowDisk(generation, _lowDiskGeneration, settings.LowDiskNotificationsEnabled, _stopped) ||
                    result == null || !LowDiskEligible(result.Value.Free, result.Value.Total,
                        Math.Clamp(settings.LowDiskThresholdPercent, 1, 50))) return;
                var last = settings.LastLowDiskNotifyAt;
                if (last.HasValue && DateTime.Now - last.Value < TimeSpan.FromHours(24)) return;
                RecordSubmittedNotification(() => TrayIconService.TryShowNotificationBalloon(LanguageService.T("LowDisk_Title"),
                    string.Format(LanguageService.T("LowDisk_Body"), result.Value.Name, (result.Value.Free / 1073741824.0).ToString("0.#")),
                    () => TrayIconService.OpenTab("Optimization#1")), () =>
                    {
                        settings.LastLowDiskNotifyAt = DateTime.Now;
                        AppSettingsService.Save();
                    });
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Low disk query: " + ex.Message); }
            finally { _lowDiskInFlight = false; }
        }
    }
}
