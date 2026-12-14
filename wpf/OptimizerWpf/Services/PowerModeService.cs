using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Text.Json;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    // A durable, allowlisted snapshot is written before the first mutation.
    // Restore only values still owned by the profile; never reset unrelated user changes.
    public static class PowerModeService
    {
        private static readonly object Gate = new();
        private static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
        private static readonly Guid High = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");

        private sealed record Setting(bool Machine, string Path, string Name, int Applied);
        // Missing members must not deserialize into the default value (false/0)
        // and be mistaken for an explicitly absent original registry entry.
        private sealed record Previous(
            [property: System.Text.Json.Serialization.JsonRequired] bool Exists,
            [property: System.Text.Json.Serialization.JsonRequired] int Value);
        private sealed record Snapshot(
            [property: System.Text.Json.Serialization.JsonRequired] string Mode,
            [property: System.Text.Json.Serialization.JsonRequired] Guid OriginalPlan,
            [property: System.Text.Json.Serialization.JsonRequired] Previous[] Values,
            bool? Committed = null, int? Attempted = null);

        // Security policy, desktop appearance, menu delays, HAGS and capture settings
        // are independent user choices, not prerequisites for a performance profile.
        private static readonly Setting[] Office = Array.Empty<Setting>();
        private static readonly Setting[] Gaming =
        {
            new(false, @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1),
            new(false, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1),
        };

        [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);

        internal static Guid GetPlan()
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out var ptr) != 0 || ptr == IntPtr.Zero)
                throw new IOException("Cannot read the active power plan.");
            try { return Marshal.PtrToStructure<Guid>(ptr); }
            finally { LocalFree(ptr); }
        }

        internal static void SetPlan(Guid plan)
        {
            if (GetPlan() == plan) return;
            if (PowerSetActiveScheme(IntPtr.Zero, ref plan) != 0 || GetPlan() != plan)
                throw new IOException("Cannot apply the requested power plan.");
        }

        public static bool SetBalancedPlan() { lock (Gate) { try { using var lease = UltimatePlanJournal.PowerLease(); SetPlan(Balanced); return true; } catch { return false; } } }
        public static bool SetHighPerformancePlan() { lock (Gate) { try { using var lease = UltimatePlanJournal.PowerLease(); SetPlan(High); return true; } catch { return false; } } }

        private static string SnapshotPath()
        {
            var root = SecureStorage.RootDir;
            if (Directory.Exists(root) && (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Unsafe profile storage.");
            SecureStorage.EnsureRoot();
            if (!SecureStorage.IsDirectoryAdminOnlyWritable(root))
                throw new IOException("Profile storage is not protected.");
            using var identity = WindowsIdentity.GetCurrent();
            var sid = identity.User?.Value ?? throw new IOException("Cannot identify the Windows user.");
            var file = Path.Combine(root, "PowerProfile-" + sid + ".json");
            if (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Unsafe profile snapshot.");
            return file;
        }

        private static Setting[] Settings(string mode) => mode switch
        {
            "Office" => Office,
            "Gaming" => Gaming,
            _ => throw new InvalidDataException("Unknown profile.")
        };

        private static Guid Target(string mode) => mode == "Office" ? Balanced : High;
        private static RegistryKey Hive(Setting s) => s.Machine ? Registry.LocalMachine : Registry.CurrentUser;

        private static Previous Read(Setting setting)
        {
            using var key = Hive(setting).OpenSubKey(setting.Path);
            var value = key?.GetValue(setting.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value == null)
            {
                if (key != null && key.GetValueNames().Any(name => name.Equals(setting.Name, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Profile registry value is unreadable, not absent.");
                return new(false, 0);
            }
            if (value is not int number || key!.GetValueKind(setting.Name) != RegistryValueKind.DWord)
                throw new IOException("Unexpected existing registry value type.");
            return new(true, number);
        }

        private static void Write(Setting setting, Previous value)
        {
            using var key = value.Exists ? Hive(setting).CreateSubKey(setting.Path) : Hive(setting).OpenSubKey(setting.Path, writable: true);
            if (value.Exists)
            {
                if (key == null) throw new IOException("Cannot open profile registry key.");
                key.SetValue(setting.Name, value.Value, RegistryValueKind.DWord);
            }
            else key?.DeleteValue(setting.Name, false);
            key?.Flush();
            if (Read(setting) != value) throw new IOException("Profile registry change could not be verified.");
        }

        internal static bool StillOwned(bool exists, int value, int applied) => exists && value == applied;

        private static bool ValidSnapshot(Snapshot state) =>
            state.Mode is "Office" or "Gaming" && state.OriginalPlan != Guid.Empty &&
            state.Values != null && state.Values.Length == Settings(state.Mode).Length &&
            state.Values.All(value => value != null && (value.Exists || value.Value == 0)) &&
            (state.Attempted == null || state.Attempted >= 0 && state.Attempted <= state.Values.Length + 1 &&
                (state.Committed != true || state.Attempted == state.Values.Length + 1));

        private static Snapshot? Load(string path) =>
            ProtectedOperationJournal.Read<Snapshot>(path, ValidSnapshot);

        // Array-valued legacy snapshots need structural, not record reference,
        // comparison. Preserve the on-disk schema and validate actual readback.
        internal static bool ValidSnapshotJson(string json)
        {
            try
            {
                using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
                _ = ProtectedOperationJournal.Parse<Snapshot>(stream, ValidSnapshot);
                return true;
            }
            catch (InvalidDataException) { return false; }
        }

        private static void Persist(string path, Snapshot state, bool replace = false)
        {
            if (!ValidSnapshot(state)) throw new InvalidDataException("Invalid profile snapshot.");
            if (replace && Load(path) == null) throw new IOException("Missing profile snapshot.");
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool owned = false;
            try
            {
                using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    owned = true;
                    JsonSerializer.Serialize(stream, state);
                    stream.Flush(flushToDisk: true);
                }
                ProtectedOperationJournal.SetTrustedOwner(tmp);
                if (!SecureStorage.IsProtectedFile(tmp)) throw new IOException("Profile journal is not protected.");
                File.Move(tmp, path, overwrite: replace);
                owned = false;
                var actual = Load(path);
                if (actual == null || actual.Mode != state.Mode || actual.OriginalPlan != state.OriginalPlan ||
                    actual.Committed != state.Committed || actual.Attempted != state.Attempted || !actual.Values.SequenceEqual(state.Values))
                    throw new IOException("Profile journal readback failed.");
            }
            finally { if (owned) File.Delete(tmp); }
        }

        private static void Restore(string path, Snapshot state)
        {
            var settings = Settings(state.Mode);
            int admitted = state.Attempted ?? settings.Length + 1; // legacy journal schema
            // Each member rechecks ownership at execution time. A failed
            // registry restore must not prevent independent admitted recovery.
            var members = settings.Take(AdmittedRegistryCount(admitted, settings.Length)).Select((setting, index) => (Action)(() =>
            {
                var current = Read(setting);
                if (StillOwned(current.Exists, current.Value, setting.Applied) && current != state.Values[index])
                    Write(setting, state.Values[index]);
            })).ToArray();
            RestoreOwnedMembers(members, () =>
            {
                if (admitted > 0 && GetPlan() == Target(state.Mode)) SetPlan(state.OriginalPlan);
            }, () => File.Delete(path));
        }

        internal static int AdmittedRegistryCount(int admitted, int settingsCount) => Math.Clamp(admitted - 1, 0, settingsCount);

        internal static bool TryAdmitStep(int count, Action<int> persist, Func<bool> stillOriginal)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            persist(count);
            if (stillOriginal()) return true;
            persist(count - 1);
            return false;
        }

        internal static void RestoreOwnedMembers(System.Collections.Generic.IReadOnlyList<Action> members, Action restorePlan, Action complete)
        {
            // Do not restore the outer power-plan layer until all its registry
            // members are reconciled; an incomplete inner layer keeps its journal.
            GroupedRegistryTweaks.RestoreAll(members, restore => restore());
            restorePlan();
            complete();
        }

        private static bool MatchesApplied(Snapshot state)
        {
            if (GetPlan() != Target(state.Mode)) return false;
            return Settings(state.Mode).All(setting => Read(setting) == new Previous(true, setting.Applied));
        }

        // Old snapshots have no commit marker. Do not silently overwrite an externally
        // changed profile or assume that a pre-crash partial application was successful.
        internal static bool IsConfirmedActive(bool? committed, bool matchesApplied) =>
            committed != false && matchesApplied;

        internal static bool HasSavedProfileUnderPowerLease() => Load(SnapshotPath()) != null;

        internal static bool HasSavedProfile()
        {
            lock (Gate) { using var lease = UltimatePlanJournal.PowerLease(); return HasSavedProfileUnderPowerLease(); }
        }

        private static void Enable(string mode)
        {
            lock (Gate)
            {
                using var powerLease = UltimatePlanJournal.PowerLease();
                AutoGameProfileJournal.YieldToManualOwnerUnderPowerLease();
                var path = SnapshotPath();
                var existing = Load(path);
                if (existing != null)
                {
                    if (existing.Mode == mode && IsConfirmedActive(existing.Committed, MatchesApplied(existing))) return;
                    if (existing.Committed != false && existing.Mode == mode)
                        throw new IOException("Profile differs from its saved state. Disable it explicitly before reapplying.");
                    // Pending journal: rollback only values still matching our applied value.
                    Restore(path, existing);
                }
                var settings = Settings(mode);
                var state = new Snapshot(mode, GetPlan(), settings.Select(Read).ToArray(), false, 0);
                Persist(path, state);
                bool checkpointUncertain = false;
                // A checkpoint is not a write. If the readback shows an external
                // change, durably exclude the unwritten step before rollback.
                void Admit(int count, Func<bool> stillOriginal)
                {
                    checkpointUncertain = true;
                    bool admitted = TryAdmitStep(count, prefix =>
                    {
                        state = state with { Attempted = prefix };
                        Persist(path, state, replace: true);
                    }, stillOriginal);
                    checkpointUncertain = false;
                    if (!admitted) throw new IOException("Profile changed after checkpoint; unwritten step excluded.");
                }
                try
                {
                    // Revalidate the snapshot before making any change. Never
                    // overwrite an external change made while persisting it.
                    if (GetPlan() != state.OriginalPlan || !settings.Select(Read).SequenceEqual(state.Values))
                        throw new IOException("Profile changed during snapshot creation.");
                    // Step 0 is the plan; each following member is checkpointed
                    // before its write. A crash can recover only the admitted prefix.
                    Admit(1, () => GetPlan() == state.OriginalPlan);
                    SetPlan(Target(mode));
                    for (var i = 0; i < settings.Length; i++)
                    {
                        if (GetPlan() != Target(mode) || Read(settings[i]) != state.Values[i])
                            throw new IOException("Profile changed during activation; review retained snapshot.");
                        Admit(i + 2, () => GetPlan() == Target(mode) && Read(settings[i]) == state.Values[i]);
                        if (state.Values[i] != new Previous(true, settings[i].Applied))
                            Write(settings[i], new Previous(true, settings[i].Applied));
                    }
                    if (!MatchesApplied(state)) throw new IOException("Profile activation could not be verified.");
                    Persist(path, state with { Committed = true }, replace: true);
                }
                catch (Exception failure)
                {
                    // A failed checkpoint/read/rewind may have persisted a prefix
                    // that cannot safely be attributed to this process.
                    if (checkpointUncertain)
                        throw new IOException("Power profile checkpoint uncertain; retained for explicit recovery.", failure);
                    try
                    {
                        var durable = Load(path) ?? throw new IOException("Profile checkpoint is missing; manual review required.");
                        Restore(path, durable);
                    }
                    catch (Exception recovery)
                    {
                        throw new AggregateException("Power profile apply and recovery failed; review retained snapshot.", failure, recovery);
                    }
                    throw;
                }
            }
        }

        private static void Disable(string mode)
        {
            lock (Gate)
            {
                using var powerLease = UltimatePlanJournal.PowerLease();
                var path = SnapshotPath();
                var state = Load(path);
                // Old releases have no trustworthy snapshot: never guess original values.
                if (state?.Mode == mode) Restore(path, state);
            }
        }

        internal static (string? Mode, PowerProfileState State) InspectProfile()
        {
            lock (Gate)
            {
                var state = Load(SnapshotPath());
                return state == null ? (null, PowerProfileState.None)
                    : (state.Mode, PowerRestore.Classify(state.Committed, MatchesApplied(state)));
            }
        }

        internal static void RestoreProfile(string mode) => Disable(mode);

        // Read persisted ownership after a failed switch; UI must not claim the old mode survived.
        public static string? ReadActiveProfile()
        {
            lock (Gate)
            {
                var state = Load(SnapshotPath());
                return state != null && IsConfirmedActive(state.Committed, MatchesApplied(state)) ? state.Mode : null;
            }
        }

        internal static async System.Threading.Tasks.Task ApplyManualProfileAsync(string mode, bool enabled)
        {
            if (mode is not ("Office" or "Gaming")) throw new ArgumentException("Unknown profile.", nameof(mode));
            using var lease = await GearWinCore.EnterAsync(CoreWork.ProfileChange);
            await System.Threading.Tasks.Task.Run(() =>
            {
                if (enabled) Enable(mode); else Disable(mode);
            });
            var settings = AppSettingsService.Current;
            if (enabled)
            {
                settings.OfficeModeActive = mode == "Office";
                settings.GamingModeActive = mode == "Gaming";
            }
            else if (mode == "Office") settings.OfficeModeActive = false;
            else settings.GamingModeActive = false;
            AppSettingsService.Save();
        }

        public static void SetOfficeMode() => Enable("Office");
        public static void SetGamingMode() => Enable("Gaming");
        // Preserve the old call signature. Never terminate Explorer.
        public static void DisableOfficeMode(bool restartExplorer = true) => Disable("Office");
        public static void DisableGamingMode(bool restartExplorer = true) => Disable("Gaming");
    }
}
