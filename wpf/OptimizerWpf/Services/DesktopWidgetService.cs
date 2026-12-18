namespace OptimizerWpf.Services
{
    // ΝΕΟ - roadmap "Widget επιφάνειας εργασίας" - διαχειρίζεται το ΜΟΝΑΔΙΚΟ instance του
    // Views.DesktopWidgetWindow (ίδιο μοτίβο singleton-window με το TrayIconService's TrayPopupWindow,
    // απλά εδώ το παράθυρο παραμένει ανοιχτό αντί να κλείνει αυτόματα). Καλείται από το App.xaml.cs
    // στην εκκίνηση (αν το AppSettings.DesktopWidgetEnabled είναι true) και από το checkbox στο
    // AppearanceSettingsWindow όποτε ο χρήστης το ενεργοποιεί/απενεργοποιεί ζωντανά.
    public static class DesktopWidgetService
    {
        private static Views.DesktopWidgetWindow? _window;

        public static bool IsRunning => _window != null;

        public static void Start()
        {
            if (_window != null) return;
            if (!AppSettingsService.Current.DesktopWidgetEnabled) return;
            var window = new Views.DesktopWidgetWindow();
            _window = window;
            window.Closed += (_, _) => { if (ReferenceEquals(_window, window)) _window = null; };
            try { window.Show(); }
            catch
            {
                if (ReferenceEquals(_window, window)) _window = null;
                try { window.Close(); } catch { }
                throw;
            }
        }

        // persistDisabled=true όταν ο χρήστης κλείνει το widget ΑΠΕΥΘΕΙΑΣ από το δικό του κουμπί ✕
        // (πρέπει να θυμάται "μη το ξανανοίξεις στην επόμενη εκκίνηση" - βλ. AppSettings.
        // DesktopWidgetEnabled). false όταν σταματά απλώς επειδή κλείνει ολόκληρη η εφαρμογή
        // (Exit handler στο App.xaml.cs) - καμία ανάγκη να αγγίξει τη ρύθμιση εκεί.
        public static void Stop(bool persistDisabled = false)
        {
            // Persist disabled preference together with position in Window_Closing,
            // not two separate durable settings writes for one close.
            if (persistDisabled) AppSettingsService.Current.DesktopWidgetEnabled = false;
            var window = _window;
            if (window != null) window.Close();
            else if (persistDisabled) AppSettingsService.Save();
            _window = null;
        }
    }
}
