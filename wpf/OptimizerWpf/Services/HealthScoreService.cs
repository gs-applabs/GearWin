using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    public record HealthIssue(string Title, string FixType);
    public record HealthResult(int Score, IReadOnlyList<HealthIssue> Issues)
    {
        public bool IsComplete => !Issues.Any(i => i.FixType == "Unknown");
        public string DisplayScore => IsComplete ? Score.ToString() : "—";
    }

    // Direct C# port of Get-SystemHealthScore from Optimizer.ps1 (line ~17852) - same checks, same
    // score deductions, same v2.8.2 fix (PendingFileRenameOperations removed from the reboot check -
    // see the comment on PendingReboot below for why).
    public static class HealthScoreService
    {
        private static readonly object SnapshotGate = new();
        private static HealthResult? _cached;
        private static long _cachedAt;
        private static string? _cachedLanguage;
        private static int _generation;
        private static int _cachedGeneration;
        internal static bool IsFresh(long now, long then) => now >= then && now - then < 15000;

        public static HealthResult Compute() => GetSnapshot(false);
        public static HealthResult ComputeFresh() => GetSnapshot(true);
        private static readonly object AsyncGate = new();
        private static System.Threading.Tasks.Task<HealthResult>? _sharedScan;

        internal static System.Threading.Tasks.Task<HealthResult> ComputeAsync(bool fresh = false, CorePriority priority = CorePriority.User)
        {
            // One automatic snapshot even if many views were opened during a repair.
            // Explicit refresh still retains its fresh semantics and is bounded by the core.
            if (fresh) return GearWinCore.RunAsync(CoreWork.HealthScan, () => System.Threading.Tasks.Task.Run(() => GetSnapshot(true)), priority);
            lock (AsyncGate)
            {
                if (_sharedScan is { IsCompleted: false }) return _sharedScan;
                return _sharedScan = GearWinCore.RunAsync(CoreWork.HealthScan, () => System.Threading.Tasks.Task.Run(() => GetSnapshot(false)), priority);
            }
        }
        public static void Invalidate() => System.Threading.Interlocked.Increment(ref _generation);

        private static HealthResult GetSnapshot(bool fresh)
        {
            // One set of WMI checks for simultaneous Home, hero and shell requests.
            lock (SnapshotGate)
            {
                var language = LanguageService.Current;
                var generation = System.Threading.Volatile.Read(ref _generation);
                if (!fresh && _cached != null && _cachedLanguage == language && _cachedGeneration == generation && IsFresh(Environment.TickCount64, _cachedAt))
                    return _cached;
                var result = ComputeCore();
                _cached = result;
                _cachedAt = Environment.TickCount64;
                _cachedLanguage = language;
                _cachedGeneration = generation;
                return result;
            }
        }

        private static HealthResult ComputeCore()
        {
            var checks = new Func<(int Delta, HealthIssue? Issue)>[]
            {
                CheckSystemDriveSpace,
                CheckPendingReboot,
                CheckDefender,
                CheckStartupCount,
                CheckRestorePoints,
            };

            // ΝΕΟ - βελτίωση απόδοσης: οι 5 έλεγχοι είναι πλήρως ανεξάρτητοι μεταξύ τους - κανένας δεν
            // διαβάζει το αποτέλεσμα κάποιου άλλου. Δύο από αυτούς (Defender, Restore Points) κάνουν
            // WMI ερωτήματα που μπορούν να πάρουν αισθητό χρόνο· τρέχοντάς τους παράλληλα αντί για
            // σειριακά, ο συνολικός χρόνος καθορίζεται από τον ΠΙΟ αργό έλεγχο αντί από το άθροισμα
            // όλων. AsOrdered() διατηρεί την ίδια σειρά ευρημάτων με πριν (σειριακά) για προβλέψιμη
            // εμφάνιση, χωρίς επιπλέον κόστος αφού είναι ήδη μόνο 5 στοιχεία.
            var results = checks.AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Clamp(PerformanceProfileService.Current.MaxParallelScans, 1, 3)).Select(check => check()).ToList();

            var score = 100 + results.Sum(r => r.Delta);
            var issues = results.Where(r => r.Issue != null).Select(r => r.Issue!).ToList();

            score = Math.Max(0, Math.Min(100, score));
            return new HealthResult(score, issues);
        }

        private static (int Delta, HealthIssue? Issue) Unknown(string english, string greek)
            => (0, new HealthIssue(LanguageService.Current == "el" ? "Ανεπαρκή δεδομένα: " + greek : "Insufficient data: " + english, "Unknown"));

        private static (int Delta, HealthIssue? Issue) CheckSystemDriveSpace()
        {
            try
            {
                var sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
                var drive = new DriveInfo(sysRoot);
                if (!drive.IsReady || drive.TotalSize <= 0) return Unknown("Disk space", "Χώρος δίσκου");

                var freePct = Math.Round(100.0 * drive.TotalFreeSpace / drive.TotalSize);
                if (freePct < 10)
                    return (-25, new HealthIssue(LanguageService.T("HealthScore_DiskAlmostFull"), "Storage"));
                if (freePct < 20)
                    return (-10, new HealthIssue(LanguageService.T("HealthScore_DiskLowSpace"), "Storage"));
            }
            catch { return Unknown("Disk space", "Χώρος δίσκου"); }
            return (0, null);
        }

        private static (int Delta, HealthIssue? Issue) CheckPendingReboot()
        {
            // v2.8.2 root-cause fix carried over from Optimizer.ps1: PendingFileRenameOperations was
            // live-verified to be a generic delayed-file-cleanup mechanism used by dozens of unrelated
            // installers (Office Click-to-Run, Xbox/GamingServices, etc.), NOT a reliable "Windows
            // Update reboot pending" signal - it produced a real false positive on the dev machine
            // used to test the original fix. Only the two servicing-stack-specific keys are checked.
            try
            {
                using var cbsPending = Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
                using var wuPending = Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");

                if (cbsPending != null || wuPending != null)
                    return (-10, new HealthIssue(LanguageService.T("HealthScore_RebootPending"), "Restart"));
            }
            catch { return Unknown("Pending reboot", "Εκκρεμής επανεκκίνηση"); }
            return (0, null);
        }

        private static (int Delta, HealthIssue? Issue) CheckDefender()
        {
            try
            {
                var defenderScope = new ManagementScope(@"root\Microsoft\Windows\Defender");
                defenderScope.Connect();
                using var searcher = new ManagementObjectSearcher(defenderScope, new ObjectQuery("SELECT RealTimeProtectionEnabled FROM MSFT_MpComputerStatus"));
                using var results = searcher.Get();
                using var status = results.Cast<ManagementBaseObject>().FirstOrDefault();
                if (status == null || status["RealTimeProtectionEnabled"] is not bool realTimeOn) return Unknown("Antivirus protection", "Προστασία antivirus");
                if (realTimeOn) return (0, null);

                // Real-time protection is off - check whether another active AV explains it (Windows
                // Security Center only allows one active real-time AV at a time by design).
                string? otherAvName = null;
                bool securityCenterRead = false;
                try
                {
                    var scScope = new ManagementScope(@"root\SecurityCenter2");
                    scScope.Connect();
                    using var scSearcher = new ManagementObjectSearcher(scScope, new ObjectQuery("SELECT displayName, productState FROM AntiVirusProduct"));
                    using var avResults = scSearcher.Get();
                    foreach (ManagementBaseObject av in avResults)
                    {
                        using var product = av;
                        var name = av["displayName"]?.ToString() ?? "";
                        if (name.Contains("Windows Defender", StringComparison.OrdinalIgnoreCase) ||
                            name.Contains("Microsoft Defender", StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (av["productState"] is null) continue;
                        var productState = Convert.ToInt32(av["productState"]);
                        var stateHex = productState.ToString("X6");
                        var middleByte = stateHex.Substring(2, 2);
                        if (middleByte is "10" or "11") { otherAvName = name; break; }
                    }
                    securityCenterRead = true;
                }
                catch { }

                if (otherAvName != null)
                {
                    return (-5, new HealthIssue(
                        $"{LanguageService.T("HealthScore_DefenderOtherAvPrefix")}{otherAvName}{LanguageService.T("HealthScore_DefenderOtherAvSuffix")}",
                        "DefenderOtherAV"));
                }

                if (!securityCenterRead) return Unknown("Other antivirus status", "Κατάσταση άλλου antivirus");
                return (-20, new HealthIssue(LanguageService.T("HealthScore_DefenderOff"), "Defender"));
            }
            catch { return Unknown("Antivirus protection", "Προστασία antivirus"); }
        }

        private static (int Delta, HealthIssue? Issue) CheckStartupCount()
        {
            try
            {
                var startupCount = 0;
                foreach (var (hive, path) in new[]
                         {
                             (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
                             (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
                         })
                {
                    using var key = hive.OpenSubKey(path);
                    if (key != null) startupCount += key.GetValueNames().Length;
                }

                if (startupCount > 15)
                {
                    return (-10, new HealthIssue($"{LanguageService.T("HealthScore_TooManyStartupPrefix")}{startupCount}{LanguageService.T("HealthScore_TooManyStartupSuffix")}", "Startup"));
                }
            }
            catch { return Unknown("Startup entries", "Εφαρμογές εκκίνησης"); }
            return (0, null);
        }

        private static (int Delta, HealthIssue? Issue) CheckRestorePoints()
        {
            try
            {
                var scope = new ManagementScope(@"root\default");
                scope.Connect();
                using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT CreationTime FROM SystemRestore"));
                using var results = searcher.Get();
                var creationTimes = new List<DateTime>();
                foreach (ManagementBaseObject rp in results)
                {
                    using (rp)
                    {
                        if (rp["CreationTime"] is not string value || string.IsNullOrWhiteSpace(value))
                            return Unknown("Restore points", "Σημεία επαναφοράς");
                        var created = ManagementDateTimeConverter.ToDateTime(value);
                        if (created > DateTime.Now) return Unknown("Restore points", "Σημεία επαναφοράς");
                        creationTimes.Add(created);
                    }
                }

                if (creationTimes.Count > 0)
                {
                    var lastRp = creationTimes.Max();
                    if ((DateTime.Now - lastRp).TotalDays > 30)
                        return (-5, new HealthIssue(LanguageService.T("HealthScore_NoRecentRestorePoint"), "RestorePoint"));
                }
                else
                {
                    return (-10, new HealthIssue(LanguageService.T("HealthScore_NoRestorePointFound"), "RestorePoint"));
                }
            }
            catch { return Unknown("Restore points", "Σημεία επαναφοράς"); }
            return (0, null);
        }
    }
}
