using System;

namespace OptimizerWpf.Services
{
    // ΝΕΟ - roadmap "ενοποίηση Ενημερώσεων" (ρητό αίτημα χρήστη) - οι ενημερώσεις drivers/εφαρμογών/
    // Windows Update ζούσαν σε 3 ασύνδετα σημεία (Βελτιστοποίηση x2, Προχωρημένα Εργαλεία) χωρίς καμία
    // συνολική εικόνα. Αυτό ΔΕΝ αντικαθιστά καμία από τις 3 υπάρχουσες οθόνες σάρωσης (παραμένουν όπως
    // ήταν) - είναι απλώς μια κοινόχρηστη, session-lifetime cache των ΤΕΛΕΥΤΑΙΩΝ γνωστών αποτελεσμάτων,
    // ώστε η Αρχική να δείχνει ένα άμεσο στιγμιότυπο ("3 drivers, 7 εφαρμογές") χωρίς να χρειάζεται να
    // ξανατρέξει τις (αργές) σαρώσεις μόνη της. Null = "δεν έχει τρέξει ακόμα σάρωση σε αυτή τη
    // συνεδρία" (εμφανίζεται ρητά ως "—", ΟΧΙ ψευδές 0 - ίδιο πνεύμα ειλικρίνειας με το
    // NetworkTrafficService's "άγνωστο" αντί για ψεύτικη τιμή).
    public static class UpdatesHubService
    {
        public static int? DriverUpdatesAvailable { get; private set; }
        public static int? AppUpdatesAvailable { get; private set; }
        // ΝΕΟ - roadmap ιδέα #3 (ρητό αίτημα χρήστη) - βλ. Services/WindowsUpdateService.cs.
        public static int? WindowsUpdatesAvailable { get; private set; }

        public static event Action? Changed;
        public static bool DriverPolicyBlocked { get; private set; }
        public static DateTime? DriverLastSuccess { get; private set; }
        public static DateTime? AppLastSuccess { get; private set; }
        public static DateTime? WindowsLastSuccess { get; private set; }

        public static void ReportDriverScan(int? count, bool policyBlocked = false)
        {
            DriverPolicyBlocked = policyBlocked;
            DriverUpdatesAvailable = policyBlocked ? null : count;
            if (DriverUpdatesAvailable.HasValue) DriverLastSuccess = DateTime.Now;
            Changed?.Invoke();
        }

        public static void ReportAppScan(int? count)
        {
            AppUpdatesAvailable = count;
            if (count.HasValue) AppLastSuccess = DateTime.Now;
            Changed?.Invoke();
        }

        // A local list edit is not a new successful provider scan. Preserve evidence age.
        internal static void ReportAppCountChanged(int? count)
        {
            AppUpdatesAvailable = count;
            Changed?.Invoke();
        }

        internal static void ReportWindowsCountChanged(int? count)
        {
            WindowsUpdatesAvailable = count;
            Changed?.Invoke();
        }

        public static void ReportWindowsUpdateScan(int? count)
        {
            WindowsUpdatesAvailable = count;
            if (count.HasValue) WindowsLastSuccess = DateTime.Now;
            Changed?.Invoke();
        }
    }
}
