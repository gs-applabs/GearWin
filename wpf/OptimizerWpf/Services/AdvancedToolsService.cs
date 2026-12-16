using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    public record WindowsFeatureInfo(string FeatureName, string DisplayName, bool Enabled)
    {
        public bool StateKnown { get; init; } = true;
    }
    public record GhostDeviceInfo(string InstanceId, string FriendlyName, string Class);
    public record ScheduledTaskInfo(string TaskName, string TaskPath, string State, string Author);

    // Port του Optimizer.ps1's Προηγμένα Εργαλεία καρτέλα (~15001-15621). Βλ. HANDOFF.md §0.4ιβ.
    public static class AdvancedToolsService
    {
        // ===== Συντήρηση & Διάγνωση Συστήματος (10 ενέργειες) =====

        private static readonly System.Threading.SemaphoreSlim FullMaintenanceGate = new(1, 1);

        public static async Task<(bool Success, string Output)> FullMaintenanceAsync()
        {
            if (!await FullMaintenanceGate.WaitAsync(0))
                return (false, LanguageService.T("Svc_MaintenanceRunning"));
            try
            {
                var removed = await SystemMaintenanceService.QuickCleanAsync();
                // Repair the component store before using it as the SFC repair source.
                var dism = await HealthCleanupService.RunDismRestoreHealthAsync();
                if (!dism.Success)
                    return (false, $"Cleanup: {QuickCleanService.FormatSize(removed)}; DISM" +
                        (dism.Outcome == ServicingOutcome.RestartRequired ? LanguageService.T("Vive_RestartNeededSuffix") : LanguageService.T("Health_ToolFailedSuffix")) +
                        Environment.NewLine + dism.Output);
                var sfc = await HealthCleanupService.RunSfcScanAsync();
                return (sfc.Success, $"Cleanup: {QuickCleanService.FormatSize(removed)}\\nDISM: {dism.Output}\\nSFC: {sfc.Output}");
            }
            finally
            {
                HealthScoreService.Invalidate();
                FullMaintenanceGate.Release();
            }
        }

        public static bool EnablePrivilege(string privilege) => TokenPrivilege.Enable(privilege);

        public static async Task<bool> NetworkResetAsync() =>
            (await NetworkService.ResetAsync(false)).Success;

        public static int ClearEventLogs()
        {
            var count = 0;
            try
            {
                using var session = new EventLogSession();
                foreach (var logName in session.GetLogNames().ToList())
                {
                    try { session.ClearLog(logName); count++; } catch { }
                }
            }
            catch { }
            return count;
        }

        public static void CollectGarbage() { GC.Collect(); GC.WaitForPendingFinalizers(); }

        public static void OpenDeviceManager() { using var process = Process.Start(new ProcessStartInfo(SystemExecutables.System32("devmgmt.msc")) { UseShellExecute = true }); }
        public static void OpenWindowsUpdateTroubleshooter() => ShellLauncher.Open("ms-settings:troubleshoot");

        // One systeminfo capture for the report button and the diagnostics bundle.
        internal static async Task<bool> WriteSystemInfoAsync(string path)
        {
            var start = BoundedProcessOutput.Hidden(SystemExecutables.System32("cmd.exe"), $"/c systeminfo > \"{path}\"");
            start.WorkingDirectory = Environment.SystemDirectory;
            return await BoundedProcessOutput.SucceedsAsync(start) && File.Exists(path);
        }

        public static async Task<bool> CreateSystemReportAsync()
        {
            try
            {
                var path = SecureStorage.NewReportPath("System", ".txt");
                if (!await WriteSystemInfoAsync(path)) return false;
                return ShellLauncher.Open(path);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                Trace.TraceWarning("System report: " + ex.GetType().Name);
                return false;
            }
        }

        public static Task<bool> ResetWindowsUpdateServicesAsync() => RunMaintenanceAsync(WindowsUpdateResetScript(), CoreWork.Repair);

        public static void SetDotNetRollForward() =>
            Environment.SetEnvironmentVariable("DOTNET_ROLL_FORWARD", "LatestMajor", EnvironmentVariableTarget.Machine);

        // A removal counts only when cmdkey reports success for that exact target.
        public sealed record CredentialCleanupResult(bool Listed, int Removed, int Failed);

        internal static IReadOnlyList<string> ParseXboxCredentialTargets(string listing) =>
            System.Text.RegularExpressions.Regex.Matches(listing, @"Xbl\S+")
                .Select(match => match.Value).Distinct(StringComparer.OrdinalIgnoreCase).Take(64).ToArray();

        public static Task<CredentialCleanupResult> CleanXboxCredentialsAsync() =>
            CleanXboxCredentialsAsync(RecoveryMetadataProbe.CredentialListAsync, DeleteCredentialAsync);

        internal static async Task<CredentialCleanupResult> CleanXboxCredentialsAsync(
            Func<Task<(bool Success, string Output)>> list, Func<string, Task<bool>> delete)
        {
            var listing = await list();
            if (!listing.Success) return new CredentialCleanupResult(false, 0, 0);
            int removed = 0, failed = 0;
            foreach (var target in ParseXboxCredentialTargets(listing.Output))
                if (await delete(target)) removed++; else failed++;
            return new CredentialCleanupResult(true, removed, failed);
        }

        private static Task<bool> DeleteCredentialAsync(string target)
        {
            var info = new ProcessStartInfo(SystemExecutables.System32("cmdkey.exe")) { UseShellExecute = false, CreateNoWindow = true };
            info.ArgumentList.Add("/delete:" + target);
            return BoundedProcessOutput.SucceedsAsync(info);
        }

        public static Task<bool> InstallGroupPolicyEditorAsync() => RunMaintenanceAsync(GroupPolicyEditorScript(), CoreWork.SoftwareChange);

        // Native tools are called by full path inside the script.
        private static string Native(string fileName) => "& '" + SystemExecutables.System32(fileName).Replace("'", "''") + "'";

        // A service that is already stopped makes "net stop" fail; only the restarts decide the outcome.
        internal static string WindowsUpdateResetScript() =>
            $"{Native("net.exe")} stop wuauserv; {Native("net.exe")} stop bits; " +
            $"{Native("net.exe")} start wuauserv; $first=$LASTEXITCODE; {Native("net.exe")} start bits; " +
            "if ($first -ne 0 -or $LASTEXITCODE -ne 0) { exit 1 }; exit 0";

        // Exit 2: this Windows edition ships no Group Policy packages, so nothing was installed.
        internal static string GroupPolicyEditorScript() =>
            "$ErrorActionPreference='Stop'; " +
            "$packages = @(Get-ChildItem -Path (Join-Path $env:SystemRoot 'servicing\\Packages') -Filter '*GroupPolicy*.mum'); " +
            "if ($packages.Count -eq 0) { exit 2 }; $failed=0; foreach ($package in $packages) { " +
            $"{Native("dism.exe")} /online /norestart (\"/add-package:\" + $package.FullName); " +
            "if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 3010) { $failed=1 } }; exit $failed";

        private static async Task<bool> RunMaintenanceAsync(string script, CoreWork work)
        {
            using var lease = await GearWinCore.EnterAsync(work);
            return await BoundedProcessOutput.SucceedsAsync(BoundedProcessOutput.HiddenPowerShell(script));
        }

        // ===== Εργαλειοθήκη (launchers) =====

        // Native diagnostic UI handoff. No free-form command or arguments, no
        // changes to Windows settings merely by opening a diagnostic console.
        public static bool OpenDiagnostic(string id)
        {
            string? file = id switch
            {
                "directx" => "dxdiag.exe",
                "system-information" => "msinfo32.exe",
                "resource-monitor" => "resmon.exe",
                "performance-monitor" => "perfmon.exe",
                "event-viewer" => "eventvwr.msc",
                "reliability-monitor" => null,
                _ => null
            };
            // Reliability Monitor is a Windows-owned Control Panel route;
            // other entries use exact system file paths and the existing shell.
            if (id == "reliability-monitor")
            {
                var control = SystemExecutables.System32("perfmon.exe");
                if (!File.Exists(control)) return false;
                try
                {
                    var start = new ProcessStartInfo(control) { UseShellExecute = false };
                    start.ArgumentList.Add("/rel");
                    using var process = Process.Start(start);
                    return process != null;
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
                { return false; }
            }
            return file != null && ShellLauncher.Open(SystemExecutables.System32(file));
        }

        public static void OpenSnippingTool() => ShellLauncher.Open("ms-screenclip:");
        public static void OpenNotepad() { using var process = Process.Start(new ProcessStartInfo(SystemExecutables.System32("notepad.exe")) { UseShellExecute = true }); }
        public static void OpenCalculator() { using var process = Process.Start(new ProcessStartInfo(SystemExecutables.System32("calc.exe")) { UseShellExecute = true }); }
        public static void OpenControlPanel() { using var process = Process.Start(new ProcessStartInfo(SystemExecutables.System32("control.exe")) { UseShellExecute = true }); }
        public static void OpenTaskManager() { using var process = Process.Start(new ProcessStartInfo(SystemExecutables.System32("taskmgr.exe")) { UseShellExecute = true }); }
        public static void OpenRegistryEditor() { using var process = Process.Start(new ProcessStartInfo(SystemExecutables.Windows("regedit.exe")) { UseShellExecute = true }); }

        [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, System.UIntPtr dwExtraInfo);
        private const int VK_LWIN = 0x5B, VK_CONTROL = 0x11, VK_SHIFT = 0x10, VK_B = 0x42, KEYEVENTF_KEYUP = 0x2;

        // Προσομοίωση Win+Ctrl+Shift+B - επίσημη συντόμευση Windows για GPU driver soft reset.
        public static void GpuDriverSoftReset()
        {
            keybd_event(VK_LWIN, 0, 0, System.UIntPtr.Zero);
            keybd_event(VK_CONTROL, 0, 0, System.UIntPtr.Zero);
            keybd_event(VK_SHIFT, 0, 0, System.UIntPtr.Zero);
            keybd_event(VK_B, 0, 0, System.UIntPtr.Zero);
            keybd_event(VK_B, 0, KEYEVENTF_KEYUP, System.UIntPtr.Zero);
            keybd_event(VK_SHIFT, 0, KEYEVENTF_KEYUP, System.UIntPtr.Zero);
            keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, System.UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, System.UIntPtr.Zero);
        }

        // ===== Windows Optional Features =====

        // ΝΕΟ - roadmap "Βοηθός ρύθμισης Autologon" - port του WinUtil's autologon helper. ΣΗΜΕΙΩΣΗ
        // ΕΙΛΙΚΡΙΝΕΙΑΣ: ο μηχανισμός AutoAdminLogon των ίδιων των Windows αποθηκεύει το DefaultPassword
        // σε ΚΑΘΑΡΟ ΚΕΙΜΕΝΟ στο μητρώο (HKLM\...\Winlogon) - γνωστός, τεκμηριωμένος περιορισμός, ΟΧΙ
        // κάτι που η εφαρμογή μπορεί να αποφύγει· το UI δείχνει ρητή προειδοποίηση πριν την εφαρμογή.
        private const string WinlogonKeyPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";

        public static bool IsAutologonEnabled()
        {
            using var key = Registry.LocalMachine.OpenSubKey(WinlogonKeyPath);
            return key?.GetValue("AutoAdminLogon")?.ToString() == "1";
        }

        // Do not write plaintext Winlogon passwords. Use Microsoft's dedicated
        // Sysinternals utility for opt-in setup; keep explicit local disable.
        public static bool EnableAutologon(string username, string password, string? domain) => false;

        public static bool DisableAutologon() => ChangeWinlogon(key =>
            ApplyRegistryStrings(key, new (string, string?)[] { ("AutoAdminLogon", "0"), ("DefaultPassword", null) }));

        private static bool ChangeWinlogon(Func<RegistryKey, bool> change)
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(WinlogonKeyPath, writable: true);
                return key != null && change(key);
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // The message never carries values: one of them can be a password.
                Trace.TraceError("Sign-in settings: " + ex.GetType().Name);
                return false;
            }
        }

        // All values change and read back, or the earlier ones are put back. A null value deletes.
        // The earlier values are held in memory only; a password is never copied to a journal.
        internal static bool ApplyRegistryStrings(RegistryKey key, IReadOnlyList<(string Name, string? Value)> changes,
            Action<RegistryKey, string, string?>? write = null)
        {
            write ??= (target, name, value) =>
            {
                if (value == null) target.DeleteValue(name, throwOnMissingValue: false);
                else target.SetValue(name, value, RegistryValueKind.String);
            };
            var before = changes.Select(change =>
            {
                var raw = key.GetValue(change.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                return (change.Name, Raw: raw, Kind: raw == null ? RegistryValueKind.None : key.GetValueKind(change.Name));
            }).ToArray();
            bool Matches() => changes.All(change => Equals(key.GetValue(change.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames), change.Value));
            bool done = false;
            try
            {
                foreach (var (name, value) in changes) write(key, name, value);
                return done = Matches();
            }
            finally
            {
                if (!done)
                    foreach (var old in before)
                    {
                        if (old.Raw == null) key.DeleteValue(old.Name, throwOnMissingValue: false);
                        else key.SetValue(old.Name, old.Raw, old.Kind);
                    }
            }
        }

        // A property, so the translated name follows the current language.
        public static (string FeatureName, string DisplayName)[] CuratedFeatures => new (string FeatureName, string DisplayName)[]
        {
            ("NetFx3", ".NET Framework 3.5"),
            ("Containers-DisposableClientVM", "Windows Sandbox"),
            ("Microsoft-Hyper-V-All", "Hyper-V"),
            ("Microsoft-Windows-Subsystem-Linux", "WSL"),
            ("TelnetClient", "Telnet Client"),
            ("SMB1Protocol", LanguageService.T("Adv_SmbLegacy")),
        };

        internal static string? FeatureMutationCommand(string featureName, bool enabled)
        {
            if (string.IsNullOrWhiteSpace(featureName) || featureName.Length > 256 ||
                featureName.Any(char.IsControl)) return null;
            var literal = "'" + featureName.Replace("'", "''") + "'";
            return enabled
                ? $"Enable-WindowsOptionalFeature -Online -FeatureName {literal} -All -NoRestart"
                : $"Disable-WindowsOptionalFeature -Online -FeatureName {literal} -NoRestart";
        }

        internal static string? VerifiedFeatureMutationCommand(string featureName, bool enabled)
        {
            var command = FeatureMutationCommand(featureName, enabled);
            if (command == null) return null;
            var literal = "'" + featureName.Replace("'", "''") + "'";
            var target = enabled ? "Enabled" : "Disabled";
            var targetCheck = enabled ? "$state -eq 'Enabled'" : "$state -in @('Disabled','DisabledWithPayloadRemoved')";
            // A pending/unknown DISM state is not permission to change a feature.
            var sourceCheck = enabled ? "$state -in @('Disabled','DisabledWithPayloadRemoved')" : "$state -eq 'Enabled'";
            var read = $"$rows = @(Get-WindowsOptionalFeature -Online -FeatureName {literal} -ErrorAction Stop); " +
                $"if ($rows.Count -ne 1 -or $rows[0].FeatureName -ne {literal}) {{ exit 1 }}; $state = $rows[0].State.ToString(); ";
            return "$ErrorActionPreference='Stop'; " + read +
                $"if ({targetCheck}) {{ exit 0 }}; if (-not ({sourceCheck})) {{ exit 1 }}; " +
                command + " -ErrorAction Stop | Out-Null; " + read +
                $"if ($state -eq '{target}') {{ exit 0 }}; exit 1";
        }

        public static Task<bool> SetFeatureEnabledAsync(string featureName, bool enabled)
        {
            var command = VerifiedFeatureMutationCommand(featureName, enabled);
            return command == null ? Task.FromResult(false) :
                GearWinCore.RunAsync(CoreWork.TweakChange, () => RunPsForSuccessAsync(command));
        }

        // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "η λίστα και η από κάτω λειτουργία που είναι ακριβώς το ίδιο
        // να καταργηθεί, ενοποίησε") - πριν υπήρχαν 2 ξεχωριστές κάρτες (μια curated λίστα 6
        // λειτουργιών + μια "όλες εκτός από αυτές τις 6" λίστα) - ενοποιήθηκαν σε ΜΙΑ πλήρη,
        // αναζητήσιμη λίστα (χωρίς εξαίρεση) - βλ. AdvancedView.xaml.cs's AllFeatureRow.DisplayName
        // που χρησιμοποιεί το CuratedFeatures dictionary για φιλικό όνομα όπου υπάρχει.
        // ΔΙΟΡΘΩΣΗ (bug εντοπίστηκε κατά την ενοποίηση): το Enabled ήταν ΠΑΝΤΑ hardcoded false εδώ -
        // δεν διάβαζε καθόλου το πραγματικό "State" από το PowerShell αποτέλεσμα, οπότε ΚΑΘΕ
        // λειτουργία εμφανιζόταν σαν απενεργοποιημένη ανεξαρτήτως πραγματικής κατάστασης.
        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "στη σάρωση των πρόσθετων λειτουργιών η εφαρμογή κρασάρει και
        // κλείνει") - το try/catch κάλυπτε ΜΟΝΟ το parsing του JSON, ΟΧΙ την ίδια την εκτέλεση
        // PowerShell (RunPsCaptureAsync) - μια εξαίρεση εκεί (π.χ. αν το DISM/component store έχει
        // πρόβλημα, ή γενικά οποιοδήποτε μη αναμενόμενο σφάλμα) περνούσε ΑΠΡΟΣΤΑΤΕΥΤΗ μέσα από το
        // async void event handler του κουμπιού και κατέρρευε ΟΛΗ την εφαρμογή (WPF προεπιλογή για
        // μη-χειρισμένες εξαιρέσεις σε async void χωρίς global handler - βλ. και App.xaml.cs). Τώρα
        // ΟΛΟΚΛΗΡΗ η μέθοδος προστατεύεται.
        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "το κουμπί της ανανέωσης της λίστας δεν παράγει κανένα
        // αποτέλεσμα") - επιβεβαιώθηκε ότι το `Get-WindowsOptionalFeature -Online` πετάει
        // COMException("The requested operation requires elevation") όποτε η καλούσα διεργασία δεν
        // είναι πραγματικά elevated - το προηγούμενο catch{} το κατάπινε ΣΙΩΠΗΛΑ και επέστρεφε άδεια
        // λίστα, πανομοιότυπο οπτικά με "καμία λειτουργία δεν βρέθηκε" - ο χρήστης δεν είχε ΚΑΝΕΝΑ
        // τρόπο να ξέρει ότι η σάρωση απέτυχε αντί να επέστρεψε γνήσια 0 αποτελέσματα (αδύνατο στην
        // πράξη - κάθε Windows εγκατάσταση έχει δεκάδες προαιρετικές λειτουργίες). Επιστρέφει τώρα
        // null σε αποτυχία (διακριτό από μια πραγματική άδεια λίστα) ώστε το UI layer να δείξει
        // ρητό μήνυμα σφάλματος αντί να μείνει σιωπηλά κενό.
        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "η ανανέωση βγάζει ότι δεν τρέχει η εφαρμογή ως Διαχειριστής ΕΝΩ
        // τρέχει") - επιστρέφει τώρα ΚΑΙ το πραγματικό κείμενο σφάλματος (Error) όταν αποτυγχάνει,
        // αντί μόνο για null - το UI layer (AdvancedView) μπορεί έτσι να δείξει την ΠΡΑΓΜΑΤΙΚΗ αιτία
        // αντί για μια σταθερή, πιθανώς λανθασμένη εικασία περί elevation.
        public static async Task<(System.Collections.Generic.IReadOnlyList<WindowsFeatureInfo>? Features, string? Error)> ScanAllFeaturesAsync()
        {
            try
            {
                // Εξαιρεί ΜΟΝΟ το MediaPlayback/WindowsMediaPlayer - έχει τη δική του, ειδική λογική
                // στο Bloatware tab (πραγματική διαφορετική καρτέλα, όχι εσωτερικός διπλότυπος κατάλογος).
                var excluded = new[] { "MediaPlayback", "WindowsMediaPlayer" }.ToHashSet();
                const string script = "$ErrorActionPreference='Stop'; ConvertTo-Json -Compress -InputObject @(Get-WindowsOptionalFeature -Online | Select-Object FeatureName, @{Name='State';Expression={$_.State.ToString()}})";
                var (output, error) = await RunPsCaptureWithErrorAsync(script).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(output) || !string.IsNullOrWhiteSpace(error))
                    return (null, string.IsNullOrWhiteSpace(error) ? null : error.Trim());

                using var document = JsonDocument.Parse(output);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Array) return (null, LanguageService.T("Svc_FeatureInventoryInvalid"));
                var list = new System.Collections.Generic.List<WindowsFeatureInfo>();
                var names = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in root.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("FeatureName", out var nameElement) ||
                        nameElement.ValueKind != JsonValueKind.String || nameElement.GetString() is not string name ||
                        string.IsNullOrWhiteSpace(name) || !names.Add(name))
                        return (null, LanguageService.T("Svc_FeatureInventoryInvalid"));
                    if (excluded.Contains(name)) continue;
                    bool? state = ObservedFeatureState(entry);
                    list.Add(new WindowsFeatureInfo(name, name, state == true) { StateKnown = state.HasValue });
                }
                return (list, null);
            }
            catch (Exception ex)
            {
                return (null, ex.Message);
            }
        }

        // ΔΙΟΡΘΩΣΗ (χρήστης έστειλε screenshot του πραγματικού σφάλματος - ίδιο έλεγχος αποκάλυψε την
        // ΠΡΑΓΜΑΤΙΚΗ αιτία πίσω από το "τρέξε ως Διαχειριστής" ψευδο-μήνυμα): "The requested operation
        // requires an element of type 'String', but the target element has type 'Number'." - το
        // PowerShell's ConvertTo-Json δεν σειριοποιεί ΠΑΝΤΑ το State (Microsoft.Dism.Commands.
        // FeatureState enum) ως το όνομά του (π.χ. "Enabled") - για ΤΟΥΛΑΧΙΣΤΟΝ μία λειτουργία σε αυτό
        // το σύστημα βγήκε ως ΑΚΕΡΑΙΟΣ αριθμός αντί για string, και το ΤΥΦΛΟ s.GetString() πετούσε
        // JsonException που ΑΚΥΡΩΝΕ ΟΛΟΚΛΗΡΗ τη σάρωση (ΟΛΕΣ οι εκατοντάδες λειτουργίες, όχι μόνο η
        // προβληματική) - ο χρήστης έβλεπε το γενικό "elevation" μήνυμα ΕΝΩ το πραγματικό πρόβλημα δεν
        // είχε ΚΑΜΙΑ σχέση με δικαιώματα. Τώρα ελέγχεται το ValueKind πριν την ανάγνωση - String
        // συγκρίνεται με "Enabled", Number συγκρίνεται με 1 (FeatureState.Enabled) ως καλύτερη δυνατή
        // εκτίμηση αφού δεν υπάρχει επίσημα τεκμηριωμένη αντιστοίχιση αριθμού->ονόματος. Σε κάθε άλλη
        // περίπτωση (απροσδόκητο ValueKind) η λειτουργία δείχνεται συντηρητικά ως ΑΠΕΝΕΡΓΟΠΟΙΗΜΕΝΗ -
        // λάθος προς τα "ασφαλέστερα" (ένα ήδη ενεργό feature που δείχνεται λάθος ως off οδηγεί ΤΟ ΠΟΛΥ
        // σε ένα αχρείαστο extra κλικ "ενεργοποίηση", ενώ το αντίστροφο θα μπορούσε να οδηγήσει τον
        // χρήστη να απενεργοποιήσει κάτι που δεν σκόπευε).
        internal static bool? ObservedFeatureState(JsonElement entry)
        {
            if (!entry.TryGetProperty("State", out var state) || state.ValueKind != JsonValueKind.String) return null;
            return state.GetString() switch
            {
                "Enabled" => true,
                "Disabled" or "DisabledWithPayloadRemoved" => false,
                _ => null
            };
        }

        // Legacy parser contract for previously captured enum-valued fixtures.
        // Live inventory uses explicit named states and never equates unknown with disabled.
        internal static bool IsFeatureStateEnabled(JsonElement featureElement)
        {
            if (!featureElement.TryGetProperty("State", out var s)) return false;
            return s.ValueKind switch
            {
                JsonValueKind.String => s.GetString() == "Enabled",
                JsonValueKind.Number => s.TryGetInt32(out var n) && n == 1,
                _ => false,
            };
        }

        // ===== Συσκευές-Φαντάσματα =====

        public static async Task<System.Collections.Generic.IReadOnlyList<GhostDeviceInfo>> ScanGhostDevicesAsync()
        {
            const string script = "ConvertTo-Json -Compress -InputObject @(Get-PnpDevice -PresentOnly:$false | Where-Object { -not $_.Present -and $_.FriendlyName } | " +
                                   "Select-Object InstanceId, FriendlyName, Class)";
            return ParseGhostInventory(await RunPsCaptureAsync(script).ConfigureAwait(false));
        }

        internal static System.Collections.Generic.IReadOnlyList<GhostDeviceInfo> ParseGhostInventory(string output) =>
            ParseInventory(output, e => new GhostDeviceInfo(RequiredInventoryText(e, "InstanceId"),
                RequiredInventoryText(e, "FriendlyName"), OptionalInventoryText(e, "Class")));

        // ΔΙΟΡΘΩΣΗ (βλ. HANDOFF.md §0.4ιβ - ο ps1 original ΔΕΝ έχει confirm dialog εδώ, το πιο
        // επικίνδυνο, ανεπιβεβαίωτο σημείο όλης της καρτέλας) - το confirm dialog είναι στο UI layer.
        public static Task<bool> RemoveGhostDeviceAsync(string instanceId) =>
            RunPsForSuccessAsync($"Remove-PnpDevice -InstanceId '{instanceId.Replace("'", "''")}' -Confirm:$false -ErrorAction Stop");

        // ===== Χρονοδιάγραμμα Εκκίνησης (roadmap "Χρονοδιάγραμμα εκκίνησης") =====
        // Event ID 100 στο "Microsoft-Windows-Diagnostics-Performance/Operational" log είναι το
        // επίσημο, τεκμηριωμένο Windows boot-performance event (το ΙΔΙΟ που τροφοδοτεί το Reliability
        // Monitor) - BootTime σε ms μέσα στο EventData. ΣΚΟΠΙΜΑ ΧΩΡΙΣ πλήρες οπτικό Gantt-timeline ανά
        // εφαρμογή εκκίνησης (δεν υπάρχει αξιόπιστη, τεκμηριωμένη ανά-εφαρμογή στιγμή εκκίνησης σε αυτό
        // το event - θα ήταν εικασία) - δείχνει ΜΟΝΟ πραγματικά δεδομένα: συνολικός χρόνος εκκίνησης
        // ανά εκκίνηση, τελευταίες N φορές, ώστε να φαίνεται τάση (πιο αργή εκκίνηση με τον καιρό).
        public record BootTimeEntry(DateTime When, double Seconds);

        public static System.Collections.Generic.IReadOnlyList<BootTimeEntry> GetRecentBootTimes(int max = 10,
            System.Threading.CancellationToken ct = default)
        {
            var results = new System.Collections.Generic.List<BootTimeEntry>();
            if (max <= 0) return results;
            max = Math.Min(max, 100);
            ct.ThrowIfCancellationRequested();
            var query = new EventLogQuery("Microsoft-Windows-Diagnostics-Performance/Operational", PathType.LogName,
                "*[System[(EventID=100)]]") { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            // Bound even malformed records, and never fetch one extra native handle after the limit.
            for (int inspected = 0; inspected < max * 20 && results.Count < max; inspected++)
            {
                ct.ThrowIfCancellationRequested();
                using var entry = reader.ReadEvent();
                if (entry == null) return results;
                if (ParseBootTime(entry.ToXml(), entry.TimeCreated) is { } parsed) results.Add(parsed);
            }
            ct.ThrowIfCancellationRequested();
            if (results.Count < max) throw new InvalidDataException("Boot event scan limit reached.");
            return results;
        }

        // Home's optional trend must not turn a missing/disabled Event Log into a fatal
        // UI error, nor manufacture a zero-duration boot. Advanced inventory remains strict.
        internal static double? ReadBootTrend(System.Threading.CancellationToken ct,
            Func<System.Threading.CancellationToken, System.Collections.Generic.IReadOnlyList<BootTimeEntry>>? read = null)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var entries = (read ?? (token => GetRecentBootTimes(10, token)))(ct);
                ct.ThrowIfCancellationRequested();
                return BootTrendPercent(entries);
            }
            catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                ct.ThrowIfCancellationRequested();
                Trace.TraceWarning("Boot trend unavailable: " + ex.GetType().Name);
                return null;
            }
        }

        internal static double? BootTrendPercent(System.Collections.Generic.IReadOnlyList<BootTimeEntry> entries)
        {
            if (entries.Count < 2 || entries.Any(b => !double.IsFinite(b.Seconds) || b.Seconds < 0)) return null;
            var ordered = entries.OrderBy(b => b.When).ToArray();
            int half = ordered.Length / 2;
            var older = ordered.Take(half).Average(b => b.Seconds);
            var newer = ordered.Skip(ordered.Length - half).Average(b => b.Seconds);
            if (older <= 0.1) return null;
            var percent = (older - newer) / older * 100.0;
            return double.IsFinite(percent) ? percent : null;
        }

        internal static BootTimeEntry? ParseBootTime(string xml, DateTime? when)
        {
            if (!when.HasValue) return null;
            try
            {
                var document = XDocument.Parse(xml);
                if (document.Root == null) return null;
                var ns = document.Root.GetDefaultNamespace();
                var value = document.Descendants(ns + "Data").FirstOrDefault(d => (string?)d.Attribute("Name") == "BootTime")?.Value;
                if (!double.TryParse(value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var ms) || !double.IsFinite(ms) || ms < 0)
                    return null;
                return new BootTimeEntry(when.Value, Math.Round(ms / 1000.0, 1));
            }
            catch (System.Xml.XmlException) { return null; }
        }

        // ===== Προγραμματισμένη Συντήρηση (roadmap) =====
        // Εβδομαδιαία, μέσω μιας πραγματικής εργασίας του Windows Task Scheduler (ΟΧΙ ένα background
        // timer μέσα στην ίδια την εφαρμογή - θα χρειαζόταν η εφαρμογή να τρέχει συνέχεια, αντίθετο με
        // τη στόχευση "Ελαφρύτερη εφαρμογή" αλλού σε αυτό το project) - καλεί το ίδιο exe με
        // "--auto-maintenance" (βλ. App.xaml.cs), /rl highest ώστε να τρέχει elevated χωρίς προτροπή
        // UAC (ο ίδιος μηχανισμός που χρησιμοποιεί ήδη η ίδια η εφαρμογή μέσω app.manifest όταν την
        // ανοίγει ο χρήστης).
        private const string ScheduledMaintenanceTaskName = "OptimizerWpf_WeeklyMaintenance";

        public static async Task<bool> SetScheduledMaintenanceAsync(bool enabled)
        {
            // 6.1.0 - XML εργασία (TaskSchedulerService) αντί για `schtasks /Create` ορίσματα: οι εργασίες
            // του CLI δεν τρέχουν σε laptop με μπαταρία (προεπιλεγμένος περιορισμός).
            if (!enabled) return await TaskSchedulerService.DeleteAsync(ScheduledMaintenanceTaskName);

            var xml = ExpectedScheduledMaintenanceXml();
            return xml != null && await TaskSchedulerService.CreateAsync(ScheduledMaintenanceTaskName, xml);
        }

        private static string? ExpectedScheduledMaintenanceXml()
        {
            var exePath = Environment.ProcessPath;
            // HighestAvailable tasks must only target a protected executable.
            if (string.IsNullOrWhiteSpace(exePath) || !SecureStorage.IsProtectedExecutable(exePath)) return null;
            return TaskSchedulerService.BuildWeeklyTaskXml(exePath, "--auto-maintenance",
                TaskSchedulerService.CurrentUserId(), "GearWin - weekly maintenance");
        }

        internal static async Task<bool> VerifyScheduledMaintenanceAsync()
        {
            try
            {
                if (!AppSettingsService.ScheduledMaintenanceOptedIn()) return false;
                var xml = ExpectedScheduledMaintenanceXml();
                return xml != null && await TaskSchedulerService.VerifyRegistrationAsync(ScheduledMaintenanceTaskName, xml)
                    && AppSettingsService.ScheduledMaintenanceOptedIn();
            }
            catch { return false; }
        }

        // Καλείται ΜΟΝΟ από το App.xaml.cs όταν η εφαρμογή ξεκινά με --auto-maintenance (headless, καμία
        // οθόνη) - ίδια λογική με το "Διόρθωση Όλων" κουμπί της Αρχικής (ΜΟΝΟ ο ασφαλής, αναστρέψιμος
        // καθαρισμός temp - ΠΟΤΕ αυτόματο SFC/DISM/registry σε μια απρόσεκτη, χωρίς επίβλεψη εκτέλεση),
        // με απλό αρχείο καταγραφής αφού δεν υπάρχει UI να δείξει τι έγινε.
        internal static int ScheduledMaintenanceDecision(bool optedIn, HealthResult result)
            => !optedIn ? 0 : !result.IsComplete ? 2 :
                result.Issues.Any(issue => issue.FixType == "Storage") ? 1 : 0;

        public static int RunScheduledMaintenance()
        {
            if (!AppSettingsService.ScheduledMaintenanceOptedIn()) return 0;
            var log = new System.Text.StringBuilder();
            int exit = 0;
            log.AppendLine($"=== GearWin scheduled maintenance - {DateTime.Now:yyyy-MM-dd HH:mm} ===");
            try
            {
                var result = HealthScoreService.ComputeAsync(priority: CorePriority.Background).GetAwaiter().GetResult();
                log.AppendLine($"Health score before: {result.DisplayScore}");
                var decision = ScheduledMaintenanceDecision(AppSettingsService.ScheduledMaintenanceOptedIn(), result);
                if (decision == 2)
                {
                    exit = 2;
                    log.AppendLine("Skipped: health inventory incomplete.");
                }
                else if (decision == 1)
                {
                    var removed = SystemMaintenanceService.ScheduledCleanAsync().GetAwaiter().GetResult();
                    log.AppendLine($"Deleted logical bytes: {removed}. Active, recent, redirected and inaccessible files skipped.");
                }
                else log.AppendLine("No confirmed storage issue or opt-in withdrawn - no cleanup.");
            }
            catch (PartialCleanupException partial)
            {
                exit = 2;
                log.AppendLine($"Partial cleanup; confirmed logical bytes removed: {partial.BytesRemoved}.");
            }
            catch (OperationCanceledException) { exit = 2; log.AppendLine("Maintenance not admitted or opt-in withdrawn."); }
            catch (Exception ex) { exit = 1; log.AppendLine($"Error: {ex.GetType().Name}"); }

            try { WriteUnattendedLog("ScheduledMaintenanceLog.txt", log.ToString()); }
            catch { if (exit == 0) exit = 1; }
            return exit;
        }

        // Elevated unattended jobs must not write through links or paths controlled by
        // an unelevated account. The same protected storage owns both maintenance logs.
        internal static string WriteUnattendedLog(string fileName, string text, bool append = false)
        {
            if (fileName is not ("ScheduledMaintenanceLog.txt" or "auto-updates.log") &&
                !(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" &&
                  Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted" &&
                  System.Text.RegularExpressions.Regex.IsMatch(fileName ?? "", @"\AGearWinFixture-[a-f0-9]{32}\.log\z")))
                throw new ArgumentException("Unrecognized unattended log name.", nameof(fileName));
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var sid = identity.User?.Value ?? throw new IOException("Cannot identify maintenance owner.");
            var dir = Path.Combine(SecureStorage.RootDir, "MaintenanceLogs", sid);
            SecureStorage.SecureDirectory(dir);
            var path = Path.Combine(dir, fileName);
            // Bound reading as well as writing. The protected directory cannot be
            // replaced by a normal user; reject an unexpected or redirected log.
            string earlier = "";
            if (File.Exists(path))
            {
                if (!SecureStorage.IsProtectedFile(path)) throw new IOException("Untrusted maintenance log.");
                if (append)
                {
                    if (new FileInfo(path).Length > 4L * 256 * 1024) throw new IOException("Unexpected unattended log size.");
                    earlier = File.ReadAllText(path);
                }
            }
            text = BoundedLog(earlier, text);
            AppSettingsService.WriteIfChanged(path, text, null);
            ProtectedOperationJournal.SetTrustedOwner(path);
            if (!SecureStorage.IsProtectedFile(path)) throw new IOException("Untrusted maintenance log.");
            return path;
        }

        internal static string BoundedLog(string earlier, string added, int limit = 256 * 1024)
        {
            if (limit <= 0) throw new ArgumentOutOfRangeException(nameof(limit));
            if (added.Length >= limit) return added[^limit..];
            int keep = Math.Min(earlier.Length, limit - added.Length);
            return earlier[^keep..] + added;
        }

        // ===== Προγραμματισμένες Εργασίες (roadmap "Προβολή Προγραμματισμένων Εργασιών") =====
        // ΣΚΟΠΙΜΑ φιλτράρει ΕΞΩ τις εργασίες κάτω από \Microsoft\Windows\ (εκατοντάδες, όλες επίσημες
        // εργασίες των ίδιων των Windows - θόρυβος, όχι το "γνωστό σημείο επιμονής ανεπιθύμητου
        // λογισμικού" που περιγράφει το roadmap item). Δείχνει μόνο τις εργασίες τρίτων (root \ και
        // custom φακέλους) - εκεί βρίσκονται σχεδόν πάντα οι ύποπτες/ανεπιθύμητες καταχωρήσεις.
        public static async Task<System.Collections.Generic.IReadOnlyList<ScheduledTaskInfo>> ScanScheduledTasksAsync()
        {
            const string script = "ConvertTo-Json -Compress -InputObject @(Get-ScheduledTask | Where-Object { $_.TaskPath -notlike '\\Microsoft\\Windows\\*' } | " +
                                   "Select-Object TaskName, TaskPath, State, @{N='Author';E={$_.Principal.UserId}})";
            return ParseScheduledInventory(await RunPsCaptureAsync(script).ConfigureAwait(false));
        }

        internal static System.Collections.Generic.IReadOnlyList<ScheduledTaskInfo> ParseScheduledInventory(string output) =>
            ParseInventory(output, e =>
            {
                var state = TaskStateToString(e.GetProperty("State"));
                if (state is not ("Disabled" or "Queued" or "Ready" or "Running"))
                    throw new InvalidDataException("Unknown task state.");
                return new ScheduledTaskInfo(RequiredInventoryText(e, "TaskName"),
                    RequiredInventoryText(e, "TaskPath"), state, OptionalInventoryText(e, "Author"));
            });

        private static System.Collections.Generic.IReadOnlyList<T> ParseInventory<T>(string output, Func<JsonElement, T> parse)
        {
            // The producer always emits an array. Blank/partial/malformed output is never a successful empty scan.
            using var document = JsonDocument.Parse(output);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Inventory is not an array.");
            return document.RootElement.EnumerateArray().Select(parse).ToList();
        }

        private static string RequiredInventoryText(JsonElement row, string property)
        {
            string? value = row.GetProperty(property).GetString();
            if (string.IsNullOrWhiteSpace(value)) throw new InvalidDataException("Missing inventory identity.");
            return value;
        }

        private static string OptionalInventoryText(JsonElement row, string property) =>
            row.TryGetProperty(property, out var value) ? value.GetString() ?? "" : "";

        // ΔΙΟΡΘΩΣΗ - ίδια ρίζα με το IsFeatureStateEnabled παραπάνω: το PowerShell's ConvertTo-Json
        // δεν σειριοποιεί πάντα το TaskState enum ως string - ζωντανά επιβεβαιωμένο ότι "The requested
        // operation requires an element of type 'String', but the target element has type 'Number'"
        // εμφανιζόταν εδώ (μη διαχειρίσιμο InvalidOperationException, ΟΧΙ JsonException - το catch
        // παραπάνω δεν το έπιανε), σκάζοντας ΟΛΟΚΛΗΡΗ τη σάρωση Προγραμματισμένων Εργασιών. Οι αριθμητικές
        // τιμές του TaskState enum (Microsoft.PowerShell.ScheduledTasks) είναι τεκμηριωμένες: 0=Unknown,
        // 1=Disabled, 2=Queued, 3=Ready, 4=Running.
        private static string TaskStateToString(JsonElement el) => el.ValueKind switch
        {
            JsonValueKind.String => el.GetString() ?? "",
            JsonValueKind.Number when el.TryGetInt32(out var n) => n switch
            {
                0 => "Unknown", 1 => "Disabled", 2 => "Queued", 3 => "Ready", 4 => "Running", _ => n.ToString(),
            },
            _ => "",
        };

        public static Task<bool> SetScheduledTaskEnabledAsync(string taskName, string taskPath, bool enabled) =>
            RunPsForSuccessAsync($"{(enabled ? "Enable" : "Disable")}-ScheduledTask -TaskName '{taskName.Replace("'", "''")}' -TaskPath '{taskPath.Replace("'", "''")}'");

        // ===== helpers =====

        private static async Task<string> RunPsCaptureAsync(string command)
        {
            var (output, error) = await RunPsCaptureWithErrorAsync("$ErrorActionPreference = 'Stop'; " + command).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(output))
                throw new InvalidDataException("Inventory was not confirmed.");
            return output;
        }

        // ΝΕΟ - χρήστης ανέφερε: "η ανανέωση της λίστας προσθέτων λειτουργιών βγάζει ότι δεν τρέχει η
        // εφαρμογή ως Διαχειριστής ΕΝΩ τρέχει". Το ΠΑΡΑΠΑΝΩ RunPsCaptureAsync διαβάζει ΜΟΝΟ
        // StandardOutput - όποτε το PowerShell γράφει ένα σφάλμα στο StandardError (π.χ. πραγματικό
        // πρόβλημα με το DISM/component store, ΟΧΙ πραγματικά elevation), το stdout μένει κενό, το
        // JSON parsing αποτυγχάνει, και το UI έδειχνε ΠΑΝΤΑ το ίδιο ΕΙΚΑΣΤΙΚΟ μήνυμα "τρέξε ως
        // Διαχειριστής" - ΛΑΘΟΣ διάγνωση όταν η εφαρμογή ΕΙΝΑΙ ήδη elevated. Αυτή η εκδοχή διαβάζει
        // ΚΑΙ το StandardError, ώστε το ScanAllFeaturesAsync να μπορεί να δείξει το ΠΡΑΓΜΑΤΙΚΟ μήνυμα
        // σφάλματος αντί για μια σταθερή εικασία.
        // ΔΙΟΡΘΩΣΗ #2 (εντοπίστηκε ζωντανά κατά τον έλεγχο της παραπάνω διόρθωσης): το πραγματικό
        // κείμενο σφάλματος εμφανιζόταν ΑΛΛΟΙΩΜΕΝΟ (τυχαίοι χαρακτήρες ◆) αντί για αναγνώσιμο - το
        // Windows PowerShell 5.1 γράφει το StandardError/Output στην ΚΩΔΙΚΟΣΕΛΙΔΑ κονσόλας (OEM/ANSI)
        // από προεπιλογή, ΟΧΙ σε UTF-8, όποτε γίνεται redirect - το .NET πλευρά διάβαζε τα ΙΔΙΑ bytes
        // σαν UTF-8 (StandardErrorEncoding=UTF8 παρακάτω), παράγοντας mojibake για ΚΑΘΕ μη-ASCII
        // χαρακτήρα (π.χ. γερμανικά umlauts στο μήνυμα του DISM). Λύση: το ίδιο το PowerShell script
        // θέτει ρητά [Console]::OutputEncoding=UTF8 ΠΡΙΝ εκτελέσει την πραγματική εντολή, ώστε τα
        // bytes που γράφει να ταιριάζουν ΠΡΑΓΜΑΤΙΚΑ με αυτό που περιμένει να διαβάσει η πλευρά .NET.
        private static async Task<(string Output, string Error)> RunPsCaptureWithErrorAsync(string command)
        {
            var (success, output) = await RecoveryMetadataProbe.ReadPowerShellInventoryAsync(command).ConfigureAwait(false);
            return success ? (output, "") : ("", output);
        }

        private static Task<bool> RunPsForSuccessAsync(string command) =>
            BoundedProcessOutput.RunPowerShellMutationAsync(command);
    }

    // Ελάχιστο P/Invoke wrapper για AdjustTokenPrivileges - port του .NET custom interop type που
    // χρησιμοποιεί το ps1 original (NativeSysInterop.TokenManipulator).
    internal static class TokenPrivilege
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct LUID { public uint LowPart; public int HighPart; }

        [StructLayout(LayoutKind.Sequential)]
        private struct LUID_AND_ATTRIBUTES { public LUID Luid; public uint Attributes; }

        [StructLayout(LayoutKind.Sequential)]
        private struct TOKEN_PRIVILEGES { public uint PrivilegeCount; public LUID_AND_ATTRIBUTES Privilege; }

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr h, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool LookupPrivilegeValue(string? host, string name, out LUID luid);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES newState, uint bufLen, IntPtr prev, IntPtr ret);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        private const uint TOKEN_ADJUST_PRIVILEGES = 0x20, TOKEN_QUERY = 0x8, SE_PRIVILEGE_ENABLED = 0x2;

        public static bool Enable(string privilege)
        {
            try
            {
                using var process = Process.GetCurrentProcess();
                if (!OpenProcessToken(process.Handle, TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out var token)) return false;
                try
                {
                    if (!LookupPrivilegeValue(null, privilege, out var luid)) return false;
                    var tp = new TOKEN_PRIVILEGES { PrivilegeCount = 1, Privilege = new LUID_AND_ATTRIBUTES { Luid = luid, Attributes = SE_PRIVILEGE_ENABLED } };
                    return AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero)
                        && Marshal.GetLastWin32Error() == 0;
                }
                finally { CloseHandle(token); }
            }
            catch { return false; }
        }
    }
}
