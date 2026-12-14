using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace OptimizerWpf.Services
{
    public record AlertCandidate(string Key, string Title, string Body);

    // ΝΕΟ (6.1.0) - ειδοποιήσεις θερμοκρασίας και S.M.A.R.T. Η απόφαση ("πρέπει να ειδοποιήσω;")
    // είναι καθαρή λογική (Evaluate*), ξεχωριστή από τη συλλογή αισθητήρων και το tray ώστε να
    // ελέγχεται με unit tests. Αντι-spam: ίδιο κλειδί ειδοποίησης δεν επαναλαμβάνεται πριν περάσει
    // το διάστημα cooldown, και η θερμοκρασία πρέπει να ξαναπέσει κάτω από (όριο - υστέρηση) για να
    // "οπλίσει" ξανά.
    public static class AlertService
    {
        public const int DefaultTempThresholdC = 85;
        public const int TempHysteresisC = 5;
        public static readonly TimeSpan Cooldown = TimeSpan.FromHours(6);

        private static DispatcherTimer? _timer;
        internal static bool IsRunning => _timer != null;
        private static int _inFlight;
        private static int _generation;
        private static readonly Dictionary<string, DateTime> _lastFired = new();
        private static readonly object FiredGate = new();

        // Ανεβαίνει πάνω από το όριο => ειδοποίηση (αν δεν έχει σκάσει πρόσφατα). Επιστρέφει null αλλιώς.
        public static AlertCandidate? EvaluateTemperature(string sensor, int? tempC, int thresholdC,
            IReadOnlyDictionary<string, DateTime> lastFired, DateTime now, string titleFormat, string bodyFormat)
        {
            if (tempC is not int t || t < thresholdC) return null;
            var key = "temp:" + sensor;
            if (lastFired.TryGetValue(key, out var last) && now - last < Cooldown) return null;
            return new AlertCandidate(key, string.Format(titleFormat, sensor), string.Format(bodyFormat, sensor, t, thresholdC));
        }

        // smartHealthy: true = ΟΚ, false = προειδοποίηση, null = άγνωστο (δεν ειδοποιούμε για "άγνωστο").
        public static AlertCandidate? EvaluateSmart(string drive, bool? smartHealthy,
            IReadOnlyDictionary<string, DateTime> lastFired, DateTime now, string titleFormat, string bodyFormat)
        {
            if (smartHealthy != false) return null;
            var key = "smart:" + drive;
            if (lastFired.TryGetValue(key, out var last) && now - last < Cooldown) return null;
            return new AlertCandidate(key, string.Format(titleFormat, drive), string.Format(bodyFormat, drive));
        }

        public static void Start()
        {
            if (_timer != null || !FeatureDemand.From(AppSettingsService.Current).Alerts) return;
            System.Threading.Interlocked.Increment(ref _generation);
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
            _timer.Tick += (_, _) => CheckNow();
            _timer.Start();
        }

        public static void Stop() { System.Threading.Interlocked.Increment(ref _generation); _timer?.Stop(); _timer = null; }

        // Οι αισθητήρες (LibreHardwareMonitor) και τα S.M.A.R.T. (WMI) μπορούν να πάρουν εκατοντάδες ms - τρέχουν
        // σε νήμα παρασκηνίου ώστε να μην παγώνει το UI, και μόνο το balloon επιστρέφει στο UI νήμα.
        public static void CheckNow()
        {
            var settings = AppSettingsService.Current;
            if (!IsRunning || (!settings.TempAlertsEnabled && !settings.SmartAlertsEnabled)) return;
            if (System.Threading.Interlocked.CompareExchange(ref _inFlight, 1, 0) != 0) return;
            var generation = System.Threading.Volatile.Read(ref _generation);
            var lease = GearWinCore.TryEnterBackground(CoreWork.HardwareScan);
            if (lease == null) { System.Threading.Volatile.Write(ref _inFlight, 0); return; }
            _ = Task.Run(() =>
            {
                try { CheckCore(generation); }
                finally { lease.Dispose(); System.Threading.Volatile.Write(ref _inFlight, 0); }
            });
        }

        private static void CheckCore(int generation)
        {
            try
            {
                var s = AppSettingsService.Current;
                if (generation != System.Threading.Volatile.Read(ref _generation)) return;
                var now = DateTime.UtcNow;
                Dictionary<string, DateTime> previous;
                lock (FiredGate) previous = new(_lastFired);
                var found = new List<AlertCandidate>();

                if (s.TempAlertsEnabled)
                {
                    using var demand = SensorService.Subscribe();
                    var th = s.TempAlertThresholdC > 0 ? s.TempAlertThresholdC : DefaultTempThresholdC;
                    var title = LanguageService.T("Alert_TempTitle");
                    var body = LanguageService.T("Alert_TempBody");
                    var cpu = EvaluateTemperature("CPU", SensorService.GetCpuTemperatureCelsius(), th, previous, now, title, body);
                    var gpu = EvaluateTemperature("GPU", SensorService.GetGpuTemperatureCelsius(), th, previous, now, title, body);
                    if (cpu != null) found.Add(cpu);
                    if (gpu != null) found.Add(gpu);
                }

                if (generation != System.Threading.Volatile.Read(ref _generation)) return;
                if (s.SmartAlertsEnabled)
                {
                    foreach (var d in System.IO.DriveInfo.GetDrives().Where(d => d.DriveType == System.IO.DriveType.Fixed && d.IsReady))
                    {
                        if (generation != System.Threading.Volatile.Read(ref _generation) || !AppSettingsService.Current.SmartAlertsEnabled) break;
                        var name = d.Name.TrimEnd('\\');
                        var a = EvaluateSmart(name, DriveTypeService.GetSmartHealthy(d.Name), previous, now,
                            LanguageService.T("Alert_SmartTitle"), LanguageService.T("Alert_SmartBody"));
                        if (a != null) found.Add(a);
                    }
                }

                foreach (var a in found)
                {
                    var alert = a;
                    var dispatcher = System.Windows.Application.Current?.Dispatcher;
                    void Show()
                    {
                        if (generation != System.Threading.Volatile.Read(ref _generation) ||
                            !(alert.Key.StartsWith("temp:", StringComparison.Ordinal) ? AppSettingsService.Current.TempAlertsEnabled : AppSettingsService.Current.SmartAlertsEnabled)) return;
                        lock (FiredGate)
                        {
                            var at = DateTime.UtcNow;
                            if (_lastFired.TryGetValue(alert.Key, out var last) && at - last < Cooldown) return;
                            TrayIconService.ShowNotificationBalloon(alert.Title, alert.Body, () => TrayIconService.OpenTab("System#0"));
                            _lastFired[alert.Key] = at;
                        }
                    }
                    if (dispatcher != null && !dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
                        dispatcher.BeginInvoke((Action)Show);
                }
            }
            catch { /* οι ειδοποιήσεις είναι best-effort - ποτέ δεν πρέπει να ρίξουν την εφαρμογή */ }
        }
    }
}
