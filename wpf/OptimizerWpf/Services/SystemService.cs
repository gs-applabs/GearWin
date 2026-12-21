using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    public record StartupItem(string Name, string Command, string Location, bool IsDisabled);
    public record ProcessRow(int Pid, string Name, double WorkingSetMb, bool IsCritical)
    {
        public int? SessionId { get; init; }
        public DateTime? StartedUtc { get; init; }
        public double? PrivateMemoryMb { get; init; }
        public TimeSpan? CpuTime { get; init; }
        public bool CanTerminate { get; init; }
    }
    public record FileGroup(string Label, IReadOnlyList<(string Path, double SizeMb)> Files);
    public record RestorePointInfo(int SequenceNumber, string Description, DateTime CreationTime);
    public record ServiceRow(string ServiceName, string DisplayName, string Description, string StartMode)
    {
        public string RuntimeState { get; init; } = "";
        public uint? ProcessId { get; init; }
        public bool? DelayedAutoStart { get; init; }
        public bool CanChangeStartMode { get; init; }
    }
    public record BenchmarkResult(double WriteMbps, double ReadMbps, string? Error)
    {
        internal string? VolumeIdentity { get; init; }
        internal DateTimeOffset CapturedAtUtc { get; init; }
        internal BenchmarkThermalObservation? Thermal { get; init; }
    }
    internal enum BenchmarkPhase { Write, Flush, Read }
    internal sealed record BenchmarkProgress(BenchmarkPhase Phase, long Bytes, long Total)
    {
        internal double Percent => Total <= 0 ? 0 :
            Phase == BenchmarkPhase.Flush ? 50 :
            Math.Clamp((Phase == BenchmarkPhase.Read ? 50 : 0) + 50d * Bytes / Total, 0, 100);
    }

    // Port του Optimizer.ps1's Σύστημα καρτέλα (~15622-16518): Εκκίνηση/Διεργασίες/Αποθηκευτικός
    // Χώρος/Σημεία Επαναφοράς/Υπηρεσίες/Δοκιμή Ταχύτητας Δίσκου. Βλ. HANDOFF.md §0.4ιβ.
    public static class SystemService
    {
        // ===== Εφαρμογές Εκκίνησης - ΠΑΝΤΑ αναστρέψιμο (rename τιμής, ΠΟΤΕ διαγραφή δεδομένων) =====

        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        // Disabled entries must be OUTSIDE the Windows Run key. A renamed Run value
        // is still executable at logon. Legacy prefixed values are shown as active
        // under their real name; no silent migration of user startup selections.
        internal const string DisabledStartupKeyPath = @"Software\OptimizerWpf\DisabledStartup";

        public static Task<IReadOnlyList<StartupItem>> LoadStartupItemsAsync() => Task.Run(LoadStartupItems);

        private static IReadOnlyList<StartupItem> LoadStartupItems()
        {
            var items = new List<StartupItem>();
            foreach (var (hive, label) in new[] { (Registry.CurrentUser, "HKCU"), (Registry.LocalMachine, "HKLM") })
            {
                foreach (var (path, disabled) in new[] { (RunKeyPath, false), (DisabledStartupKeyPath, true) })
                {
                    using var key = hive.OpenSubKey(path);
                    if (key == null) continue;
                    foreach (var name in key.GetValueNames())
                    {
                        if (string.IsNullOrEmpty(name) || key.GetValue(name) is not string command ||
                            key.GetValueKind(name) is not (RegistryValueKind.String or RegistryValueKind.ExpandString)) continue;
                        if (disabled && items.Any(i => i.Location == label && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))) continue;
                        items.Add(new StartupItem(name, command, label, disabled));
                    }
                }
            }
            return items;
        }

        internal static Task<bool> SetStartupItemEnabledAsync(StartupItem item, bool enabled) =>
            GearWinCore.RunAsync(CoreWork.StartupChange, () => Task.Run(() => SetStartupItemEnabled(item, enabled)));

        internal static (string Source, string Destination) StartupMovePaths(bool enabled) =>
            enabled ? (DisabledStartupKeyPath, RunKeyPath) : (RunKeyPath, DisabledStartupKeyPath);

        internal static bool CanResumeStartupMove(string raw, RegistryValueKind kind, object? staged, RegistryValueKind stagedKind) =>
            staged is string value && string.Equals(raw, value, StringComparison.Ordinal) && kind == stagedKind;

        public static bool SetStartupItemEnabled(StartupItem item, bool enabled)
        {
            if (item.Location is not ("HKCU" or "HKLM") || string.IsNullOrEmpty(item.Name)) return false;
            try
            {
                var hive = item.Location == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine;
                var (sourcePath, destinationPath) = StartupMovePaths(enabled);
                using var source = hive.OpenSubKey(sourcePath, writable: true);
                if (source == null) return false;
                var raw = source.GetValue(item.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (raw is not string command || !string.Equals(source.GetValue(item.Name) as string, item.Command, StringComparison.Ordinal)) return false;
                var kind = source.GetValueKind(item.Name);
                if (kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString)) return false;
                using var destination = hive.CreateSubKey(destinationPath);
                if (destination == null) return false;
                var staged = destination.GetValue(item.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (staged == null)
                {
                    destination.SetValue(item.Name, command, kind);
                    destination.Flush();
                }
                else if (!CanResumeStartupMove(command, kind, staged, destination.GetValueKind(item.Name))) return false;
                // An explicit retry may finish an interrupted move only when both
                // registrations still contain exactly the same raw value and type.
                if (!Equals(destination.GetValue(item.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames), raw) ||
                    destination.GetValueKind(item.Name) != kind) return false;
                // Do not remove a changed source. Retain the staged value on uncertain failure
                // for manual recovery; never overwrite another startup registration.
                if (!Equals(source.GetValue(item.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames), raw) ||
                    source.GetValueKind(item.Name) != kind) return false;
                source.DeleteValue(item.Name, throwOnMissingValue: true);
                source.Flush();
                return source.GetValue(item.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) == null;
            }
            catch { return false; }
        }

        // ΝΕΟ - ROADMAP.md REQ-570-02/12 (ρητό αίτημα χρήστη: "εκκίνηση εφαρμογής με τα windows στο
        // tray") - ΞΕΧΩΡΙΣΤΟ όνομα τιμής από τα user-visible startup items παραπάνω (καμία σύγκρουση
        // με το DisabledPrefix rename-trick - η δική μας εγγραφή απλά υπάρχει ή όχι, ΠΟΤΕ δεν
        // "απενεργοποιείται" μέσω μετονομασίας). Το "--tray" όρισμα το διαβάζει το App.xaml.cs για να
        // ξεκινήσει κρυμμένο στο tray αντί να δείξει το κύριο παράθυρο/splash.
        private const string TrayAutostartValueName = "GearWinTrayAutostart";

        // 6.1.0 - ΔΙΟΡΘΩΣΗ "δεν λειτουργεί η εκκίνηση με τα Windows": η εφαρμογή απαιτεί Administrator
        // (app.manifest) και τα Windows ΠΑΡΑΛΕΙΠΟΥΝ σιωπηλά από το registry Run key κάθε πρόγραμμα που
        // ζητά elevation. Τώρα η εκκίνηση γίνεται με εργασία Task Scheduler (LogonTrigger, RunLevel=
        // HighestAvailable - ξεκινά elevated χωρίς UAC prompt, ΚΑΙ με μπαταρία, βλ.
        // TaskSchedulerService). Η παλιά τιμή του Run key αφαιρείται πάντα (μετανάστευση).
        public const string AutostartTaskName = @"GearWin\Autostart";

        // Το exe βρίσκεται σε φάκελο που ΔΕΝ μπορούν να τροποποιήσουν απλοί χρήστες (π.χ. Program Files) - προϋπόθεση για
        // εργασία που ξεκινά elevated χωρίς UAC (βλ. SecureStorage.IsDirectoryAdminOnlyWritable).
        public static bool IsAutostartLocationSafe()
        {
            var exePath = Environment.ProcessPath ?? System.Reflection.Assembly.GetExecutingAssembly().Location;
            return SecureStorage.IsProtectedExecutable(exePath);
        }

        public static async System.Threading.Tasks.Task<bool> SetLaunchWithWindowsToTrayAsync(bool enabled)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
                key?.DeleteValue(TrayAutostartValueName, throwOnMissingValue: false);
            }
            catch { /* η παλιά τιμή μπορεί να μην υπάρχει/να μην είναι εγγράψιμη - δεν επηρεάζει τη νέα εργασία */ }

            if (!enabled)
            {
                await TaskSchedulerService.DeleteAsync(AutostartTaskName); // false αν δεν υπήρχε - επιθυμητό αποτέλεσμα ούτως ή άλλως
                return true;
            }

            var exePath = Environment.ProcessPath ?? System.Reflection.Assembly.GetExecutingAssembly().Location;
            // ΑΣΦΑΛΕΙΑ: η εργασία ξεκινά το exe με HighestAvailable ΧΩΡΙΣ UAC σε κάθε σύνδεση. Αν το exe βρίσκεται σε φάκελο
            // εγγράψιμο από τον χρήστη (Downloads, φάκελος ανάπτυξης, Desktop...), οποιοδήποτε μη-elevated πρόγραμμα
            // θα μπορούσε να το αντικαταστήσει και να τρέχει ως Administrator σε κάθε εκκίνηση - γι' αυτό ΔΕΝ δημιουργείται.
            // Η εγκατάσταση μέσω installer (Program Files) πληροί πάντα την προϋπόθεση.
            if (!IsAutostartLocationSafe()) return false;
            // 15 δευτερόλεπτα καθυστέρηση: ο desktop/δίκτυο προλαβαίνουν να σηκωθούν πριν ξεκινήσει ο έλεγχος ενημερώσεων.
            var xml = TaskSchedulerService.BuildLogonTaskXml(exePath, "--tray", 15, TaskSchedulerService.CurrentUserId(), "GearWin - start with Windows (tray)");
            return await TaskSchedulerService.CreateAsync(AutostartTaskName, xml);
        }

        // Καλείται στην εκκίνηση: όσοι είχαν ενεργοποιήσει την επιλογή με την παλιά (μη λειτουργική)
        // μέθοδο Run key, παίρνουν αυτόματα την εργασία χωρίς να χρειαστεί να την ξαναενεργοποιήσουν.
        public static async System.Threading.Tasks.Task EnsureLaunchTaskAsync()
        {
            try
            {
                if (!AppSettingsService.Current.LaunchWithWindowsToTray) return;
                if (await TaskSchedulerService.ExistsAsync(AutostartTaskName)) return;
                await SetLaunchWithWindowsToTrayAsync(true);
            }
            catch { }
        }

        // ΝΕΟ - roadmap "Εκτίμηση χρόνου εκκίνησης" - "Πόσο καθυστερεί κάθε εφαρμογή εκκίνησης την
        // είσοδο στα Windows, όχι μόνο on/off". ΣΗΜΕΙΩΣΗ ΕΙΛΙΚΡΙΝΕΙΑΣ (ίδιο πνεύμα με το Boot Timeline/
        // S.M.A.R.T. αλλού στην εφαρμογή): καμία επίσημη Windows API εκθέτει το per-app "Startup
        // impact" που δείχνει η Διαχείριση Εργασιών - υπολογίζεται εδώ μια ΠΑΡΑΤΗΡΟΥΜΕΝΗ εκτίμηση από
        // την ΤΡΕΧΟΥΣΑ συνεδρία: πόσο μετά την εκκίνηση του explorer.exe (proxy για "μπήκα στα
        // Windows") ξεκίνησε η αντίστοιχη διεργασία - ΟΧΙ εγγυημένη τιμή για την ΕΠΟΜΕΝΗ εκκίνηση,
        // μόνο ό,τι πραγματικά καταγράφηκε τώρα. null όταν η διεργασία δεν βρέθηκε τρέχουσα.
        public static Dictionary<string, TimeSpan?> GetStartupDelayEstimates(IReadOnlyList<StartupItem> items)
        {
            var snapshot = new List<(string Name, DateTime Started)>();
            using var self = Process.GetCurrentProcess();
            int session = self.SessionId;
            var processes = Process.GetProcesses();
            try
            {
                foreach (var p in processes)
                {
                    try
                    {
                        if (p.SessionId == session) snapshot.Add((p.ProcessName, p.StartTime));
                    }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                    { /* no evidence for inaccessible/exited process */ }
                }
            }
            finally
            {
                foreach (var p in processes) p.Dispose();
            }
            return MatchStartupObservations(items, snapshot);
        }

        // A process name match is only a session observation, not proof that
        // a Run registration launched the process or delayed sign-in.
        internal static Dictionary<string, TimeSpan?> MatchStartupObservations(IReadOnlyList<StartupItem> items,
            IEnumerable<(string Name, DateTime Started)> observations)
        {
            var result = new Dictionary<string, TimeSpan?>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items) result[item.Name] = null;
            var processes = observations.ToLookup(p => p.Name, StringComparer.OrdinalIgnoreCase);
            var explorers = processes["explorer"].Take(2).ToArray();
            if (explorers.Length != 1) return result;
            var names = items.ToLookup(i => i.Name, StringComparer.OrdinalIgnoreCase);
            var active = items.Where(i => !i.IsDisabled)
                .Select(i => (Item: i, Exe: ExtractExeName(i.Command))).ToArray();
            var targets = active.Where(i => i.Exe != null).ToLookup(i => i.Exe!, StringComparer.OrdinalIgnoreCase);
            foreach (var entry in active)
            {
                if (entry.Exe == null || names[entry.Item.Name].Count() != 1 ||
                    targets[entry.Exe].Count() != 1) continue;
                var matches = processes[entry.Exe].Take(2).ToArray();
                if (matches.Length != 1) continue;
                var elapsed = matches[0].Started - explorers[0].Started;
                if (elapsed > TimeSpan.Zero && elapsed < TimeSpan.FromMinutes(5))
                    result[entry.Item.Name] = elapsed;
            }
            return result;
        }

        private static string? ExtractExeName(string command)
        {
            if (string.IsNullOrWhiteSpace(command) || command.Length > 32767) return null;
            var trimmed = command.Trim();
            string path;
            if (trimmed.StartsWith("\""))
            {
                var end = trimmed.IndexOf('"', 1);
                path = end > 0 ? trimmed[1..end] : trimmed.TrimStart('"');
            }
            else
            {
                path = trimmed.Split(' ')[0];
            }
            try
            {
                // Refuse ambiguous unquoted paths/launch wrappers, scripts or
                // commands without a concrete fully qualified executable.
                if (!Path.IsPathFullyQualified(path) || !string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
                    return null;
                var name = Path.GetFileNameWithoutExtension(path);
                return name.Equals("explorer", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("cmd", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("powershell", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("pwsh", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("rundll32", StringComparison.OrdinalIgnoreCase) ? null : name;
            }
            catch { return null; }
        }

        // ===== Διεργασίες Συστήματος =====

        private static readonly HashSet<string> CriticalProcessNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "System", "Idle", "Registry", "smss", "csrss", "wininit", "services", "lsass", "winlogon",
            "explorer", "dwm", "fontdrvhost", "sihost", "WUDFHost", "Memory Compression",
        };

        private static readonly object ProcessScanGate = new();
        private static Task<IReadOnlyList<ProcessRow>>? _processScan;

        public static Task<IReadOnlyList<ProcessRow>> LoadProcessesAsync()
        {
            lock (ProcessScanGate)
            {
                if (_processScan is { IsCompleted: false }) return _processScan;
                return _processScan = GearWinCore.RunAsync(CoreWork.ProcessSnapshot, () => Task.Run(ReadProcesses));
            }
        }

        private static IReadOnlyList<ProcessRow> ReadProcesses()
        {
            var rows = new List<ProcessRow>();
            using var self = Process.GetCurrentProcess();
            int currentSession = self.SessionId;
            var all = Process.GetProcesses();
            try
            {
                var ranked = all.Select(p => (Proc: p, Ws: SafeWorkingSet(p)))
                    .OrderByDescending(x => x.Ws).Take(25);
                foreach (var (p, ws) in ranked)
                {
                    try
                    {
                        var name = p.ProcessName;
                        int? session = ReadProcessValue(() => p.SessionId);
                        DateTime? started = ReadProcessValue(() => p.StartTime.ToUniversalTime());
                        long? privateBytes = ReadProcessValue(() => p.PrivateMemorySize64);
                        bool critical = CriticalProcessNames.Contains(name) || p.Id == Environment.ProcessId || session == 0;
                        rows.Add(new ProcessRow(p.Id, name, Math.Round(ws / 1024.0 / 1024.0, 1), critical)
                        {
                            SessionId = session, StartedUtc = started,
                            PrivateMemoryMb = privateBytes.HasValue ? Math.Round(privateBytes.Value / 1048576d, 1) : null,
                            CpuTime = ReadProcessValue(() => p.TotalProcessorTime),
                            CanTerminate = !critical && session.HasValue && started.HasValue && session == currentSession
                        });
                    }
                    catch (InvalidOperationException) { /* process exited during snapshot */ }
                    catch (System.ComponentModel.Win32Exception) { /* process inaccessible */ }
                }
                return rows;
            }
            finally
            {
                foreach (var p in all) { try { p.Dispose(); } catch { } }
            }
        }

        private static T? ReadProcessValue<T>(Func<T> read) where T : struct
        {
            try { return read(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
            { return null; }
        }

        internal static bool MatchesProcessIdentity(ProcessRow expected, int pid, string name, int session, DateTime startedUtc, int ownSession)
            => expected.CanTerminate && !expected.IsCritical && expected.Pid == pid &&
               pid > 0 && pid != Environment.ProcessId && !CriticalProcessNames.Contains(name) &&
               string.Equals(expected.Name, name, StringComparison.OrdinalIgnoreCase) &&
               session != 0 && session == ownSession && expected.SessionId == session && expected.StartedUtc == startedUtc;

        // Keep the process handle open across identity verification and the
        // existing explicit termination action; a stale PID is not sufficient.
        internal static bool TerminateObservedProcess(ProcessRow expected)
        {
            if (!expected.CanTerminate || expected.IsCritical || !expected.StartedUtc.HasValue) return false;
            try
            {
                using var self = Process.GetCurrentProcess();
                using var target = Process.GetProcessById(expected.Pid);
                _ = target.Handle;
                if (target.HasExited || !MatchesProcessIdentity(expected, target.Id, target.ProcessName,
                    target.SessionId, target.StartTime.ToUniversalTime(), self.SessionId)) return false;
                target.Kill();
                return target.WaitForExit(3000);
            }
            catch { return false; }
        }

        private static long SafeWorkingSet(Process p) { try { return p.WorkingSet64; } catch { return 0; } }

        // expectedName: το PID μπορεί να έχει ξαναχρησιμοποιηθεί από ΑΛΛΗ διεργασία αν η αρχική τερμάτισε ενώ ο χρήστης
        // κοιτούσε τη λίστα — ελέγχουμε ότι το όνομα ταιριάζει πριν σκοτώσουμε οτιδήποτε.
        public static bool KillProcess(int pid, string? expectedName = null)
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                if (expectedName != null && !proc.ProcessName.Equals(expectedName, StringComparison.OrdinalIgnoreCase)) return false;
                proc.Kill();
                return true;
            }
            catch { return false; }
        }

        // ===== "Λειτουργία Ύπνου" Παρασκηνίου (v3.2.0) =====
        // ΔΙΟΡΘΩΣΗ (χρήστης ζήτησε μετά από web research: "sleep mode αναστολή background apps για
        // άμεση ελευθέρωση RAM, στυλ AVG TuneUp"). ΣΗΜΕΙΩΣΗ ΕΙΛΙΚΡΙΝΕΙΑΣ: ΔΕΝ αναστέλλει/παγώνει
        // πραγματικά τις διεργασίες (SuspendThread ανά νήμα είναι ρίσκο - μπορεί να "παγώσει" μόνιμα
        // ένα app αν κάτι πάει στραβά όσο είναι σε αναστολή, ή να σπάσει IPC/handles που κρατάει
        // ανοιχτά). Αντ' αυτού καλεί το EmptyWorkingSet (psapi.dll) - ΕΠΙΣΗΜΗ, τεκμηριωμένη Win32 API
        // που λέει στα Windows να σελιδοποιήσει (page out) τη ΜΗ ενεργά χρησιμοποιούμενη μνήμη μιας
        // διεργασίας· η ίδια η διεργασία ΣΥΝΕΧΙΖΕΙ να τρέχει κανονικά, ανεπηρέαστη - απλά η ήδη
        // αδρανής μνήμη της ελευθερώνεται στο σύστημα (θα την ξαναπάρει αν τη χρειαστεί). Ίδια τεχνική
        // με αυτή που χρησιμοποιούν εργαλεία σαν το AVG TuneUp/Wise Memory Optimizer "under the hood".
        public static Task<(int ProcessCount, double FreedMb)> FreeBackgroundMemoryAsync() => Task.Run(() =>
        {
            var currentPid = Environment.ProcessId;
            using var self = Process.GetCurrentProcess();
            var session = self.SessionId;
            var count = 0;
            long freedBytes = 0;
            var processes = Process.GetProcesses();
            try
            {
                foreach (var p in processes)
                {
                    try
                    {
                        // Fail closed on inaccessible or system/session-0 processes.
                        if (p.Id == currentPid || p.SessionId != session ||
                            CriticalProcessNames.Contains(p.ProcessName)) continue;
                        var before = p.WorkingSet64;
                        if (before <= 0) continue;
                        var handle = p.Handle;
                        // Foreground may change during enumeration; recheck immediately before the trim.
                        var foregroundPid = NativeMethods.ForegroundPid();
                        if (!CanTrimProcess(p.Id, currentPid, p.SessionId, session, foregroundPid)) continue;
                        if (!NativeMethods.EmptyWorkingSet(handle)) continue;
                        p.Refresh();
                        var after = p.WorkingSet64;
                        if (after >= 0 && after < before) { freedBytes += before - after; count++; }
                    }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                    { /* inaccessible or exited process; never count a failed read as freed RAM */ }
                }
            }
            finally
            {
                foreach (var process in processes) process.Dispose();
            }
            return (count, Math.Round(freedBytes / 1024.0 / 1024.0, 1));
        });

        internal static bool CanTrimProcess(int pid, int currentPid, int processSession, int ownSession, int foregroundPid) =>
            pid > 0 && pid != currentPid && ownSession > 0 && processSession == ownSession &&
            foregroundPid > 0 && pid != foregroundPid;

        private static class NativeMethods
        {
            [System.Runtime.InteropServices.DllImport("psapi.dll", SetLastError = true)]
            public static extern bool EmptyWorkingSet(IntPtr hProcess);

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern IntPtr GetForegroundWindow();

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

            public static int ForegroundPid()
            {
                var h = GetForegroundWindow();
                return h != IntPtr.Zero && GetWindowThreadProcessId(h, out var pid) != 0 ? (int)pid : -1;
            }
        }

        // ===== Αποθηκευτικός Χώρος - διπλότυπα/μεγάλα αρχεία, ΜΟΝΟ προσωπικοί φάκελοι =====

        private static IEnumerable<string> PersonalFolders()
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var f in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                         Path.Combine(profile, "Downloads"),
                         Path.Combine(profile, "Desktop"),
                         Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                         Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                     })
            {
                if (Directory.Exists(f)) yield return f;
            }
        }

        public static Task<IReadOnlyList<(string Path, double SizeMb, DateTime LastWriteTime)>> FindLargeFilesAsync() => FindLargeFilesInAsync(PersonalFolders());

        // ΔΙΟΡΘΩΣΗ (v3.2.0, χρήστης ζήτησε μετά από web research: "cloud cleanup για Google Drive/
        // Dropbox, ίδιο πνεύμα με το OneDrive") - το OneDrive's "ελευθέρωση χώρου" λειτουργεί μέσω
        // attrib.exe +U (μετατροπή σε cloud-only placeholder), μηχανισμός ΑΠΟΚΛΕΙΣΤΙΚΑ του OneDrive/
        // NTFS (Files On-Demand) - το Google Drive και το Dropbox ΔΕΝ εκθέτουν το ίδιο απλό
        // μηχανισμό (κάθε ένα έχει δικό του, διαφορετικό "smart sync"). Αντί να προσποιηθούμε κάτι
        // που δεν υπάρχει, επαναχρησιμοποιούνται τα ΗΔΗ υπάρχοντα εργαλεία εύρεσης διπλότυπων/μεγάλων
        // αρχείων, με πεδίο σάρωσης τον τοπικό φάκελο συγχρονισμού του καθενός - ο χρήστης βλέπει τι
        // πιάνει χώρο και το διαγράφει ο ίδιος (η διαγραφή συγχρονίζεται φυσιολογικά στο cloud μετά).
        private static async Task<IReadOnlyList<(string Path, double SizeMb, DateTime LastWriteTime)>> FindDuplicatesInAsync(IEnumerable<string> roots)
        {
            var groups = await DuplicateFileService.ScanRootsAsync(roots, 500L * 1024 * 1024 - 1).ConfigureAwait(false);
            var results = new List<(string, double, DateTime)>();
            foreach (var group in groups)
                foreach (var path in group.Paths)
                {
                    try
                    {
                        var info = new FileInfo(path);
                        if (info.Exists && info.Length == group.SizeBytes)
                            results.Add((path, Math.Round(group.SizeBytes / 1024.0 / 1024.0, 2), info.LastWriteTime));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
            return results;
        }

        private static Task<IReadOnlyList<(string Path, double SizeMb, DateTime LastWriteTime)>> FindLargeFilesInAsync(IEnumerable<string> roots) => GearWinCore.RunAsync(CoreWork.Diagnostics, () => Task.Run(() =>
        {
            // 6.9.8: streaming - κρατά μόνο τα 50 μεγαλύτερα (όχι λίστα όλων των διαδρομών/FileInfo + πλήρης ταξινόμηση)
            var top = new List<FileInfo>(51);
            foreach (var f in roots.SelectMany(root => SafeEnumerateFiles(root)))
            {
                FileInfo fi; long len;
                try { fi = new FileInfo(f); len = fi.Length; } catch { continue; }
                if (top.Count == 50 && len <= top[^1].Length) continue;
                var idx = top.FindIndex(t => t.Length < len);
                top.Insert(idx < 0 ? top.Count : idx, fi);
                if (top.Count > 50) top.RemoveAt(top.Count - 1);
            }
            var results = top.Select(fi => (fi.FullName, Math.Round(fi.Length / 1024.0 / 1024.0, 2), fi.LastWriteTime)).ToList();
            return (IReadOnlyList<(string, double, DateTime)>)results;
        }));

        // Επίσημα τεκμηριωμένος τρόπος εντοπισμού του τοπικού φακέλου Dropbox - το ίδιο το Dropbox
        // γράφει info.json με το πραγματικό μονοπάτι (μπορεί να έχει μετακινηθεί από τον χρήστη).
        public static string? FindDropboxFolder()
        {
            try
            {
                foreach (var infoPath in new[]
                         {
                             Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dropbox", "info.json"),
                             Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dropbox", "info.json"),
                         })
                {
                    if (!File.Exists(infoPath)) continue;
                    using var doc = JsonDocument.Parse(File.ReadAllText(infoPath));
                    foreach (var account in doc.RootElement.EnumerateObject()) // "personal" / "business"
                    {
                        if (account.Value.TryGetProperty("path", out var pathEl))
                        {
                            var path = pathEl.GetString();
                            if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) return path;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        // ΣΗΜΕΙΩΣΗ ΕΙΛΙΚΡΙΝΕΙΑΣ: το Google Drive for Desktop δεν εκθέτει κάποιο αντίστοιχο επίσημο
        // "info.json" - ελέγχονται οι δύο πιο συνηθισμένες περιπτώσεις: ο κλασικός φάκελος (παλιό
        // "Backup and Sync") ή προσαρτημένος τόμος με ετικέτα "Google Drive" (τρέχουσα προεπιλογή).
        // Αν ο χρήστης έχει αλλάξει τοποθεσία/γράμμα δίσκου, ενδέχεται να μη βρεθεί - honest fallback.
        public static string? FindGoogleDriveFolder()
        {
            try
            {
                var classic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Google Drive");
                if (Directory.Exists(classic)) return classic;
                foreach (var drive in DriveInfo.GetDrives())
                {
                    try { if (drive.IsReady && drive.VolumeLabel.Contains("Google Drive", StringComparison.OrdinalIgnoreCase)) return drive.RootDirectory.FullName; }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        public static Task<IReadOnlyList<(string Path, double SizeMb, DateTime LastWriteTime)>> FindDuplicatesInFolderAsync(string root) => FindDuplicatesInAsync(new[] { root });
        public static Task<IReadOnlyList<(string Path, double SizeMb, DateTime LastWriteTime)>> FindLargeFilesInFolderAsync(string root) => FindLargeFilesInAsync(new[] { root });

        // ΔΙΟΡΘΩΣΗ (εξονυχιστικός έλεγχος εντόπισε κατά τη δοκιμή του "AI"-στυλ scoring σε πραγματικό
        // σύστημα): Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories) είναι ΤΕΜΠΕΛΗΣ
        // (lazy) - ένα UnauthorizedAccessException από απαγορευμένο/junction υποφάκελο (π.χ. "Η
        // μουσική μου" όταν είναι reparse point με περιορισμένα δικαιώματα) πετάγεται ΜΕΣΑ στην
        // απαρίθμηση, ΟΧΙ στην αρχική κλήση - το try/catch εδώ δεν το έπιανε καθόλου, με αποτέλεσμα
        // αδιαχείριστη εξαίρεση να κατεβάζει τον γενικό DispatcherUnhandledException handler ενώ η
        // Εύρεση Διπλότυπων/Μεγάλων Αρχείων έτρεχε. ΙΔΙΟ μοτίβο διόρθωσης με το QuickCleanService's
        // DirSize αλλού στην εφαρμογή - αναδρομικός, ΑΝΑ-ΦΑΚΕΛΟ προστατευμένος περίπατος αντί για
        // αυτό, ώστε ένας απρόσβατος υποφάκελος να παραλείπεται αντί να ρίχνει όλη τη σάρωση.
        internal static IEnumerable<string> SafeEnumerateFiles(string root, Action? incomplete = null)
        {
            // Do not traverse junctions, symbolic links or cloud reparse files.
            // Keep the existing per-directory error boundary.
            var pending = new Stack<string>();
            pending.Push(root);
            var options = new System.IO.EnumerationOptions
            {
                IgnoreInaccessible = incomplete == null,
                AttributesToSkip = FileAttributes.ReparsePoint,
                RecurseSubdirectories = false
            };
            while (pending.Count > 0)
            {
                var dir = pending.Pop();
                string[] files;
                string[] subdirs;
                try
                {
                    if ((File.GetAttributes(dir) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                        { incomplete?.Invoke(); continue; }
                    files = Directory.GetFiles(dir, "*", options);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { incomplete?.Invoke(); continue; }
                foreach (var f in files) yield return f;
                try { subdirs = Directory.GetDirectories(dir, "*", options); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { incomplete?.Invoke(); continue; }
                foreach (var sub in subdirs) pending.Push(sub);
            }
        }

        // Κάδος Ανακύκλωσης, ΠΟΤΕ μόνιμη διαγραφή.
        public static bool SendToRecycleBin(string path) => RecycleBinSender.Send(path);

        public static async Task<bool> OneDriveFreeUpSpaceAsync()
        {
            var oneDrive = Environment.GetEnvironmentVariable("OneDrive");
            if (string.IsNullOrEmpty(oneDrive) || !Directory.Exists(oneDrive)) return false;
            return await BoundedProcessOutput.SucceedsAsync(
                BoundedProcessOutput.Hidden(SystemExecutables.System32("attrib.exe"), $"+U -P /s /d \"{oneDrive}\\*.*\""));
        }

        // ===== Σημεία Επαναφοράς Συστήματος =====
        // Checkpoint-Computer/Get-ComputerRestorePoint/Restore-Computer δεν έχουν άμεσο .NET API
        // equivalent χωρίς WMI method-signature ρίσκο - shell out σε σύντομο PowerShell script, ίδιο
        // μοτίβο με το DriverService/WingetService.

        public static Task<IReadOnlyList<RestorePointInfo>> ListRestorePointsAsync() =>
            ListRestorePointsAsync(System.Threading.CancellationToken.None);

        internal static Task<IReadOnlyList<RestorePointInfo>> ListRestorePointsAsync(System.Threading.CancellationToken ct) =>
            ListRestorePointsAsync(ct, RecoveryMetadataProbe.RestorePointsAsync);

        // A core lease must never depend on the caller's WPF dispatcher pumping.
        // Keep this service continuation independent of the UI synchronization context.
        internal static async Task<IReadOnlyList<RestorePointInfo>> ListRestorePointsAsync(
            System.Threading.CancellationToken ct,
            Func<System.Threading.CancellationToken, Task<(bool Success, string Output)>> query)
        {
            var result = await query(ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (!result.Success) throw new IOException(result.Output);
            return ParseRestorePoints(result.Output);
        }

        internal static IReadOnlyList<RestorePointInfo> ParseRestorePoints(string output)
        {
            if (string.IsNullOrWhiteSpace(output)) throw new JsonException("Missing restore point inventory.");
            using var document = JsonDocument.Parse(output);
            var root = document.RootElement;
            if (root.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
                throw new JsonException("Invalid restore point inventory.");
            var elements = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray() : new[] { root }.AsEnumerable();
            var points = new List<RestorePointInfo>();
            var seen = new HashSet<int>();
            foreach (var e in elements)
            {
                if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("SequenceNumber", out var id) ||
                    id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out int sequence) || sequence <= 0 || !seen.Add(sequence) ||
                    !e.TryGetProperty("CreationTime", out var time) || time.ValueKind != JsonValueKind.String ||
                    !DateTime.TryParse(time.GetString(), out var dt))
                    throw new JsonException("Incomplete or ambiguous restore point inventory.");
                string description = e.TryGetProperty("Description", out var d) && d.ValueKind == JsonValueKind.String
                    ? d.GetString() ?? "" : "";
                points.Add(new(sequence, description, dt));
            }
            return points;
        }

        public static Task<bool> CreateRestorePointAsync() =>
            RunPowerShellForSuccessAsync($"Checkpoint-Computer -Description \"Windows Optimizer - {DateTime.Now:yyyy-MM-dd HH:mm}\" -RestorePointType MODIFY_SETTINGS -ErrorAction Stop");

        // ΣΚΟΠΙΜΑ ΔΕΝ υλοποιείται delete-by-sequence - τεκμηριωμένος περιορισμός στο ps1 original: το
        // WMI SystemRestore δεν έχει Delete method, το vssadmin έχει ασύμβατο ID scheme (ρίσκο λάθος
        // διαγραφής). Η επιλογή "Άνοιγμα Ρυθμίσεων Προστασίας" (SystemPropertiesProtection.exe) είναι
        // η ίδια "διέξοδος" που χρησιμοποιεί και το ps1 original - βλ. SystemView.xaml.cs.
        public static Task<bool> RestoreToPointAsync(int sequenceNumber) =>
            sequenceNumber <= 0 ? Task.FromResult(false) :
            RunPowerShellForSuccessAsync($"Restore-Computer -RestorePoint {sequenceNumber} -ErrorAction Stop");

        // ===== Βελτιστοποίηση Υπηρεσιών - curated λίστα, μόνο υπηρεσίες που ήταν ήδη Automatic =====

        // Property (όχι readonly field) ώστε να ξαναχτίζεται με την τρέχουσα γλώσσα κάθε φορά που
        // ανοίγει το SystemView (ρητό αίτημα χρήστη: "μετάφρασε τα όλα").
        public static IReadOnlyDictionary<string, string> SafeServicesToOptimize => new Dictionary<string, string>
        {
            ["DiagTrack"] = LanguageService.T("Svc_DiagTrack"),
            ["dmwappushservice"] = "WAP Push Message Routing",
            ["MapsBroker"] = "Downloaded Maps Manager",
            ["lfsvc"] = LanguageService.T("Svc_Lfsvc"),
            ["WbioSrvc"] = LanguageService.T("Svc_Wbio"),
            ["WMPNetworkSvc"] = LanguageService.T("Svc_Wmp"),
            ["PcaSvc"] = LanguageService.T("Svc_Pca"),
            ["SessionEnv"] = LanguageService.T("Svc_SessionEnv"),
            ["TermService"] = LanguageService.T("Svc_Term"),
            ["RemoteRegistry"] = LanguageService.T("Svc_RemoteReg"),
            ["TapiSrv"] = LanguageService.T("Svc_Tapi"),
            ["TabletInputService"] = LanguageService.T("Svc_Tablet"),
            ["SNMPTrap"] = "SNMP Trap",
            ["WebClient"] = "WebClient",
            ["WerSvc"] = LanguageService.T("Svc_Wer"),
            ["Wecsvc"] = LanguageService.T("Svc_Wecsvc"),
            ["SDRSVC"] = LanguageService.T("Svc_Sdrsvc"),
            ["fdPHost"] = LanguageService.T("Svc_Fdphost"),
            ["FDResPub"] = LanguageService.T("Svc_Fdrespub"),
            ["upnphost"] = LanguageService.T("Svc_Upnphost"),
            ["SSDPSRV"] = LanguageService.T("Svc_Ssdp"),
            ["SysMain"] = "SysMain (Superfetch)",
            ["TrkWks"] = LanguageService.T("Svc_Trkwks"),
            ["iphlpsvc"] = LanguageService.T("Svc_Iphlp"),
            ["MSiSCSI"] = LanguageService.T("Svc_Msiscsi"),
            ["WSearch"] = LanguageService.T("Svc_Wsearch"),
            ["WinRM"] = LanguageService.T("Svc_Winrm"),
            ["XblAuthManager"] = LanguageService.T("Svc_XblAuth"),
            ["XblGameSave"] = LanguageService.T("Svc_XblSave"),
            ["XboxNetApiSvc"] = LanguageService.T("Svc_XboxNet"),
        };

        public static Task<IReadOnlyList<ServiceRow>> LoadServicesAsync() => Task.Run(() =>
        {
            var rows = new List<ServiceRow>();
            // 6.9.8: ΕΝΑ WMI query για όλες τις υπηρεσίες αντί για ένα ανά υπηρεσία
            try
            {
                var byName = new Dictionary<string, (string Display, string Mode, string State, uint? Pid)>(StringComparer.OrdinalIgnoreCase);
                using (var searcher = new ManagementObjectSearcher("SELECT Name, DisplayName, StartMode, State, ProcessId FROM Win32_Service"))
                using (var found = searcher.Get())
                    foreach (ManagementBaseObject svc in found)
                    {
                        using (svc)
                        {
                            var n = svc["Name"]?.ToString();
                            if (n != null) byName[n] = (svc["DisplayName"]?.ToString() ?? n,
                                svc["StartMode"]?.ToString() ?? "", svc["State"]?.ToString() ?? "",
                                svc["ProcessId"] is uint pid && pid > 0 ? pid : null);
                        }
                    }
                foreach (var (name, description) in SafeServicesToOptimize)
                    if (byName.TryGetValue(name, out var v))
                    {
                        var observed = ServiceStartJournal.ObserveForUi(name);
                        var mode = observed?.Mode switch
                        {
                            ServiceStartJournal.Automatic => "Auto",
                            ServiceStartJournal.Manual => "Manual",
                            ServiceStartJournal.Disabled => "Disabled",
                            _ => v.Mode
                        };
                        rows.Add(new ServiceRow(name, v.Display, description, mode)
                        {
                            RuntimeState = v.State, ProcessId = v.Pid,
                            DelayedAutoStart = observed?.Delayed,
                            CanChangeStartMode = observed?.CanChange == true
                        });
                    }
            }
            catch { throw; }
            return (IReadOnlyList<ServiceRow>)rows;
        });

        public static Task<bool> SetServiceManualAsync(string serviceName) => ChangeServiceStartAsync(serviceName, false);

        public static Task<bool> RestoreServiceStartModeAsync(string serviceName) => ChangeServiceStartAsync(serviceName, true);

        private static Task<bool> ChangeServiceStartAsync(string serviceName, bool restore) => GearWinCore.RunAsync(CoreWork.StartupChange, () => Task.Run(() =>
        {
            if (!SafeServicesToOptimize.ContainsKey(serviceName)) return false;
            try { return ServiceStartJournal.Change(serviceName, restore); }
            catch (Exception ex) { System.Diagnostics.Trace.TraceError("Service startup transaction: " + ex.Message); return false; }
        }));

        // ===== Δοκιμή Ταχύτητας Δίσκου =====

        internal static string BenchmarkRoot(string driveLetter)
        {
            if (string.IsNullOrEmpty(driveLetter) || driveLetter.Length > 3 ||
                !((driveLetter[0] >= 'A' && driveLetter[0] <= 'Z') || (driveLetter[0] >= 'a' && driveLetter[0] <= 'z')) ||
                (driveLetter.Length >= 2 && driveLetter[1] != ':') ||
                (driveLetter.Length == 3 && driveLetter[2] != '\\'))
                throw new ArgumentException("Select a local drive letter.");
            return char.ToUpperInvariant(driveLetter[0]) + @":\";
        }

        // Keep one exclusive handle from creation to readback and deletion.
        // Never truncate an existing path or delete by name in a finally block.
        internal static FileStream OpenBenchmarkFile(string path, int bufferSize) =>
            new(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, bufferSize,
                FileOptions.WriteThrough | FileOptions.DeleteOnClose);

        public static Task<BenchmarkResult> RunBenchmarkAsync(string driveLetter) =>
            RunBenchmarkAsync(driveLetter, null, default);

        internal static Task<BenchmarkResult> RunBenchmarkAsync(string driveLetter,
            IProgress<BenchmarkProgress>? progress, CancellationToken ct) =>
            GearWinCore.RunAsync(CoreWork.Benchmark, () => Task.Run(() =>
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                var root = BenchmarkRoot(driveLetter);
                if (!MaintenancePaths.IsOrdinaryLocalPath(root, allowRemovable: true))
                    throw new IOException("Benchmark requires a ready ordinary local drive.");
                var drive = new DriveInfo(root);
                string? identity = TryBenchmarkIdentity(root);
                if (drive.AvailableFreeSpace < 1024L * 1024 * 1024) return new BenchmarkResult(0, 0, LanguageService.T("SysSvc_InsufficientSpace"));

                var thermal = new BenchmarkThermalGuard(() => SensorService.ReadHomeDiskAsync(root).GetAwaiter().GetResult());
                thermal.Check(ct, force: true);

                const int size = 256 * 1024 * 1024;
                const int chunk = 4 * 1024 * 1024;
                var buffer = new byte[chunk];
                new Random().NextBytes(buffer);
                var testFile = Path.Combine(root, "GearWin-benchmark-" + Guid.NewGuid().ToString("N") + ".bin");

                using var fs = OpenBenchmarkFile(testFile, chunk);
                var sw = Stopwatch.StartNew();
                progress?.Report(new(BenchmarkPhase.Write, 0, size));
                for (var written = 0; written < size; written += chunk)
                {
                    thermal.Check(ct, sw);
                    fs.Write(buffer, 0, chunk);
                    progress?.Report(new(BenchmarkPhase.Write, written + chunk, size));
                }
                thermal.Check(ct, sw, force: true);
                progress?.Report(new(BenchmarkPhase.Flush, size, size));
                fs.Flush(true);
                ct.ThrowIfCancellationRequested();
                sw.Stop();
                thermal.Check(ct, force: true);
                var writeMbps = size / 1024.0 / 1024.0 / Math.Max(sw.Elapsed.TotalSeconds, 0.000001);

                // Reuse the buffer and the owned handle. Readback can benefit from
                // the OS cache; it is not a certified raw physical-device benchmark.
                fs.Position = 0;
                long readTotal = 0;
                sw.Restart();
                int read;
                progress?.Report(new(BenchmarkPhase.Read, 0, size));
                while (true)
                {
                    thermal.Check(ct, sw);
                    read = fs.Read(buffer, 0, buffer.Length);
                    if (read == 0) break;
                    readTotal += read;
                    progress?.Report(new(BenchmarkPhase.Read, readTotal, size));
                }
                ct.ThrowIfCancellationRequested();
                sw.Stop();
                thermal.Check(ct, force: true);
                if (readTotal != size) throw new IOException("Incomplete benchmark readback.");
                var readMbps = readTotal / 1024.0 / 1024.0 / Math.Max(sw.Elapsed.TotalSeconds, 0.000001);
                var finalIdentity = TryBenchmarkIdentity(root);
                return new BenchmarkResult(Math.Round(writeMbps, 1), Math.Round(readMbps, 1), null)
                {
                    VolumeIdentity = identity != null && identity == finalIdentity ? identity : null,
                    CapturedAtUtc = DateTimeOffset.UtcNow,
                    Thermal = thermal.Observation
                };
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                return new BenchmarkResult(0, 0, ex.Message);
            }
        }, ct), ct: ct);

        private static string? TryBenchmarkIdentity(string root)
        {
            try { return BackupService.ReadVolumeGuid(root.TrimEnd('\\')); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            { return null; }
        }

        // ===== κοινά PowerShell helpers =====

        private static Task<bool> RunPowerShellForSuccessAsync(string command) =>
            BoundedProcessOutput.RunPowerShellMutationAsync(command);
    }
}
