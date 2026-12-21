using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    public enum GpuPreference { Auto = 0, PowerSaving = 1, HighPerformance = 2 }

    // 6.1.0 - ρυθμίσεις παιχνιδιών: (1) καθολικά tweaks σε μορφή SimpleTweak (ίδιο UI με την καρτέλα Tweaks),
    // (2) ΑΝΑ-ΠΑΙΧΝΙΔΙ ρυθμίσεις με τα επίσημα registry κλειδιά των Windows: προτίμηση GPU (Ρυθμίσεις >
    // Οθόνη > Γραφικά) και απενεργοποίηση βελτιστοποιήσεων πλήρους οθόνης. Οι pure συναρτήσεις Build*/Parse*
    // είναι ξεχωριστές για έλεγχο με unit tests.
    public static class GamingTweaksService
    {
        private const string GpuKey = @"Software\Microsoft\DirectX\UserGpuPreferences";
        private const string LayersKey = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
        private const string DisableFso = "DISABLEDXMAXIMIZEDWINDOWEDMODE";

        // ── Pure ─────────────────────────────────────────────────────────────────────────────

        public static string BuildGpuPreferenceValue(GpuPreference p) => $"GpuPreference={(int)p};";

        // Preserve the text of unrelated/unknown options, even non-boolean
        // ones. Refuse ambiguous duplicate target fields instead of guessing.
        internal static string? ReplaceOption(string? current, string key, string? value)
        {
            if (current?.Length > 16384 || current?.Contains('\0') == true)
                throw new ArgumentException("Invalid DirectX value.");
            var parts = (current ?? "").Split(';').ToList();
            int found = -1;
            for (int i = 0; i < parts.Count; i++)
            {
                var kv = parts[i].Split('=', 2);
                if (!kv[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
                if (kv.Length != 2 || found >= 0) throw new ArgumentException("Ambiguous DirectX option.");
                found = i;
            }
            if (found >= 0)
            {
                if (value == null) parts.RemoveAt(found);
                else parts[found] = key + "=" + value;
            }
            else if (value != null)
            {
                if (parts.Count > 0 && parts[^1].Length == 0) parts.Insert(parts.Count - 1, key + "=" + value);
                else parts.Add(key + "=" + value);
            }
            else return current;
            string result = string.Join(";", parts);
            if (result.Trim(';').Length == 0) return null;
            return result.EndsWith(";") ? result : result + ";";
        }

        public static GpuPreference? ParseGpuPreference(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=', 2);
                if (kv.Length == 2 && kv[0].Trim().Equals("GpuPreference", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(kv[1].Trim(), out var n) && Enum.IsDefined(typeof(GpuPreference), n))
                    return (GpuPreference)n;
            }
            return null;
        }

        // Τιμή του AppCompatFlags\Layers: "~ FLAG1 FLAG2" (το "~" πρώτο). Επιστρέφει τη νέα τιμή ή null αν δεν μένει κανένα flag.
        public static string? SetLayerFlag(string? current, string flag, bool enabled)
        {
            var flags = ParseLayerFlags(current);
            if (enabled) flags.Add(flag); else flags.Remove(flag);
            return flags.Count == 0 ? null : "~ " + string.Join(" ", flags);
        }

        public static HashSet<string> ParseLayerFlags(string? value) =>
            new((value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => t != "~"), StringComparer.OrdinalIgnoreCase);

        public static bool HasLayerFlag(string? value, string flag) => ParseLayerFlags(value).Contains(flag);

        // ── Ανά παιχνίδι (HKCU - δεν χρειάζεται διαχειριστής) ──────────────────────────────

        public static GpuPreference? GetGpuPreference(string exePath)
        {
            try { using var k = Registry.CurrentUser.OpenSubKey(GpuKey); return ParseGpuPreference(k?.GetValue(exePath) as string); }
            catch { return null; }
        }

        public static bool SetGpuPreference(string exePath, GpuPreference? pref)
        {
            try
            {
                _ = ChangeGpu(exePath, pref);
                return true;
            }
            catch { return false; }
        }

        public static bool GetFullscreenOptimizationsDisabled(string exePath)
        {
            try { using var k = Registry.CurrentUser.OpenSubKey(LayersKey); return HasLayerFlag(k?.GetValue(exePath) as string, DisableFso); }
            catch { return false; }
        }

        public static bool SetFullscreenOptimizationsDisabled(string exePath, bool disabled)
        {
            try
            {
                _ = ChangeFullscreen(exePath, disabled);
                return true;
            }
            catch { return false; }
        }

        // ── Καθολικά tweaks ──────────────────────────────────────────────────────────────────

        private static ManualGamingChange ChangeGpu(string exePath, GpuPreference? pref)
        {
            if (pref.HasValue && !Enum.IsDefined(pref.Value)) throw new ArgumentException("Invalid GPU preference.");
            return ManualGamingJournal.Change(ManualGamingTarget.Gpu, exePath, current =>
                ManualGamingJournal.Text(ReplaceOption(current.Data, "GpuPreference",
                    pref == null || pref == GpuPreference.Auto ? null : ((int)pref.Value).ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }

        private static ManualGamingChange ChangeFullscreen(string exePath, bool disabled) =>
            ManualGamingJournal.Change(ManualGamingTarget.Fullscreen, exePath, current =>
                HasLayerFlag(current.Data, DisableFso) == disabled ? current :
                    ManualGamingJournal.Text(SetLayerFlag(current.Data, DisableFso, disabled)));

        internal sealed record PerGameResult(int Failed, int Changed, IReadOnlyList<ManualGamingReceipt> Receipts)
        {
            internal bool CanUndo => Failed == 0 && Changed > 0 && Changed == Receipts.Count;
        }

        internal static PerGameResult ApplyPerGame(string exePath, GpuPreference pref, bool disabled) =>
            ApplyReviewedPerGame(exePath, pref, disabled);

        internal static PerGameResult ApplyReviewedPerGame(string exePath, GpuPreference? pref, bool? disabled)
        {
            var receipts = new List<ManualGamingReceipt>();
            int failed = 0, changed = 0;
            var actions = new List<Func<ManualGamingChange>>();
            if (pref.HasValue) actions.Add(() => ChangeGpu(exePath, pref.Value));
            if (disabled.HasValue) actions.Add(() => ChangeFullscreen(exePath, disabled.Value));
            foreach (var apply in actions)
            {
                try
                {
                    var result = apply();
                    if (result.Changed) changed++;
                    if (result.Receipt != null) receipts.Add(result.Receipt);
                }
                catch (Exception ex) { failed++; System.Diagnostics.Trace.TraceWarning("Per-game settings: " + ex.GetType().Name); }
            }
            return new(failed, changed, receipts.ToArray());
        }

        private static bool? ReadDword(RegistryKey hive, string path, string name, int onValue)
        {
            try { using var k = hive.OpenSubKey(path); return k?.GetValue(name) is int v ? v == onValue : null; }
            catch { return null; }
        }

        private static void WriteDword(ManualGamingTarget target, string name, int value) =>
            ManualGamingJournal.Change(target, name, _ => ManualGamingJournal.Dword(value));

        public static IReadOnlyList<SimpleTweak> GlobalTweaks() => new[]
        {
            // Λειτουργία Παιχνιδιού: ο scheduler δίνει προτεραιότητα στο παιχνίδι και περιορίζει background εργασίες.
            new SimpleTweak(LanguageService.T("Gaming_GameModeLabel"), LanguageService.T("Gaming_GameModeDesc"),
                () => WriteDword(ManualGamingTarget.GameMode, "AutoGameModeEnabled", 1),
                () => WriteDword(ManualGamingTarget.GameMode, "AutoGameModeEnabled", 0),
                () => ReadDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1) ?? true, "GameMode"),
            // HAGS: Hardware-accelerated GPU scheduling (HwSchMode 2 = ON, 1 = OFF) - απαιτεί επανεκκίνηση, HKLM.
            new SimpleTweak(LanguageService.T("Gaming_HagsLabel"), LanguageService.T("Gaming_HagsDesc"),
                () => WriteDword(ManualGamingTarget.Hags, "HwSchMode", 2),
                () => WriteDword(ManualGamingTarget.Hags, "HwSchMode", 1),
                () => ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2), "Hags", RequiresAdmin: true),
            // Βελτιστοποιήσεις για παιχνίδια σε παράθυρο + VRR (DirectX user global settings).
            new SimpleTweak(LanguageService.T("Gaming_WindowedOptLabel"), LanguageService.T("Gaming_WindowedOptDesc"),
                () => SetGlobalDx("SwapEffectUpgradeEnable", true),
                () => SetGlobalDx("SwapEffectUpgradeEnable", false),
                () => GetGlobalDx("SwapEffectUpgradeEnable"), "WindowedOpt"),
            new SimpleTweak(LanguageService.T("Gaming_VrrLabel"), LanguageService.T("Gaming_VrrDesc"),
                () => SetGlobalDx("VRROptimizeEnable", true),
                () => SetGlobalDx("VRROptimizeEnable", false),
                () => GetGlobalDx("VRROptimizeEnable"), "VrrOptimize"),
        };

        private const string DxGlobalName = "DirectXUserGlobalSettings";

        public static Dictionary<string, bool> ParseDxGlobal(string? value)
        {
            var d = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in (value ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=', 2);
                if (kv.Length == 2) d[kv[0].Trim()] = kv[1].Trim() == "1";
            }
            return d;
        }

        public static string BuildDxGlobal(Dictionary<string, bool> d) =>
            string.Concat(d.Select(kv => $"{kv.Key}={(kv.Value ? 1 : 0)};"));

        private static bool? GetGlobalDx(string setting)
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(GpuKey);
                var d = ParseDxGlobal(k?.GetValue(DxGlobalName) as string);
                return d.TryGetValue(setting, out var v) ? v : false;
            }
            catch { return null; }
        }

        private static void SetGlobalDx(string setting, bool on)
        {
            ManualGamingJournal.Change(ManualGamingTarget.DirectX, DxGlobalName, current =>
                ManualGamingJournal.Text(ReplaceOption(current.Data, setting, on ? "1" : "0")));
        }
    }
}
