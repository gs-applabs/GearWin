﻿﻿using System.Configuration;
using System.Data;
using System.Linq;
using System.Windows;

namespace OptimizerWpf;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    // Test host (βλ. TestIsolation): τα tests δημιουργούν το App χωρίς Run() και ανοίγουν/κλείνουν παράθυρα σε διαδοχικά STA threads. Με το
    // προεπιλεγμένο OnLastWindowClose, το κλείσιμο του τελευταίου παραθύρου ενός test έκανε Shutdown() στο κοινό Application και τα επόμενα
    // window tests (WelcomeSuiteWindowTests) αποτύγχαναν με "Cannot set Owner property to a Window that has not been shown previously".
    public App()
    {
        if (Environment.GetEnvironmentVariable("GEARWIN_TEST_HOST") == "1") ShutdownMode = ShutdownMode.OnExplicitShutdown;
    }

    // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "η εφαρμογή εξακολουθεί να εμφανίζεται ως 4.6.0") - το MainWindow.xaml
    // και το SplashWindow.xaml είχαν το version string ΚΥΡΙΟΛΕΚΤΙΚΑ γραμμένο ("v4.6.0") αντί να
    // διαβάζεται από το OptimizerWpf.csproj's <Version> - κάθε version bump ξεχνιόταν εύκολα σε ένα από
    // τα δύο σημεία (ο installer/VerHist ενημερώνονταν σωστά, αυτά όχι). Τώρα διαβάζεται μία φορά εδώ,
    // από το πραγματικό AssemblyVersion (που ΠΑΝΤΑ ταιριάζει με το <Version>, βλ. csproj) - αδύνατο να
    // ξαναμείνει stale σε μελλοντικά version bumps.
    public static string DisplayVersion { get; } = "v" +
        (Services.ReleaseVersion.ParseOrNull(System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(
            System.Reflection.Assembly.GetExecutingAssembly())?.InformationalVersion)?.ToString()
         ?? System.Reflection.Assembly.GetExecutingAssembly().GetName().Version!.ToString());

    // 6.9.1 - προσβασιμότητα: οι διακόπτες (ToggleSwitchStyle) δεν έχουν δικό τους κείμενο· τους δίνουμε όνομα από την ετικέτα της ίδιας γραμμής
    // (πρώτο μη-κενό TextBlock σε κάποιον από τους 4 πρώτους γονείς), εκτός αν ο προγραμματιστής όρισε ήδη AutomationProperties.Name.
    static App()
    {
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.Primitives.ToggleButton), FrameworkElement.LoadedEvent, new RoutedEventHandler(NameToggleFromRowLabel));
    }

    // Περπατά το δέντρο ενός περιεχομένου και δίνει ετικέτα σε διακόπτες που ακόμα δεν έχουν (καλείται μετά την εμφάνιση καρτέλας/υποσελίδας).
    internal static void NameUnlabelledToggles(DependencyObject root)
    {
        void Walk(DependencyObject d)
        {
            for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = System.Windows.Media.VisualTreeHelper.GetChild(d, i);
                if (c is System.Windows.Controls.Primitives.ToggleButton tb) NameToggleFromRowLabel(tb, new RoutedEventArgs());
                Walk(c);
            }
        }
        Walk(root);
    }

    private static void NameToggleFromRowLabel(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Primitives.ToggleButton tb || tb is System.Windows.Controls.RadioButton) return;
        if (!string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(tb)) || tb.Content != null) return;
        if (System.Windows.Automation.AutomationProperties.GetLabeledBy(tb) != null) return;
        DependencyObject? cur = tb;
        for (var level = 0; level < 4 && cur != null; level++)
        {
            cur = System.Windows.Media.VisualTreeHelper.GetParent(cur);
            if (cur is System.Windows.Controls.ComboBox) return;   // εσωτερικό μέρος ComboBox
            if (cur is not System.Windows.Controls.Panel panel) continue;
            foreach (var child in panel.Children)
            {
                if (child is not UIElement ui || ReferenceEquals(ui, tb) || ui.IsAncestorOf(tb)) continue;
                var label = child as System.Windows.Controls.TextBlock ?? FirstTextBlock(ui);
                // LabeledBy: το όνομα διαβάζεται δυναμικά από το κείμενο της ετικέτας (έστω κι αν το binding γεμίσει αργότερα / αλλάξει η γλώσσα)
                if (label != null) { System.Windows.Automation.AutomationProperties.SetLabeledBy(tb, label); return; }
            }
        }
    }

    private static System.Windows.Controls.TextBlock? FirstTextBlock(DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (c is System.Windows.Controls.TextBlock tb && tb.Visibility == Visibility.Visible) return tb;
            var r = FirstTextBlock(c);
            if (r != null) return r;
        }
        return null;
    }

    private static System.Threading.Mutex? _singleInstanceMutex;
    private static System.Threading.Mutex? _introMutex;
    private static DateTime _lastErrorDialog = DateTime.MinValue;
    private readonly Services.RepeatedErrorFilter _errorRepeats = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Explicit worker mode takes precedence over an inherited test-host marker.
        // Never initialize the tray, timers, update or maintenance services.
        if (e.Args.Contains(Services.SmartHealthWorker.Mode))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Shutdown(Services.SmartHealthWorker.Run(e.Args));
            return;
        }
        // Το test assembly (βλ. TestIsolation.cs) δημιουργεί ένα App μόνο για να φορτώσει τα resources (Themes/Styles.xaml) - ΔΕΝ
        // πρέπει να τρέξει η κανονική εκκίνηση (tray, ενημερώσεις, single-instance mutex). Πριν, με ήδη τρέχον GearWin το
        // mutex έκανε το test App να κάνει Shutdown() και κάθε window test αποτύγχανε ("no HWND after Show()").
        if (Environment.GetEnvironmentVariable("GEARWIN_TEST_HOST") == "1") { ShutdownMode = ShutdownMode.OnExplicitShutdown; return; }
        // Installer-only playback, before main application startup or services.
        var intro = Array.IndexOf(e.Args, "--installer-intro");
        if (intro >= 0)
        {
            try
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                _introMutex = new System.Threading.Mutex(true, IntroWindow.RunningMutexName, out bool firstIntro);
                if (!firstIntro) { Shutdown(IntroWindow.Incomplete); return; }
                var introWindow = new IntroWindow(intro + 1 < e.Args.Length ? e.Args[intro + 1] : null);
                MainWindow = introWindow;
                introWindow.Closed += (_, _) => Shutdown(introWindow.Outcome);
                introWindow.Show();
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Installer intro startup: " + ex.GetType().Name); Shutdown(IntroWindow.Rejected); }
            return;
        }
        Services.ElevatedToolGate.Current.Ask = Services.ElevatedToolGate.AskInWindow;
        Services.PowerShellModulePath.RestrictForElevatedProcess();
        Services.CrashLogService.Install();

        // Headless tracked recovery, invoked by the installer's InitializeUninstall (βλ.
        // installer/OptimizerWpf.iss, TweakService.RestoreAllTrackedTweaks) - ρητό αίτημα χρήστη:
        // "επαναφορά όλων των ρυθμίσεων των windows στα προεπιλεγμένα αν το θέλει ο χρήστης" κατά την
        // απεγκατάσταση. Καμία οθόνη/παράθυρο - επαναφέρει ό,τι έχει καταγεγραμμένη προηγούμενη τιμή
        // και τερματίζει αμέσως, ΠΡΙΝ φορτωθεί οτιδήποτε άλλο (θέμα/γλώσσα/action log).
        // 6.9.7: ο installer (task «Εκκίνηση με τα Windows») γράφει το flag μέσω της ίδιας της εφαρμογής - όχι με κρυφό PowerShell script
        // 6.9.9: δοκιμή installer-e2e της ΠΡΑΓΜΑΤΙΚΗΣ διαδρομής ενημέρωσης (LaunchInstallerAfterExit) πάνω σε τρέχουσα εφαρμογή. Μόνο σε GitHub runner
        // (GITHUB_ACTIONS=true) και μόνο για αρχείο μέσα στον προστατευμένο φάκελο ενημέρωσης (εγγράψιμος μόνο από admin) - όχι gadget ανύψωσης.
        var e2eIdx = Array.IndexOf(e.Args, "--e2e-self-update");
        if (e2eIdx >= 0 && e2eIdx + 2 < e.Args.Length && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
        {
            var file = System.IO.Path.GetFullPath(e.Args[e2eIdx + 1]);
            if (file.StartsWith(System.IO.Path.GetFullPath(Services.SelfUpdateService.UpdateDir) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(file))
            {
                Services.SelfUpdateService.LaunchCiFixture(file, e.Args[e2eIdx + 2]);
                // όπως η πραγματική ροή, η εφαρμογή μένει ζωντανή λίγο: ο installer πρέπει να τη βρει και να την κλείσει ο ίδιος
                var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(180) };
                t.Tick += (_, _) => Shutdown();
                t.Start();
                return;
            }
        }

        if (e.Args.Contains("--enable-tray-autostart"))
        {
            try { Services.AppSettingsService.Current.LaunchWithWindowsToTray = true; Services.AppSettingsService.Save(); } catch { }
            Shutdown();
            return;
        }

        if (e.Args.Contains("--reset-tweaks"))
        {
            int exitCode = 1;
            try
            {
                // Same cross-process maintenance exclusion as ordinary mutations.
                using var lease = Services.CoreProcessLease.TryAcquire(Services.CoreProcessLease.Name);
                if (lease != null)
                {
                    var outcome = Services.TweakService.RestoreAllTrackedTweaksWithEvidence();
                    exitCode = outcome.Complete ? 0 : 1;
                    System.Diagnostics.Trace.TraceInformation("Tracked recovery: restored=" + outcome.Restored +
                        ", unresolved=" + outcome.Unresolved);
                }
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Tracked recovery failed: " + ex.GetType().Name); }
            Shutdown(exitCode);
            return;
        }

        // ΝΕΟ - roadmap "Προγραμματισμένη συντήρηση" - καλείται ΜΟΝΟ από την εβδομαδιαία εργασία του
        // Task Scheduler που δημιουργεί/αφαιρεί το AdvancedToolsService.SetScheduledMaintenanceAsync
        // (βλ. OptimizationView) - ίδιο μοτίβο headless-run με το --reset-tweaks παραπάνω, καμία οθόνη.
        if (e.Args.Contains("--auto-maintenance"))
        {
            int exitCode;
            try { exitCode = Services.AdvancedToolsService.RunScheduledMaintenance(); }
            catch { exitCode = 1; }
            Shutdown(exitCode);
            return;
        }

        // Νυχτερινές ενημερώσεις εφαρμογών (Task Scheduler, βλ. AutoUpdateService) - headless, καμία οθόνη.
        if (e.Args.Contains("--auto-updates"))
        {
            _ = Services.AutoUpdateService.RunAsync().ContinueWith(_ => Dispatcher.Invoke(Shutdown));
            return;
        }

        // ΝΕΟ (GEARWIN.MD, ρητό αίτημα χρήστη: "κάνε τον πίνακα ελέγχου που είναι το κύριο παράθυρο
        // της εφαρμογής & βλέπουμε") - πιλοτικό WPF-UI "Πίνακας Ελέγχου" (Views/DashboardPreviewWindow),
        // ΔΕΝ αντικαθιστά το MainWindow - ανοίγει μόνο με αυτό το όρισμα, πριν το single-instance mutex
        // (ίδιο σκεπτικό με τα headless modes παραπάνω: δεν πρέπει να εμποδίζεται από ή να εμποδίζει μια
        // ήδη τρέχουσα κανονική διεργασία GearWin). Καμία αλληλεπίδραση με tray/splash/update-checks.
        if (e.Args.Contains("--dashboard-preview"))
        {
            // The preview looks up theme brushes (AccentBrush) that exist only once the theme is applied.
            ThemeManager.LoadPersisted();
            Services.LanguageService.LoadPersisted();
            var preview = new Views.DashboardPreviewWindow();
            MainWindow = preview;
            preview.Show();
            return;
        }

        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "η εφαρμογή κρασάρει και κλείνει" σε μια σάρωση) - χωρίς αυτόν
        // τον global handler, ΚΑΘΕ μη-χειρισμένη εξαίρεση σε async void event handler (το μοτίβο που
        // χρησιμοποιείται σχεδόν παντού στην εφαρμογή για Click handlers) τερματίζει ΣΙΩΠΗΛΑ ολόκληρη
        // την εφαρμογή - προεπιλεγμένη συμπεριφορά του WPF. Τώρα δείχνεται ένα μήνυμα σφάλματος και η
        // εφαρμογή συνεχίζει να τρέχει αντί να κλείνει απότομα.
        // Single-instance: η αυτόματη εκκίνηση με τα Windows (--tray) + μια χειροκίνητη εκκίνηση έδιναν ΔΥΟ
        // διεργασίες — διπλά tray icons, διπλά timers/ειδοποιήσεις, και σύγκρουση στο ETW "NT Kernel Logger".
        // Τα headless modes παραπάνω (--reset-tweaks/--auto-maintenance) δεν επηρεάζονται — έχουν ήδη επιστρέψει.
        try
        {
            if (!IntroWindow.WaitWhilePlaying(TimeSpan.FromSeconds(30)))
            {
                System.Diagnostics.Trace.TraceWarning("Installer intro still active; application start deferred.");
                Shutdown(IntroWindow.Incomplete);
                return;
            }
        }
        catch (UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Installer intro gate unavailable.");
            Shutdown(IntroWindow.Rejected);
            return;
        }
        _singleInstanceMutex = new System.Threading.Mutex(true, @"Local\GearWin.SingleInstance", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            // Ένα exception μέσα σε timer tick (π.χ. το 1s refresh της Αρχικής) επαναλαμβάνεται σε κάθε tick —
            // χωρίς όριο ο χρήστης έβλεπε ατέλειωτη αλληλουχία modal διαλόγων. Ένας διάλογος ανά 30s.
            // Every distinct error reaches the log; only the dialog is rate limited.
            if (_errorRepeats.ShouldLog(args.Exception, DateTime.UtcNow))
                Services.CrashLogService.Write("Dispatcher unhandled", args.Exception);
            if ((DateTime.Now - _lastErrorDialog).TotalSeconds < 30) { args.Handled = true; return; }
            _lastErrorDialog = DateTime.Now;
            ThemedMessageBox.Show($"{Services.LanguageService.T("App_UnhandledErrorPrefix")}{args.Exception.Message}{Services.LanguageService.T("App_UnhandledErrorSuffix")}",
                Services.LanguageService.T("App_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
        // Applies the persisted (or default) theme's brushes BEFORE MainWindow is constructed, so
        // every DynamicResource binding in its XAML already has a real value on the very first
        // frame instead of resolving to nothing until the first theme change.
        ThemeManager.LoadPersisted();
        Services.VisualMotion.Attach(this);
        Services.LanguageService.LoadPersisted();
        Services.ActionLogService.EnsureStarted();

        // ΝΕΟ - roadmap "Αυτόματο Gaming Mode" - ξεκινά ΜΟΝΟ αν ο χρήστης το έχει ενεργοποιήσει
        // ρητά (Βελτιστοποίηση), σταματά καθαρά στο κλείσιμο της εφαρμογής (επαναφέρει Gaming Mode
        // αν ήταν ενεργό αυτόματα, ώστε να μη μείνει "κολλημένο" μετά το κλείσιμο).


        // ΝΕΟ - roadmap "Κίνηση δικτύου ανά εφαρμογή" (v4.3.5) - δίχτυ ασφαλείας. Το NetworkView ήδη
        // σταματά το ETW session στο Unloaded (αλλαγή καρτέλας), αλλά αν ο χρήστης κλείσει ΟΛΟΚΛΗΡΗ
        // την εφαρμογή ενώ βρίσκεται ακόμα στην καρτέλα Δίκτυο με ενεργή παρακολούθηση, αυτό εδώ
        // εγγυάται ότι το system-wide "NT Kernel Logger" session ΔΕΝ θα μείνει "κολλημένο" ανοιχτό
        // μετά το κλείσιμο (θα χρειαζόταν χειροκίνητο `logman stop "NT Kernel Logger" -ets`).
        Exit += (_, _) => Services.NetworkTrafficService.Stop();

        // ΝΕΟ - "πρώτη κουρτίνα" οδηγού χρήσης (ρητό αίτημα χρήστη: "κουρτίνα με tutorial στο πρώτο
        // ανοιγμα της εφαρμογης... πριν το γραφικό με το λογότυπο") - εμφανίζεται ΠΡΙΝ καν δημιουργηθεί
        // το MainWindow/SplashWindow, ΜΟΝΟ όσο δεν έχει ξαναδειχθεί (AppSettings.HasSeenOnboarding).
        // ShowDialog() μπλοκάρει εδώ μέχρι ο χρήστης να πατήσει Ξεκινήστε/Παράλειψη/κλείσιμο - βλ.
        // Views/OnboardingWindow.xaml(.cs). Ο χρήστης μπορεί να το ξαναδεί αργότερα από τη Βοήθεια.
        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε, με screenshot: "Cannot set Owner property to a Window that has
        // not been shown previously") - το ΠΡΟΕΠΙΛΕΓΜΕΝΟ ShutdownMode (OnLastWindowClose) σημαίνει ότι
        // το κλείσιμο του OnboardingWindow (μέσω Παράλειψη/Ξεκινήστε) πυροδοτεί ΑΥΤΟΜΑΤΟ Application
        // shutdown ΑΚΡΙΒΩΣ επειδή, σε πρώτη εκκίνηση, είναι το ΜΟΝΑΔΙΚΟ ανοιχτό παράθυρο τη στιγμή που
        // κλείνει (το MainWindow δεν έχει δημιουργηθεί ακόμα) - ο εσωτερικός μηχανισμός shutdown του
        // WPF παρεμβαίνει στη μέση της αμέσως επόμενης δημιουργίας MainWindow/SplashWindow, με
        // αποτέλεσμα το Owner=main του SplashWindow να αποτυγχάνει. OnExplicitShutdown ΜΟΝΟ γύρω από
        // αυτό το ένα ShowDialog() εμποδίζει το "τελευταίο παράθυρο έκλεισε" να μετρήσει καθόλου εδώ -
        // επαναφέρεται αμέσως μετά, πριν δημιουργηθεί το πραγματικό MainWindow.
        // ΔΙΟΡΘΩΣΗ (εντοπίστηκε κατά τον έλεγχο του "δεν γίνεται έλεγχος ενημερώσεων/balloon tip στην
        // αυτόματη εκκίνηση" - σχετικό αλλά ξεχωριστό bug) - αυτός ο έλεγχος έτρεχε ΠΡΙΝ το "--tray"
        // παρακάτω, άρα σε ΠΡΩΤΗ αυτόματη εκκίνηση με τα Windows (π.χ. μόλις ενεργοποιηθεί το "Εκκίνηση
        // με τα Windows" task στον installer) θα εμφανιζόταν ολόκληρος ο οδηγός καλωσορίσματος αντί για
        // σιωπηλή εκκίνηση στο tray - μπλοκάρει ΚΑΙ όλο τον υπόλοιπο κώδικα παρακάτω (tray icon, έλεγχος
        // ενημερώσεων) μέχρι να κλείσει, κάτι που ο χρήστης δεν θα περίμενε/πρόσεχε σε μια σιωπηλή
        // εκκίνηση. Η κουρτίνα παραμένει διαθέσιμη αργότερα από τη Βοήθεια - δεν χάνεται τίποτα.
        // 6.9.1: ο «οδηγός χρήσης» (παλιό OnboardingWindow) συγχωνεύθηκε με τον οδηγό καλωσορίσματος - στην πρώτη εκκίνηση τον δείχνει ο
        // StartupGuideCoordinator μετά την κουρτίνα εκκίνησης (το store είναι κενό), όχι πριν το κύριο παράθυρο.
        var onboardingShown = false;

        // ΝΕΟ - ROADMAP.md REQ-570-02/12 (ρητό αίτημα χρήστη: "εκκίνηση εφαρμογής με τα windows στο
        // tray" + "όταν ανοίγει η εφαρμογή αυτόματα στο tray να γίνεται έλεγχος ενημερώσεων για να
        // εμφανίζεται αμέσως μήνυμα balloon") - βλ. Views/AppearanceSettingsWindow's "Ρυθμίσεις" tab +
        // Services/SystemService.SetLaunchWithWindowsToTray (εγγράφει αυτό ακριβώς το όρισμα στο
        // registry Run key).
        var startToTray = e.Args.Contains("--tray");

        // Χειροκίνητη εκκίνηση (αντί για StartupUri) - χρειάζεται το MainWindow ήδη Show()-αρισμένο
        // (με πραγματικό Left/Top/ActualWidth/ActualHeight) ΠΡΙΝ δημιουργηθεί η οθόνη εκκίνησης, ώστε
        // η SplashWindow να μπορεί να καλύψει ΑΚΡΙΒΩΣ τα ίδια όρια και αργότερα να διαβάσει τη θέση
        // του πραγματικού γραναζιού (TitleGearBorder) για το εφέ "προσγείωσης" - βλ. SplashWindow.
        // ΔΙΟΡΘΩΣΗ - όταν ξεκινά με --tray, ΔΕΝ εμφανίζεται καθόλου το κύριο παράθυρο/η οθόνη
        // εκκίνησης (θα ήταν παράλογο ένα εφέ "προσγείωσης" προς ένα παράθυρο που δεν φαίνεται ποτέ) -
        // Hide() σε ένα ποτέ-μη-Show()-αρισμένο Window είναι ασφαλές στο WPF, ίδιο μοτίβο με κάθε
        // "ξεκίνα ελαχιστοποιημένο στο tray" εφαρμογή.
        var main = new MainWindow(deferInitialPage: startToTray);
        MainWindow = main;
        if (startToTray)
        {
            main.Hide();
        }
        else
        {
            main.Show();
            // Both paths retain the same existing startup guide; reduced motion has no artificial hold.
            void ContinueStartup() => main.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (main.IsLoaded && !main.Dispatcher.HasShutdownStarted)
                    Views.StartupGuideCoordinator.RunAtStartup(main, onboardingShown);
            }));
            if (Services.VisualMotion.IsAllowed)
            {
                // Activate the owned splash only when GearWin already has focus; otherwise leave the foreground app alone.
                var splash = new Views.SplashWindow(main) { Owner = main, ShowActivated = main.IsActive };
                splash.Closed += (_, _) => ContinueStartup();
                splash.Show();
            }
            else ContinueStartup();
        }

        // ΝΕΟ - roadmap "Mini widget / system tray live view" - ενεργό όσο τρέχει η εφαρμογή.
        Exit += (_, _) => Services.GearWinCore.Stop();
        Services.TrayIconService.Start(main);
        Exit += (_, _) => Services.TrayIconService.Stop();

        // ΝΕΟ - ρητό αίτημα χρήστη: ειδοποιήσεις τύπου Windows πάνω από τη γραμμή εργασιών όταν
        // υπάρχουν διαθέσιμες ενημερώσεις εφαρμογών/οδηγών, ακόμα κι όταν η εφαρμογή είναι
        // ελαχιστοποιημένη στο tray - βλ. Services/UpdateNotificationService.cs. Μετά το
        // TrayIconService.Start παραπάνω, αφού το ShowUpdateBalloon χρειάζεται το NotifyIcon έτοιμο.
        Services.PerformanceProfileService.LogStartup();
        Services.PerformanceProfileService.StartGovernor();
        Exit += (_, _) => Services.PerformanceProfileService.StopGovernor();
        Exit += (_, _) => Services.SensorService.Close();
        Exit += (_, _) => Services.SharedTelemetryService.Stop();

        Services.ClipboardManagerService.HotkeyPressed += () =>
        {
            main.Dispatcher.Invoke(() => Views.ClipboardHistoryWindow.ShowFor());
        };
        // One preference-driven lifecycle, deferred until the initial shell can render.
        main.Dispatcher.BeginInvoke(new Action(() =>
        {
            Services.CoreFeatureLifecycle.Start(main);
            if (Services.AppSettingsService.Current.LaunchWithWindowsToTray)
                _ = Services.SystemService.EnsureLaunchTaskAsync();
        }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Exit += (_, _) => Services.CoreFeatureLifecycle.Stop();
        Exit += (_, _) => Services.GameOverlayService.Shutdown();
        Services.SystemLifecycleService.Start(this);
        Exit += (_, _) => Services.SystemLifecycleService.Stop();
    }
}

