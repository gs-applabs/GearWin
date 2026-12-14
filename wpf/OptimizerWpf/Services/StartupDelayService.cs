using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using Microsoft.Win32;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    // ΝΕΟ (6.1.0) - καθυστέρηση εκκίνησης προγραμμάτων: αντί να ξεκινούν όλα μαζί με την είσοδο στα
    // Windows, ένα πρόγραμμα της λίστας εκκίνησης μπορεί να ξεκινά N δευτερόλεπτα αργότερα. Τεχνική:
    // δημιουργείται προγραμματισμένη εργασία (Task Scheduler XML, LogonTrigger + Delay, χωρίς περιορισμούς μπαταρίας) που τρέχει την ίδια εντολή και
    // η αρχική καταχώρηση εκκίνησης απενεργοποιείται (SystemService.SetStartupItemEnabled - αναστρέψιμο).
    // Η "Αφαίρεση" σβήνει την εργασία και ξαναενεργοποιεί την αρχική καταχώρηση.
    public static class StartupDelayService
    {
        public const string TaskFolder = "GearWinDelayed";

        public static string FormatDelay(int seconds)
        {
            seconds = Math.Clamp(seconds, 5, 599 * 60 + 59);
            return $"{seconds / 60:0000}:{seconds % 60:00}";
        }

        public static string BuildTaskName(string startupItemName)
        {
            var safe = Regex.Replace(startupItemName, @"[^\w\-\. ]", "_").Trim();
            if (safe.Length == 0) safe = "item";
            return $@"{TaskFolder}\{safe}";
        }

        internal static string BuildScopedTaskName(string startupItemName, string userSid)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(userSid + "\n" + startupItemName.ToUpperInvariant());
            return TaskFolder + "\\User-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        }

        private static string UserSid()
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.User?.Value ?? throw new InvalidOperationException("Missing user identity.");
        }

        public static IReadOnlyDictionary<string, int> Delays => AppSettingsService.Current.DelayedStartupSeconds;

        internal sealed record StartupValue(string Raw, int Kind, string Command)
        {
            internal bool Valid => !string.IsNullOrWhiteSpace(Raw) && Raw.Length <= 8192 &&
                !Raw.Contains('\0') && Command.Length is > 0 and <= 8192 && !Command.Contains('\0') &&
                Kind is (int)RegistryValueKind.String or (int)RegistryValueKind.ExpandString;
        }

        internal sealed record DelayCheckpoint(string Name, string Sid, StartupValue Original, int Seconds, bool TaskDeleted = false)
        {
            internal bool Valid => !string.IsNullOrWhiteSpace(Name) && Name.Length <= 256 && !Name.Any(char.IsControl) &&
                Sid.Length is > 0 and <= 184 && Original is { Valid: true } && Seconds is >= 5 and <= 3600;
        }

        private static string Scope()
        {
            var id = BuildScopedTaskName("scope", UserSid()).Split('\\')[1];
            return Path.Combine(SecureStorage.RootDir, "startup-delay-v1", id);
        }

        private static string PathFor(string name) =>
            Path.Combine(Scope(), BuildScopedTaskName(name, UserSid()).Split('\\')[1] + ".json");

        private static StartupValue? ReadValue(string name, bool enabled)
        {
            var path = SystemService.StartupMovePaths(!enabled).Source;
            using var key = Registry.CurrentUser.OpenSubKey(path);
            if (key == null) return null;
            var raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (raw == null && !key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)) return null;
            if (raw is not string text || key.GetValue(name) is not string command)
                throw new IOException("Startup registration type changed.");
            var value = new StartupValue(text, (int)key.GetValueKind(name), command);
            if (!value.Valid) throw new IOException("Invalid startup registration.");
            return value;
        }

        internal static bool CanRestore(StartupValue original, StartupValue? enabled, StartupValue? disabled) =>
            (enabled != null || disabled != null) &&
            (enabled == null || enabled == original) && (disabled == null || disabled == original);

        private static string TaskXml(DelayCheckpoint state)
        {
            var (exe, args) = TaskSchedulerService.SplitCommand(state.Original.Command);
            return TaskSchedulerService.BuildLogonTaskXml(exe, args, state.Seconds, state.Sid,
                "GearWin - delayed startup: " + state.Name, elevated: false);
        }

        private static DelayCheckpoint? Read(string path) => ProtectedOperationJournal.Read<DelayCheckpoint>(path,
            s => s.Valid && s.Sid == UserSid() && string.Equals(PathFor(s.Name), path, StringComparison.OrdinalIgnoreCase));

        private static string[] JournalFiles()
        {
            var dir = Scope();
            try { _ = File.GetAttributes(dir); }
            catch (FileNotFoundException) { return Array.Empty<string>(); }
            catch (DirectoryNotFoundException) { return Array.Empty<string>(); }
            if (!SecureStorage.IsDirectoryAdminOnlyWritable(dir)) throw new IOException("Untrusted startup recovery directory.");
            return Directory.GetFiles(dir, "*.json");
        }

        // Settings are only the UI projection. A durable checkpoint is the
        // recovery authority; legacy delay records require explicit review.
        internal static bool HasTrackedOrLegacy => JournalFiles().Length != 0 || Delays.Count != 0;

        public static async Task<bool> ApplyDelayAsync(StartupItem item, int seconds)
        {
            using var lease = await GearWinCore.EnterAsync(CoreWork.StartupChange);
            if (item.Location != "HKCU" || item.IsDisabled || Delays.ContainsKey(item.Name) ||
                string.IsNullOrWhiteSpace(item.Name) || item.Name.Length > 256 || item.Name.Any(char.IsControl) ||
                seconds < 5 || seconds > 3600) return false;
            var path = PathFor(item.Name);
            if (Read(path) != null) return false;
            var task = BuildScopedTaskName(item.Name, UserSid());
            if (await TaskSchedulerService.ExistsAsync(task)) return false;
            var original = ReadValue(item.Name, true);
            if (original == null || original.Command != item.Command || ReadValue(item.Name, false) != null) return false;
            var (exe, _) = TaskSchedulerService.SplitCommand(original.Command);
            if (!Path.IsPathFullyQualified(exe) || !File.Exists(exe) ||
                !string.Equals(Path.GetExtension(exe), ".exe", StringComparison.OrdinalIgnoreCase) ||
                !MaintenancePaths.IsOrdinaryLocalPath(exe)) return false;
            var state = new DelayCheckpoint(item.Name, UserSid(), original, seconds);
            ProtectedOperationJournal.Save(path, state, s => s.Valid);
            // Never replace a task. On uncertain creation or interruption the
            // checkpoint stays; no blind deletion of an unverified task.
            if (!await TaskSchedulerService.CreateAsync(task, TaskXml(state), replace: false) ||
                !await TaskSchedulerService.VerifyDelayedRegistrationAsync(task, TaskXml(state))) return false;
            if (ReadValue(item.Name, true) != original || ReadValue(item.Name, false) != null ||
                !SystemService.SetStartupItemEnabled(item, false)) return false;
            if (ReadValue(item.Name, true) != null || ReadValue(item.Name, false) != original) return false;
            AppSettingsService.Current.DelayedStartupSeconds[item.Name] = seconds;
            return AppSettingsService.TrySave();
        }

        public static async Task<bool> RemoveDelayAsync(StartupItem item)
        {
            using var lease = await GearWinCore.EnterAsync(CoreWork.StartupChange);
            if (item.Location != "HKCU" || string.IsNullOrWhiteSpace(item.Name) ||
                item.Name.Length > 256 || item.Name.Any(char.IsControl)) return false;
            var path = PathFor(item.Name);
            var state = Read(path);
            if (state == null)
            {
                // Older saved entries have no protected checkpoint. Only an
                // explicit removal may adopt one after checking the exact
                // disabled registration and complete least-privilege task.
                if (!item.IsDisabled || !Delays.TryGetValue(item.Name, out int seconds)) return false;
                var original = ReadValue(item.Name, false);
                if (original == null || original.Command != item.Command || ReadValue(item.Name, true) != null) return false;
                state = new DelayCheckpoint(item.Name, UserSid(), original, seconds);
                if (!state.Valid || !await TaskSchedulerService.VerifyDelayedRegistrationAsync(
                    BuildScopedTaskName(state.Name, state.Sid), TaskXml(state))) return false;
                ProtectedOperationJournal.Save(path, state, s => s.Valid);
            }
            return await RestoreOneAsync(path, state);
        }

        // Caller already owns the core heavy mutation lease. Enable the
        // original registration first; never discard the only startup route.
        private static async Task<bool> RestoreOneAsync(string path, DelayCheckpoint state)
        {
            var task = BuildScopedTaskName(state.Name, state.Sid);
            if (!state.TaskDeleted &&
                !await TaskSchedulerService.VerifyDelayedRegistrationAsync(task, TaskXml(state))) return false;
            var enabled = ReadValue(state.Name, true);
            var disabled = ReadValue(state.Name, false);
            if (!CanRestore(state.Original, enabled, disabled)) return false;
            if (disabled != null && !SystemService.SetStartupItemEnabled(
                new StartupItem(state.Name, state.Original.Command, "HKCU", true), true)) return false;
            if (ReadValue(state.Name, true) != state.Original || ReadValue(state.Name, false) != null) return false;
            if (!state.TaskDeleted)
            {
                if (!await TaskSchedulerService.VerifyDelayedRegistrationAsync(task, TaskXml(state)) ||
                    !await TaskSchedulerService.DeleteAsync(task)) return false;
                // Successful delete response is recorded before clearing UI
                // settings. An uncertain delete is never marked completed.
                state = state with { TaskDeleted = true };
                ProtectedOperationJournal.Save(path, state, s => s.Valid, replace: true);
            }
            if (await TaskSchedulerService.ExistsAsync(task)) return false;
            AppSettingsService.Current.DelayedStartupSeconds.Remove(state.Name);
            if (!AppSettingsService.TrySave()) return false;
            File.Delete(path);
            return true;
        }

        internal static async Task RestoreTrackedUnderCoreAsync()
        {
            var failures = new List<Exception>();
            foreach (var path in JournalFiles())
            {
                try
                {
                    var state = Read(path);
                    if (state != null && !await RestoreOneAsync(path, state))
                        throw new IOException("Delayed startup recovery could not be verified.");
                }
                catch (Exception ex) { failures.Add(ex); }
            }
            if (Delays.Count != 0) failures.Add(new IOException("Legacy or unresolved startup delays require explicit review."));
            if (failures.Count != 0) throw new AggregateException("Delayed startup recovery incomplete.", failures);
        }
    }
}
