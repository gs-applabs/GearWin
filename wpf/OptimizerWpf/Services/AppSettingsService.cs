using System.Linq;
using System;
using System.IO;
using System.Text.Json;

namespace OptimizerWpf.Services
{
    public class AppSettings
    {
        public bool SidebarEnabled { get; set; }
        public string SidebarPosition { get; set; } = "Right";
        public string ThemeName { get; set; } = "Windows 11 Fluent";
        public bool IsDarkMode { get; set; } = true;
        public bool AutoInstallDrivers { get; set; }
        // "Classic" | "Sidebar" | "HorizontalModern" - port του $global:appSettings.MenuMode
        // (Optimizer.ps1 ~792, προεπιλογή "HorizontalModern" εκεί επίσης).
        public string MenuMode { get; set; } = "HorizontalModern";
        public bool AnimatedBackgrounds { get; set; } = true;
        // "Theme" (κάθε θέμα το δικό του στυλ, βλ. ThemeBackgroundStyles) | "Gears" | "Orbit" |
        // "Particles" | "Waves" | "GridPulse" - καθολική αντικατάσταση του φόντου ΟΛΩΝ των θεμάτων.
        public string AnimationStyleOverride { get; set; } = "Theme";
        // REQ-580-05: αντικατέστησε το προηγούμενο 3-επιλογών (None/Light/Medium) WindowOpacityMode
        // με ένα συνεχές ποσοστό, port του μηχανισμού του MotionDeskStudio (ξεχωριστό project - βλ.
        // src/UI/MainWindow.cs's BuildOpacityRow: TrackBar 60-100%, ζωντανό preview καθώς σέρνεις).
        // 60% κάτω όριο διατηρήθηκε ρητά ίδιο με το MotionDeskStudio - κάτω από αυτό το κείμενο
        // γίνεται δύσκολα αναγνώσιμο.
        public int WindowOpacityPercent { get; set; } = 100;
        public bool SignatureGlassEnabled { get; set; }
        // "el" | "en" | "de" | "fr" - βλ. Services/LanguageService.cs.
        public string Language { get; set; } = "el";
        // Θυμάται ποιο "πραγματικό" θέμα ίσχυε πριν επιλεγεί το skin "Microsoft PC Manager", ώστε η
        // επιστροφή σε "Classic" στο Skins tab να επαναφέρει ΤΟ ΙΔΙΟ θέμα αντί για μια σταθερή προεπιλογή.
        public string LastNonPcManagerTheme { get; set; } = "Windows 11 Fluent";
        // ΝΕΟ - ρητό αίτημα χρήστη: "κουρτίνα με tutorial στο πρώτο άνοιγμα της εφαρμογής". False στην
        // πρώτη εκκίνηση (δεν υπάρχει ακόμα αρχείο ρυθμίσεων) - το App.xaml.cs δείχνει το OnboardingWindow
        // μόνο όσο αυτό παραμένει false, γίνεται true μόλις ο χρήστης πατήσει "Ξεκινήστε"/Παράλειψη/κλείσιμο.
        public bool HasSeenOnboarding { get; set; }

        // ΝΕΟ - roadmap "Προγραμματισμένη συντήρηση" - βλ. AdvancedToolsService.SetScheduledMaintenanceAsync.
        public bool ScheduledMaintenanceEnabled { get; set; }

        // ΝΕΟ (6.1.0) - σημείο επαναφοράς πριν από ριψοκίνδυνες ενέργειες (βλ. RestoreGuardService).
        public bool AutoRestorePointBeforeRiskyActions { get; set; } = true;

        // ΝΕΟ (6.1.0) - ειδοποιήσεις θερμοκρασίας / S.M.A.R.T. (βλ. AlertService).
        public bool TempAlertsEnabled { get; set; } = true;
        public int TempAlertThresholdC { get; set; } = 85;
        public bool SmartAlertsEnabled { get; set; } = true;

        // ΝΕΟ (6.1.0) - κοινή εμφάνιση με το MotionDesk Studio (βλ. SharedAppearanceService).
        public bool ShareAppearanceWithMotionDesk { get; set; }

        // 6.1.0 - παράθυρο χωρίς πλαίσιο (custom γραμμή τίτλου + κουμπιά, Window.Opacity). Προεπιλογή: κανονικό
        // πλαίσιο Windows. Αλλαγή ισχύει μετά από επανεκκίνηση (το στυλ παραθύρου δεν αλλάζει μετά το Show).
        public bool BorderlessWindow { get; set; } // παλιά ρύθμιση (6.1.x) - δεν χρησιμοποιείται πια
        // 6.2.5 - true = κανονικό πλαίσιο Windows (η διαφάνεια ΔΕΝ είναι εγγυημένη). Default false = δικό μας πλαίσιο με
        // γραμμή τίτλου/κουμπιά + Window.Opacity, που δουλεύει πάντα ζωντανά.
        public bool NativeWindowFrame { get; set; }

        // 6.2.5 - κατάσταση αναδίπλωσης της κάθετης μπάρας των skins (ίδιος μηχανισμός με το MotionDesk Studio):
        // true = συμπτυγμένη (μόνο εικονίδια), false = ανοιχτή, null = προεπιλογή του skin (Gaming Hub: συμπτυγμένη).
        public bool? RailCollapsed { get; set; }

        // ΝΕΟ (6.1.0) - καθυστερημένη εκκίνηση προγραμμάτων: όνομα καταχώρησης -> δευτερόλεπτα.
        public System.Collections.Generic.Dictionary<string, int> DelayedStartupSeconds { get; set; } = new();

        // ΝΕΟ - roadmap "Αυτόματο Gaming Mode" - βλ. AutoGamingModeService.
        public bool AutoGamingModeEnabled { get; set; }
        // Τελευταία γνωστή κατάσταση των χειροκίνητων Office/Gaming Mode (το view ξαναχτίζεται σε κάθε εναλλαγή καρτέλας).
        public bool GamingModeActive { get; set; }
        // Ελευθέρωση RAM (κλάδεμα διεργασιών παρασκηνίου + cache μνήμης, όπως το RAMMap) κατά την ενεργοποίηση του Gaming Mode.
        public bool GamingModeFreeRam { get; set; } = true;
        public bool NightlyUpdatesEnabled { get; set; }
        // Έλεγχος για νέα έκδοση του ίδιου του GearWin στο GitHub (βλ. SelfUpdateService) και η τελευταία έκδοση για την οποία ειδοποιήθηκε ο χρήστης.
        public bool SelfUpdateCheckEnabled { get; set; } = true;
        // One release notification channel: custom GearWin window by default, Windows balloon when selected.
        public bool SelfUpdateUseWindowsNotification { get; set; }
        // 6.9.0: φάκελοι με git repos που ελέγχονται για ενημερώσεις στον ενημερωτή εφαρμογών (βλ. GitRepoUpdateService).
        public System.Collections.Generic.List<string> GitRepoRoots { get; set; } = new();
        // 6.9.1: ενημερώσεις που ο χρήστης επέλεξε να αγνοεί στον ενημερωτή ("πηγή|id")
        public System.Collections.Generic.List<string> IgnoredUpdates { get; set; } = new();
        public System.Collections.Generic.List<string> SavedUpdateSelection { get; set; } = new();
        // 6.9.1: η νυχτερινή εργασία εγκαθιστά και τις σημαντικές ενημερώσεις Windows (ποτέ επανεκκίνηση)
        public bool NightlyWindowsUpdates { get; set; }
        // 6.9.0: κλείδωμα διαχειριστή κωδικών browser (salted PBKDF2 hash, βλ. PasswordVaultLock)
        // 6.9.4: "auto" | "low" | "balanced" | "high"
        public string PerformanceMode { get; set; } = "auto";
        public string? PwdVaultSalt { get; set; }
        public string? PwdVaultHash { get; set; }
        public string? LastNotifiedSelfUpdate { get; set; }
        public bool OfficeModeActive { get; set; }

        // ΝΕΟ - roadmap "Καρφιτσωμένες συντομεύσεις" - κλειδιά μορφής "<λίστα>:<Label>" (βλ.
        // TweakRowVm.PinKey στο TweaksView.xaml.cs) για tweaks καρφιτσωμένα στην Αρχική. ΣΗΜΕΙΩΣΗ
        // ΕΙΛΙΚΡΙΝΕΙΑΣ: το Label είναι μεταφρασμένο κείμενο (LanguageService.T) - μια καρφίτσα δεν θα
        // ταιριάξει αν ο χρήστης αλλάξει γλώσσα εφαρμογής μετά το καρφίτσωμα (καμία σταθερή, γλωσσο-
        // ανεξάρτητη ταυτότητα υπάρχει ακόμα ανά tweak). Αποδεκτός συμβιβασμός για ένα "Μεσαίο" χαρακτηριστικό.
        public System.Collections.Generic.List<string> PinnedTweakKeys { get; set; } = new();
        public System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>> SkinQuickActionOrder { get; set; } = new();
        public System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>> SkinQuickActionHidden { get; set; } = new();
        public System.Collections.Generic.Dictionary<string, bool> SkinQuickActionCompact { get; set; } = new();
        public System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>> HardwareWideCards { get; set; } = new();
        public System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>> HardwareFullWidthCards { get; set; } = new();
        public System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, int>> HardwareChartHeights { get; set; } = new();
        public System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>> HardwareCardOrder { get; set; } = new();
        public System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>> HardwareHiddenCards { get; set; } = new();
        // Game identities are provider-scoped, not localized tweak labels.
        public System.Collections.Generic.List<string> FavoriteGameKeys { get; set; } = new();
        public bool GameLibraryGrid { get; set; } = true;
        public System.Collections.Generic.Dictionary<string, string> GameCoverPaths { get; set; } = new();
        // Explicit user labels only, keyed by the same provider identity as favorites.
        public System.Collections.Generic.Dictionary<string, GameOrganization> GameOrganizations { get; set; } = new();

        // ΝΕΟ - roadmap "Προγραμματισμένος (background) Πλήρης Έλεγχος Υγείας" - απλούστερη, ασφαλέστερη
        // εκδοχή από πλήρες Windows Task Scheduler background scan: η Αρχική δείχνει μια ήπια υπενθύμιση
        // αν δεν έχει τρέξει Πλήρης Έλεγχος Υγείας εδώ και 7+ μέρες (ή ποτέ) - βλ. HomeView.xaml.cs's
        // CheckHealthCheckReminder. Καθαρά ενημερωτικό banner, ΚΑΜΙΑ αυτόματη σάρωση/ενέργεια στο
        // παρασκήνιο χωρίς να το ζητήσει ρητά ο χρήστης πατώντας το ίδιο το κουμπί.
        public DateTime? LastHealthCheckRunAt { get; set; }

        // ΝΕΟ - roadmap "Widget επιφάνειας εργασίας" - σε αντίθεση με το ήδη υπάρχον tray popup
        // (ανοίγει μόνο σε κλικ, κλείνει αυτόματα στο Deactivated), αυτό παραμένει ΠΑΝΤΑ ορατό στην
        // επιφάνεια εργασίας όσο είναι ενεργοποιημένο - βλ. Services/DesktopWidgetService.cs,
        // Views/DesktopWidgetWindow.xaml(.cs). Θέση null σημαίνει "δεν έχει μετακινηθεί ακόμα από τον
        // χρήστη" (προεπιλογή κάτω-δεξιά, ίδιο μοτίβο με το tray popup).
        public bool DesktopWidgetEnabled { get; set; }
        // Explicit opt-in; previously this listener was always on.
        public bool ClipboardHistoryEnabled { get; set; }
        public double? DesktopWidgetX { get; set; }
        public double? DesktopWidgetY { get; set; }

        // ΝΕΟ - ρητό αίτημα χρήστη: ειδοποίηση τύπου Windows πάνω από τη γραμμή εργασιών όταν
        // υπάρχουν διαθέσιμες ενημερώσεις εφαρμογών/οδηγών, ακόμα κι όταν η εφαρμογή είναι
        // ελαχιστοποιημένη στο tray - βλ. Services/UpdateNotificationService.cs. Τα LastNotified*
        // αποτρέπουν την επανάληψη της ΙΔΙΑΣ ειδοποίησης σε κάθε περιοδικό έλεγχο - ειδοποιεί ξανά
        // ΜΟΝΟ όταν ο αριθμός αλλάξει από την τελευταία φορά που ειδοποιήθηκε ο χρήστης.
        public bool UpdateNotificationsEnabled { get; set; } = true;
        public int UpdateCheckIntervalHours { get; set; } = 6;
        public DateTime? LastUpdateCheckAt { get; set; }
        public int? LastNotifiedAppUpdateCount { get; set; }
        public int? LastNotifiedDriverUpdateCount { get; set; }
        // ΝΕΟ - roadmap ιδέα #3 (ρητό αίτημα χρήστη: "κάνε το 3 από τις ιδέες") - βλ.
        // Services/WindowsUpdateService.cs.
        public int? LastNotifiedWindowsUpdateCount { get; set; }

        // ΝΕΟ - roadmap ιδέα #4 (ρητό αίτημα χρήστη: "κάνε τα 4-7") - "Ειδοποίηση χαμηλού χώρου
        // δίσκου" - ίδιο background μηχανισμό με τις ενημερώσεις (UpdateNotificationService), αλλά
        // χρονικό (ΟΧΙ αριθμητικό) dedup: το πόσο χαμηλός είναι ο χώρος δεν είναι διακριτός μετρήσιμος
        // αριθμός σαν το "3 ενημερώσεις" - αρκεί μία ειδοποίηση ανά 24ωρο όσο παραμένει κάτω από το
        // όριο, βλ. UpdateNotificationService.CheckLowDiskSpace.
        public bool LowDiskNotificationsEnabled { get; set; } = true;
        public int LowDiskThresholdPercent { get; set; } = 10;
        public DateTime? LastLowDiskNotifyAt { get; set; }

        // ΝΕΟ - roadmap ιδέα #5 (ρητό αίτημα χρήστη) - "Σύγκριση πριν/μετά σε όλες τις σαρώσεις" -
        // αθροιστικός μετρητής χώρου που ελευθερώθηκε ΣΥΝΟΛΙΚΑ από τον Γρήγορο Καθαρισμό/Πλήρη Έλεγχο
        // Υγείας/καθαρισμό cache browser από τότε που εγκαταστάθηκε η εφαρμογή - βλ.
        // Services/ImpactTrackingService.cs. Persisted (ΟΧΙ session-only) ακριβώς επειδή ο σκοπός είναι
        // να δείξει το ΣΥΝΟΛΙΚΟ όφελος στον χρόνο, όχι μόνο τη μία τρέχουσα συνεδρία.
        public long TotalBytesFreedAllTime { get; set; }

        // ΝΕΟ - ROADMAP.md REQ-570-02/12 (ρητό αίτημα χρήστη) - βλ.
        // Services/SystemService.SetLaunchWithWindowsToTray + App.xaml.cs's "--tray" χειρισμό.
        public bool LaunchWithWindowsToTray { get; set; }
    }

    // Port του $global:appSettings / Save-AppSettings του Optimizer.ps1 - JSON persisted ρυθμίσεις
    // που έπρεπε να επιβιώνουν επανεκκινήσεις (θέμα, πλευρικό μενού) αλλά δεν είχαν ακόμα δικό τους
    // αποθηκευτικό μηχανισμό στο WPF port - το θέμα π.χ. επανερχόταν πάντα σε Windows 11 Fluent/Dark
    // σε κάθε εκκίνηση.
    public static class AppSettingsService
    {
        // ΑΣΦΑΛΕΙΑ ΔΕΔΟΜΕΝΩΝ ΧΡΗΣΤΗ: το GEARWIN_DATA_DIR (ορίζεται ΜΟΝΟ από το test assembly, βλ. TestIsolation.cs) στέλνει τις
        // ρυθμίσεις σε προσωρινό φάκελο. Πριν, το live UI-Automation click-through πατούσε κάθε διακόπτη και ΑΠΟΘΗΚΕΥΕ στο
        // πραγματικό AppSettings.json του χρήστη - έκλεισε π.χ. τις ειδοποιήσεις ενημερώσεων και ο αυτόματος έλεγχος
        // σταμάτησε (UpdateNotificationsEnabled=false).
        private static readonly string StorePath = Path.Combine(OncePerVersionStore.AppDataDir(), "AppSettings.json");

        private static AppSettings? _cache;

        // Οι 14 υποστηριζόμενοι κωδικοί γλώσσας (βλ. LanguageService.AllTranslations) - hardcoded εδώ
        // αντί για αναφορά στο LanguageService ώστε να αποφευχθεί κυκλική εξάρτηση μεταξύ των δύο
        // static classes.
        private static readonly string[] SupportedLanguages = { "el", "en", "de", "fr", "es", "it", "ru", "zh", "ja", "pt", "ko", "tr", "ar", "hi" };

        // ΝΕΟ - βελτίωση: στην ΠΡΩΤΗ πραγματική εκκίνηση (δεν υπάρχει ακόμα αρχείο ρυθμίσεων), αντί να
        // ξεκινάει πάντα σε Ελληνικά, ανιχνεύει τη γλώσσα διεπαφής χρήστη των Windows και τη χρησιμοποιεί
        // αν υποστηρίζεται - πιο φιλικό για μη-ελληνόφωνους χρήστες που δεν θα ήξεραν αμέσως πού είναι
        // το κουμπί γλώσσας. Εφαρμόζεται ΜΟΝΟ όταν δεν υπάρχει καθόλου αρχείο (πραγματική πρώτη φορά) -
        // ένα αρχείο που υπάρχει αλλά απέτυχε να αποσειριοποιηθεί (πχ κατεστραμμένο) παραμένει στο
        // ασφαλές προεπιλεγμένο "el" αντί να μαντεύει.
        private static string DetectSystemLanguage()
        {
            var code = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
            return Array.IndexOf(SupportedLanguages, code) >= 0 ? code : "el";
        }

        private static readonly object PersistenceGate = new();
        private static string? _lastPersisted;
        private static string? _lastPersistedText;
        private static bool _loadFailed;

        public static AppSettings Current
        {
            get
            {
                lock (PersistenceGate)
                {
                    if (_cache != null) return _cache;
                    bool missing = false;
                    try
                    {
                        ValidateStorePath();
                        var text = ReadSettingsFile(StorePath);
                        _cache = ParseSettings(text);
                        _lastPersisted = JsonSerializer.Serialize(_cache);
                        _lastPersistedText = text;
                    }
                    catch (FileNotFoundException) { missing = true; }
                    catch (DirectoryNotFoundException) { missing = true; }
                    catch (Exception ex)
                    {
                        _loadFailed = true;
                        System.Diagnostics.Trace.TraceError("Settings read failed: " + ex.Message);
                        if (ex is JsonException or InvalidDataException) _cache = TryRecoverSettings(StorePath);
                    }
                    if (missing)
                    {
                        _cache = RecoverMissingPrimary(StorePath, out bool blockWrites);
                        _loadFailed = blockWrites;
                    }
                    if (_cache == null)
                    {
                        _cache = new AppSettings();
                        if (missing && !_loadFailed) _cache = CreateFirstRunSettings(DetectSystemLanguage());
                    }
                    return _cache;
                }
            }
        }

        internal static AppSettings CreateFirstRunSettings(string language) => new()
        {
            ThemeName = SkinCatalog.RecommendedDefault,
            Language = language
        };

        // Unattended mutations require a fresh primary file, never recovered
        // or cached preferences from an earlier opt-in.
        internal static bool ScheduledMaintenanceOptedIn() => ScheduledMaintenanceOptedIn(StorePath);

        internal static bool ScheduledMaintenanceOptedIn(string path)
        {
            try
            {
                ValidateSettingsPath(path);
                using var document = JsonDocument.Parse(ReadSettingsFile(path));
                if (document.RootElement.ValueKind != JsonValueKind.Object) return false;
                var matches = document.RootElement.EnumerateObject()
                    .Where(p => string.Equals(p.Name, nameof(AppSettings.ScheduledMaintenanceEnabled), StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                return matches.Length == 1 &&
                    matches[0].Name == nameof(AppSettings.ScheduledMaintenanceEnabled) &&
                    matches[0].Value.ValueKind == JsonValueKind.True;
            }
            catch { return false; }
        }

        private static void ValidateStorePath() => ValidateSettingsPath(StorePath);

        private static void ValidateSettingsPath(string path)
        {
            if (!Path.IsPathFullyQualified(path)) throw new IOException("Relative settings path.");
            var full = Path.GetFullPath(path);
            // Check every existing ancestor before any directory creation.
            for (var dir = new DirectoryInfo(Path.GetDirectoryName(full)!); dir != null; dir = dir.Parent)
            {
                try
                {
                    _ = File.GetAttributes(dir.FullName);
                    if (!MaintenancePaths.IsOrdinaryLocalPath(dir.FullName) || !Directory.Exists(dir.FullName))
                        throw new IOException("Unsafe settings directory.");
                    break;
                }
                catch (DirectoryNotFoundException) { }
                catch (FileNotFoundException) { }
            }
            try
            {
                var attributes = File.GetAttributes(full);
                if ((attributes & FileAttributes.Directory) != 0 || !MaintenancePaths.IsOrdinaryLocalPath(full))
                    throw new IOException("Unsafe settings file.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }

        internal static AppSettings ParseSettings(string json)
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid settings object.");
            var names = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in document.RootElement.EnumerateObject())
                if (!names.Add(property.Name)) throw new InvalidDataException("Ambiguous settings properties.");
            var settings = JsonSerializer.Deserialize<AppSettings>(json);
            if (settings == null || Array.IndexOf(SupportedLanguages, settings.Language) < 0)
                throw new InvalidDataException("Invalid settings language.");
            // Compatibility with the parallel development lane: one canonical setting.
            // If both exist, the current canonical field takes precedence.
            if (!names.Contains(nameof(AppSettings.SelfUpdateUseWindowsNotification)))
            {
                foreach (var property in document.RootElement.EnumerateObject())
                    if (string.Equals(property.Name, "UseWindowsReleaseBalloon", StringComparison.OrdinalIgnoreCase))
                    {
                        if (property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                            throw new InvalidDataException("Invalid legacy release notification setting.");
                        settings.SelfUpdateUseWindowsNotification = property.Value.GetBoolean();
                    }
            }
            return settings;
        }

        // Recovery is read-only. Retain the corrupt original, and suppress automatic
        // writes until explicit import repairs it. Never overwrite a valid backup
        // with malformed data.
        internal static AppSettings? TryRecoverSettings(string path)
        {
            try
            {
                ValidateSettingsPath(path + ".bak");
                return ParseSettings(ReadSettingsFile(path + ".bak"));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            { return null; }
        }

        // A missing primary is not necessarily a first run: preserve an existing
        // backup (even an unreadable one), and wait for explicit repair.
        internal static AppSettings? RecoverMissingPrimary(string path, out bool blockWrites)
        {
            blockWrites = true;
            try
            {
                ValidateSettingsPath(path + ".bak");
                _ = File.GetAttributes(path + ".bak");
                return TryRecoverSettings(path);
            }
            catch (FileNotFoundException) { blockWrites = false; return null; }
            catch (DirectoryNotFoundException) { blockWrites = false; return null; }
            catch { return null; }
        }

        internal static bool WriteSettingsWithBackup(string path, string json, string? lastPersisted, bool explicitRepair = false, string? expectedDocument = null)
        {
            ValidateSettingsPath(path);
            // Serialize cooperating GearWin writers across processes without a
            // permanent thread, lock file or unbounded UI wait.
            using var lease = CoreProcessLease.TryAcquire(SettingsMutexName(path))
                ?? throw new IOException("Settings are being written by another GearWin process.");
            ValidateSettingsPath(path);
            _ = ParseSettings(json);
            if (!FitsSettings(json)) throw new InvalidDataException("Settings size exceeded.");
            if (!File.Exists(path))
            {
                if (!explicitRepair)
                {
                    _ = RecoverMissingPrimary(path, out bool backupPresent);
                    if (lastPersisted != null || backupPresent)
                        throw new IOException("Settings disappeared or require recovery; explicit import required.");
                }
                // Refuse to overwrite a file created concurrently after our check.
                return WriteIfChanged(path, json, null, overwrite: false);
            }
            var prior = ReadSettingsFile(path);
            // Do not silently overwrite independent external edits. Compare the
            // normalized snapshot, not formatting differences.
            try
            {
                var old = ParseSettings(prior);
                var normalized = JsonSerializer.Serialize(old);
                if (!explicitRepair && (lastPersisted == null || normalized != lastPersisted ||
                    (expectedDocument != null && !string.Equals(expectedDocument, prior, StringComparison.Ordinal) &&
                        !SameSettingsDocument(expectedDocument, prior))))
                    throw new IOException("Settings changed outside GearWin.");
                if (normalized == json) return false;
                var backup = path + ".bak";
                ValidateSettingsPath(backup);
                // Only write backup on a real change; no timer or idle writes.
                WriteIfChanged(backup, prior, null);
            }
            catch (Exception ex) when (explicitRepair && ex is (JsonException or InvalidDataException))
            {
                // Preserve malformed original separately before explicit repair.
                var archive = path + ".corrupt." + Guid.NewGuid().ToString("N");
                WriteIfChanged(archive, prior, null);
            }
            return WriteIfChanged(path, json, null, expectedCurrentText: prior);
        }

        internal static string SettingsMutexName(string path) =>
            @"Global\GearWin.Settings.v1." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())));

        internal static bool SameSettingsDocument(string expected, string actual) =>
            System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(expected),
                System.Text.Json.Nodes.JsonNode.Parse(actual));

        internal const int MaxSettingsBytes = 16 * 1024 * 1024;

        internal static bool FitsSettings(string json) => System.Text.Encoding.UTF8.GetByteCount(json) <= MaxSettingsBytes;

        internal static string ReadSettingsFile(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > MaxSettingsBytes) throw new InvalidDataException("Settings file exceeds 16 MiB.");
            using var reader = new StreamReader(stream);
            var buffer = new char[8192];
            var text = new System.Text.StringBuilder();
            int read;
            while ((read = reader.Read(buffer, 0, buffer.Length)) != 0)
            {
                if (text.Length > MaxSettingsBytes - read || stream.Position > MaxSettingsBytes)
                    throw new InvalidDataException("Settings file exceeds 16 MiB.");
                text.Append(buffer, 0, read);
            }
            return text.ToString();
        }

        internal static bool WriteIfChanged(string path, string json, string? lastPersisted, bool overwrite = true, string? expectedCurrentText = null)
        {
            if (string.Equals(json, lastPersisted, StringComparison.Ordinal) && File.Exists(path)) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool ownsStage = false;
            try
            {
                using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ownsStage = true;
                    using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), 4096, leaveOpen: true))
                        writer.Write(json);
                    stream.Flush(flushToDisk: true);
                }
                if (expectedCurrentText != null)
                {
                    ValidateSettingsPath(path);
                    if (!string.Equals(ReadSettingsFile(path), expectedCurrentText, StringComparison.Ordinal))
                        throw new IOException("Settings changed while preparing the replacement.");
                }
                // Atomic publication; the final comparison narrows but cannot
                // eliminate a race with an unrelated noncooperating writer.
                File.Move(tmp, path, overwrite: overwrite);
                ownsStage = false;
                return true;
            }
            finally { if (ownsStage) try { File.Delete(tmp); } catch { } }
        }

        private static bool SaveCore()
        {
            try
            {
                var json = JsonSerializer.Serialize(Current);
                // Never replace an unreadable original with default settings.
                if (_loadFailed || !FitsSettings(json)) return false;
                ValidateStorePath();
                bool changed = WriteSettingsWithBackup(StorePath, json, _lastPersisted, expectedDocument: _lastPersistedText);
                _lastPersisted = json;
                if (changed) _lastPersistedText = json;
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Settings write failed: " + ex.Message);
                return false;
            }
        }

        public static void Save() => TrySave();

        internal static bool TrySave()
        {
            lock (PersistenceGate) return SaveCore();
        }

        public static bool Export(string destinationPath)
        {
            lock (PersistenceGate)
            {
                try
                {
                    if (!SaveCore()) return false;
                    WriteIfChanged(Path.GetFullPath(destinationPath), JsonSerializer.Serialize(Current), null);
                    return true;
                }
                catch { return false; }
            }
        }

        public static bool Import(string sourcePath)
        {
            lock (PersistenceGate)
            {
                try
                {
                    var text = ReadSettingsFile(sourcePath);
                    using var document = JsonDocument.Parse(text);
                    if (document.RootElement.ValueKind != JsonValueKind.Object ||
                        !document.RootElement.TryGetProperty(nameof(AppSettings.Language), out _)) return false;
                    var settings = ParseSettings(text);
                    var json = JsonSerializer.Serialize(settings);
                    if (!FitsSettings(json)) return false;
                    ValidateStorePath();
                    WriteSettingsWithBackup(StorePath, json, null, explicitRepair: true);
                    _cache = null;
                    _lastPersisted = null;
                    _lastPersistedText = null;
                    _loadFailed = false;
                    return true;
                }
                catch { return false; }
            }
        }
    }
}
