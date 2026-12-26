using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Forms;
using OptimizerWpf.Views;

namespace OptimizerWpf.Services
{
    // ΝΕΟ - roadmap "Mini widget / system tray live view": εικονίδιο στην περιοχή ειδοποιήσεων
    // ενεργό όσο τρέχει η εφαρμογή (ανεξάρτητα αν το κύριο παράθυρο είναι ανοιχτό/ελαχιστοποιημένο) -
    // αριστερό κλικ δείχνει ένα μικρό, ζωντανό popup (CPU/RAM/Δίκτυο) ΧΩΡΙΣ να χρειάζεται άνοιγμα
    // ολόκληρου του κύριου παραθύρου, διπλό κλικ επαναφέρει το κύριο παράθυρο. Το
    // System.Windows.Forms.NotifyIcon παραμένει το μόνο διαθέσιμο API για tray icon σε WPF - καμία
    // καθαρή WPF εναλλακτική υπάρχει, βλ. σχόλιο στο .csproj's UseWindowsForms.
    public static class TrayIconService
    {
        private static NotifyIcon? _icon;
        private static System.Drawing.Icon? _ownedIcon;
        private static ContextMenuStrip? _menu;
        private static TrayPopupWindow? _popup;
        private static DateTime _popupClosedAt = DateTime.MinValue;
        private static Window? _mainWindow;
        private static ToolStripMenuItem? _widgetMenuItem;
        private static ToolStripMenuItem? _quickCleanMenuItem;
        private static ToolStripMenuItem? _openMainItem;
        private static ToolStripMenuItem? _healthCheckItem;
        private static ToolStripMenuItem? _clipboardHistoryItem;
        private static ToolStripMenuItem? _exitItem;

        // ΝΕΟ - ρητό αίτημα χρήστη: "όταν κλείνω το παράθυρο κλείνει και το tray" - το MainWindow's
        // Window_Closing (βλ. MainWindow.xaml.cs) πλέον ακυρώνει το κλείσιμο (minimize-to-tray) εκτός
        // αν αυτή η σημαία είναι true - ορίζεται ΑΠΟΚΛΕΙΣΤΙΚΑ εδώ, αμέσως πριν το πραγματικό
        // Application.Current.Shutdown() στο "Έξοδος" του tray μενού.
        public static bool IsExiting { get; private set; }

        // Πραγματική έξοδος (το X του παραθύρου απλώς κρύβει στο tray) - tray μενού ΚΑΙ κλασικό μενού.
        internal static bool TryExitForUpdate(Action launch)
        {
            if (IsExiting || !GearWinCore.TryLaunchAndStop(launch)) return false;
            IsExiting = true;
            System.Windows.Application.Current.Shutdown();
            return true;
        }

        public static void ExitApplication()
        {
            if (!GearWinCore.TryStopWhenSafe())
            {
                var message = LanguageService.T("Tray_ExitBusy");
                StatusService.ReportKey("Tray_ExitBusy");
                ShowNotificationBalloon("GearWin", message);
                return;
            }
            IsExiting = true;
            System.Windows.Application.Current.Shutdown();
        }

        // ΝΕΟ - ρητό αίτημα χρήστη: "εμπλούτισε το tray με συντομεύσεις σημαντικών λειτουργιών" - το
        // μενού περιείχε μόνο "Άνοιγμα/Έξοδος". Προστέθηκαν 3 πραγματικές συντομεύσεις που δεν
        // χρειάζονται άνοιγμα ολόκληρου του κύριου παραθύρου: Γρήγορος Καθαρισμός (τρέχει απευθείας τα
        // ΑΣΦΑΛΗ/recommended στοιχεία του ήδη υπάρχοντος QuickCleanService, με ένδειξη σε εξέλιξη +
        // balloon tip με το αποτέλεσμα), Πλήρης Έλεγχος Υγείας (ανοίγει απευθείας το
        // HealthCheckWindow, ίδιο παράθυρο με αυτό της Αρχικής), και εναλλαγή του Widget Επιφάνειας
        // Εργασίας (βλ. DesktopWidgetService) - checkable item, η κατάσταση ξαναδιαβάζεται σε κάθε
        // Opening του μενού ώστε να παραμένει σωστή ακόμα κι αν το widget κλείσει από το δικό του
        // κουμπί ✕ ή από τις Ρυθμίσεις Εμφάνισης.
        public static void Start(Window mainWindow)
        {
            mainWindow.Dispatcher.VerifyAccess();
            if (_icon != null) return;
            IsExiting = false;
            _mainWindow = mainWindow;
            _ownedIcon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);

            var menu = _menu = new ContextMenuStrip();
            _openMainItem = new ToolStripMenuItem(LanguageService.T("Tray_OpenMain"), null, (_, _) => RestoreMainWindow());
            menu.Items.Add(_openMainItem);
            menu.Items.Add(new ToolStripSeparator());
            _quickCleanMenuItem = new ToolStripMenuItem(LanguageService.T("Tray_QuickClean"), null, async (_, _) => await RunQuickCleanAsync());
            menu.Items.Add(_quickCleanMenuItem);
            _healthCheckItem = new ToolStripMenuItem(LanguageService.T("HealthCheck_Title"), null, (_, _) => new HealthCheckWindow().Show());
            menu.Items.Add(_healthCheckItem);
            // ΝΕΟ - ρητό αίτημα χρήστη: "θα είναι χρηστικό εκεί ή να έχει δικό του ξεχωριστό μενού" -
            // και τα δύο: κύρια πρόσβαση μέσω global hotkey (Win+Shift+V, βλ. App.xaml.cs), ΚΑΙ εδώ ως
            // εναλλακτική για όποιον προτιμά το ποντίκι.
            _clipboardHistoryItem = new ToolStripMenuItem(LanguageService.T("Clipboard_Title"), null, (_, _) => mainWindow.Dispatcher.Invoke(() => Views.ClipboardHistoryWindow.ShowFor()));
            menu.Items.Add(_clipboardHistoryItem);
            _guideItem = new ToolStripMenuItem(LanguageService.T("Guide_MenuItem"), null, (_, _) => ShowFromTray(m => Views.StartupGuideCoordinator.ShowWelcome(m)));
            menu.Items.Add(_guideItem);
            _suiteItem = new ToolStripMenuItem(LanguageService.T("Suite_Title"), null, (_, _) => ShowFromTray(m => Views.StartupGuideCoordinator.ShowSuite(m)));
            menu.Items.Add(_suiteItem);
            _widgetMenuItem = new ToolStripMenuItem(LanguageService.T("Appr_DesktopWidget"), null, (_, _) => ToggleWidget());
            menu.Items.Add(_widgetMenuItem);
            menu.Items.Add(new ToolStripSeparator());
            _exitItem = new ToolStripMenuItem(LanguageService.T("Tray_Exit"), null, (_, _) => ExitApplication());
            menu.Items.Add(_exitItem);
            menu.Opening += (_, _) => _widgetMenuItem!.Checked = DesktopWidgetService.IsRunning;

            _icon = new NotifyIcon
            {
                Icon = _ownedIcon,
                Text = "GearWin - Complete PC Care",
                Visible = true,
                ContextMenuStrip = menu,
            };
            _icon.MouseClick += (_, args) => { if (args.Button == MouseButtons.Left) TogglePopup(); };
            _icon.DoubleClick += (_, _) => RestoreMainWindow();
            // ΝΕΟ - ρητό αίτημα χρήστη: κλικ πάνω στην ειδοποίηση ενημερώσεων (βλ. ShowUpdateBalloon
            // παρακάτω) εκτελεί ό,τι ενέργεια όρισε ο καλών (π.χ. άνοιγμα της καρτέλας Βελτιστοποίηση
            // για ενημερώσεις εφαρμογών/οδηγών, ή απευθείας οι Ρυθμίσεις Windows Update για τις OS
            // ενημερώσεις - βλ. UpdateNotificationService.RunCheckAsync).
            _icon.BalloonTipClicked += (_, _) =>
            {
                var action = _balloonClickAction;
                _balloonClickAction = null;
                action?.Invoke();
            };
            _icon.BalloonTipClosed += (_, _) => _balloonClickAction = null;

            // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "κάποια elements μένουν στην προηγούμενη γλώσσα μέχρι το
            // κλείσιμο και άνοιγμα ξανά") - το ContextMenuStrip είναι WinForms, εντελώς έξω από τον
            // μηχανισμό live-binding του WPF (TrExtension/LanguageService.Instance indexer) - το κείμενο
            // κάθε στοιχείου οριζόταν ΜΙΑ φορά εδώ και ποτέ δεν ξαναδιαβαζόταν. Τώρα εγγράφεται στο
            // LanguageService.Changed ώστε να ενημερώνεται ζωντανά, ίδιο πνεύμα με το SidebarNav.
            LanguageService.Changed += ApplyLanguage;
        }

        private static ToolStripMenuItem? _guideItem, _suiteItem;

        // Φέρνει το κύριο παράθυρο μπροστά και ανοίγει μετά την κουρτίνα (ο οδηγός/η σουίτα καλύπτουν το κύριο παράθυρο).
        private static void ShowFromTray(Action<MainWindow> show)
        {
            if (_mainWindow is not MainWindow m) return;
            m.Dispatcher.Invoke(() =>
            {
                RestoreMainWindow();
                m.Dispatcher.BeginInvoke(new Action(() => show(m)), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            });
        }

        private static void ApplyLanguage()
        {
            if (_guideItem != null) _guideItem.Text = LanguageService.T("Guide_MenuItem");
            if (_suiteItem != null) _suiteItem.Text = LanguageService.T("Suite_Title");
            if (_openMainItem != null) _openMainItem.Text = LanguageService.T("Tray_OpenMain");
            if (_quickCleanMenuItem != null) _quickCleanMenuItem.Text = LanguageService.T("Tray_QuickClean");
            if (_healthCheckItem != null) _healthCheckItem.Text = LanguageService.T("HealthCheck_Title");
            if (_clipboardHistoryItem != null) _clipboardHistoryItem.Text = LanguageService.T("Clipboard_Title");
            if (_widgetMenuItem != null) _widgetMenuItem.Text = LanguageService.T("Appr_DesktopWidget");
            if (_exitItem != null) _exitItem.Text = LanguageService.T("Tray_Exit");
        }

        private static void ToggleWidget()
        {
            AppSettingsService.Current.DesktopWidgetEnabled = !DesktopWidgetService.IsRunning;
            AppSettingsService.Save();
            CoreFeatureLifecycle.Apply();
        }

        private static async System.Threading.Tasks.Task RunQuickCleanAsync()
        {
            var item = _quickCleanMenuItem;
            var icon = _icon;
            if (item == null || icon == null || !item.Enabled) return;
            item.Enabled = false;
            icon.Text = SafeTooltip(LanguageService.T("Tray_QuickCleanRunning"));
            try
            {
                var freed = await SystemMaintenanceService.QuickCleanAsync();
                if (!ReferenceEquals(icon, _icon)) return;
                icon.ShowBalloonTip(4000, "GearWin - Complete PC Care",
                    $"{LanguageService.T("Tray_QuickCleanDonePrefix")}{QuickCleanService.FormatSize(freed)}", ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                if (ReferenceEquals(icon, _icon))
                    icon.ShowBalloonTip(4000, "GearWin - Complete PC Care",
                        ex.Message, ToolTipIcon.Warning);
            }
            finally
            {
                if (ReferenceEquals(icon, _icon) && ReferenceEquals(item, _quickCleanMenuItem))
                {
                    icon.Text = "GearWin - Complete PC Care";
                    item.Enabled = true;
                }
            }
        }

        // ΝΕΟ - ρητό αίτημα χρήστη: "όταν υπάρχουν updates σε εφαρμογές να εμφανίζεται παράθυρο πάνω
        // από την taskbar (όπως στα windows 10/11)... το ίδιο και για τους οδηγούς" - καλείται από το
        // UpdateNotificationService (ενημερώσεις εφαρμογών/οδηγών/Windows, ΚΑΙ πλέον χαμηλός χώρος
        // δίσκου - roadmap ιδέα #4, ίδιο μηχανισμό). Το NotifyIcon.ShowBalloonTip αποδίδεται από τα
        // ίδια τα Windows 10/11 ως πραγματικό toast της περιοχής ειδοποιήσεων (πάνω από τη γραμμή
        // εργασιών), ΟΧΙ η παλιά "balloon" εμφάνιση - λειτουργεί ανεξάρτητα από το αν το κύριο
        // παράθυρο είναι ελαχιστοποιημένο/κρυμμένο στο tray, αφού το NotifyIcon παραμένει πάντα ενεργό.
        // onClick=null πέφτει πίσω στο άνοιγμα της καρτέλας Βελτιστοποίηση (προεπιλογή αρχικά για
        // εφαρμογές/οδηγούς, το όνομα της μεθόδου έμεινε γενικό μόλις προστέθηκε η ειδοποίηση δίσκου).
        private static Action? _balloonClickAction;
#if OPSIS_NOTIFICATION_CANDIDATE
        private static SharedNotificationSession? _notifications;

        internal static bool TryShowSharedReleaseNotification(ReleaseCheckOutcome outcome, OncePerVersionStore store)
        {
            if (IsExiting || _icon is null || _ownedIcon is null || outcome.Latest is null) return false;
            _notifications ??= new SharedNotificationSession();
            return _notifications.PresentRelease(outcome, store, _ownedIcon,
                (message, action) => TryShowNativeNotification(message, action));
        }

        private static bool TryShowNativeNotification(Opsis.UI.NotificationMessage message, Action action)
        {
            if (IsExiting || _icon is null || !_icon.Visible) return false;
            var previous = _balloonClickAction;
            _balloonClickAction = action;
            try
            {
                if (Opsis.UI.WindowsBalloon.TryShow(_icon, message)) return true;
                _balloonClickAction = previous;
                return false;
            }
            catch { _balloonClickAction = previous; throw; }
        }
#endif

        internal static string SafeTooltip(string value) => value.Length <= 63 ? value :
            value[..(char.IsHighSurrogate(value[62]) ? 62 : 63)];

        public static void ShowNotificationBalloon(string title, string text, Action? onClick = null)
            => TryShowNotificationBalloon(title, text, onClick);

        // Accepted submission does not guarantee Windows displayed it.
        internal static bool TryShowNotificationBalloon(string title, string text, Action? onClick = null)
        {
#if OPSIS_NOTIFICATION_CANDIDATE
            return TryShowNativeNotification(new Opsis.UI.NotificationMessage("legacy-native", title, text),
                onClick ?? (() => OpenTab("Bloatware#0")));
#else
            if (_icon == null || !_icon.Visible) return false;
            _balloonClickAction = onClick ?? (() => OpenTab("Bloatware#0"));
            _icon.ShowBalloonTip(8000, title, text, ToolTipIcon.Info);
            return true;
#endif
        }

        // ΝΕΟ - βοηθητική μέθοδος: επαναφέρει το κύριο παράθυρο και επιλέγει την καρτέλα tag -
        // εξήχθη από το προεπιλεγμένο onClick παραπάνω ώστε να την ξαναχρησιμοποιεί ΚΑΙ το
        // UpdateNotificationService.CheckLowDiskSpace (ανοίγει τον Καθαρισμό αντί για τις Ενημερώσεις).
        // Άνοιγμα των Ρυθμίσεων (πρώτη καρτέλα, όπου βρίσκεται η Ενημέρωση GearWin) - κλικ στην ειδοποίηση νέας έκδοσης.
        public static void OpenSettings()
        {
            RestoreMainWindow();
            new Views.AppearanceSettingsWindow(0) { Owner = _mainWindow }.ShowDialog();
        }

        public static void OpenTab(string tag)
        {
            RestoreMainWindow();
            (_mainWindow as MainWindow)?.SelectTab(tag);
        }

        private static void TogglePopup()
        {
            if (IsExiting || _icon is null || _mainWindow is null) return;

            // WPF can dispatch Closed synchronously during Show/Close/activation.
            // Keep a stable local reference and let only its own Closed handler clear ownership.
            if (_popup is { } existing)
            {
                if (existing.IsVisible) existing.Close();
                return;
            }

            // Το κλικ στο tray icon αφαιρεί το focus από το popup → Window_Deactivated το κλείνει ΠΡΙΝ φτάσει το MouseClick,
            // οπότε το ίδιο κλικ το ξανάνοιγε αμέσως (άνοιγε/έκλεινε σε βρόχο αντί να κλείνει). Αγνοούμε κλικ αμέσως μετά το κλείσιμο.
            if ((DateTime.UtcNow - _popupClosedAt).TotalMilliseconds < 400) return;

            var popup = new TrayPopupWindow();
            _popup = popup;
            popup.Closed += (_, _) =>
            {
                if (!ReferenceEquals(_popup, popup)) return;
                _popup = null;
                _popupClosedAt = DateTime.UtcNow;
            };
            popup.Show();
            // Show may synchronously trigger Deactivated -> Close -> Closed.
            // Do not activate a closed window or one no longer owned by this service.
            if (ReferenceEquals(_popup, popup) && popup.IsVisible)
                popup.Activate();
        }

        private static void RestoreMainWindow()
        {
            if (_mainWindow == null) return;
            _mainWindow.Show();
            _mainWindow.WindowState = WindowState.Normal;
            _mainWindow.Activate();
        }

        public static void Stop()
        {
            LanguageService.Changed -= ApplyLanguage;
            var popup = _popup;
            var icon = _icon;
            var menu = _menu;
            var image = _ownedIcon;
            _popup = null;
            _icon = null;
            _menu = null;
            _ownedIcon = null;
            _mainWindow = null;
            _balloonClickAction = null;
            _widgetMenuItem = _quickCleanMenuItem = _openMainItem = _healthCheckItem =
                _clipboardHistoryItem = _exitItem = _guideItem = _suiteItem = null;
            try
            {
#if OPSIS_NOTIFICATION_CANDIDATE
                var notifications = _notifications;
                _notifications = null;
                try { notifications?.Dispose(); }
                finally { popup?.Close(); }
#else
                popup?.Close();
#endif
            }
            catch (InvalidOperationException) { }
            finally
            {
                try
                {
                    if (icon != null) { icon.Visible = false; icon.ContextMenuStrip = null; icon.Dispose(); }
                }
                finally
                {
                    try { menu?.Dispose(); }
                    finally { image?.Dispose(); }
                }
            }
        }
    }
}
