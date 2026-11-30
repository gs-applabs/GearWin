using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    public record QuickCleanItem(string Key, string Label, long SizeBytes, bool Recommended)
    {
        public bool IsComplete { get; init; } = true;
    }

    public sealed class PartialCleanupException(long bytesRemoved) : IOException(
        (LanguageService.Current == "el" ? "Μερικός καθαρισμός. Επιβεβαιωμένο λογικό μέγεθος: " :
            "Cleanup incomplete. Confirmed logical bytes removed: ") + QuickCleanService.FormatSize(bytesRemoved))
    {
        public long BytesRemoved { get; } = bytesRemoved;
    }

    // ΝΕΟ - ρητό αίτημα χρήστη: "θέλω αυτόματο καθαρισμό συστήματος στο Home όπως στο PC Manager,
    // έλεγξε ποιες λειτουργίες ενσωματώνει αυτό το εργαλείο γρήγορου καθαρισμού εκτός από temp αρχεία".
    // Έρευνα (WebSearch, βλ. roadmap #research) έδειξε ότι το Microsoft PC Manager's Quick/Deep Clean
    // καλύπτει: temp αρχεία, Κάδο Ανακύκλωσης, cache μικρογραφιών, cache Windows Update, αρχεία
    // Delivery Optimization, cache shader κάρτας γραφικών, και cache περιηγητών - όλα τα παρακάτω.
    public static class QuickCleanService
    {
        private static string SystemRoot => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        private static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        private static string WindowsTempDir => Path.Combine(SystemRoot, "Temp");
        private static string ExplorerCacheDir => Path.Combine(LocalAppData, "Microsoft", "Windows", "Explorer");
        private static string WindowsUpdateCacheDir => Path.Combine(SystemRoot, "SoftwareDistribution", "Download");
        private static string DeliveryOptimizationDir => Path.Combine(SystemRoot, "SoftwareDistribution", "DeliveryOptimization");

        private static IEnumerable<string> ShaderCacheDirs() => new[]
        {
            Path.Combine(LocalAppData, "D3DSCache"),
            Path.Combine(LocalAppData, "NVIDIA", "DXCache"),
            Path.Combine(LocalAppData, "NVIDIA", "GLCache"),
            Path.Combine(LocalAppData, "AMD", "DxCache"),
            Path.Combine(LocalAppData, "AMD", "GLCache"),
        };

        // Πρόταση χρήστη: "καθαρισμός cache launcher παιχνιδιών" - ΜΟΝΟ τεκμηριωμένα, καθαρά
        // HTTP/web-cache φάκελοι (σαν cache browser - αναδημιουργούνται μόνοι τους, καμία απώλεια
        // δεδομένων/προόδου) - ΟΧΙ "depotcache"/"downloading" του Steam, που κρατούν delta-patch
        // δεδομένα ή ενεργές λήψεις.
        private static IEnumerable<string> LauncherCacheDirs()
        {
            var dirs = new List<string>();
            if (GameLibraryService.SteamRoot() is { } steam) dirs.Add(Path.Combine(steam, "appcache", "httpcache"));
            dirs.Add(Path.Combine(LocalAppData, "EpicGamesLauncher", "Saved", "webcache"));
            dirs.Add(Path.Combine(LocalAppData, "EpicGamesLauncher", "Saved", "webcache_4147"));
            return dirs;
        }

        internal sealed record CleanupRule(string Category, string Root, TimeSpan MinAge, bool Recursive = true, string Pattern = "*");

        private static readonly string[] Categories = {
            "UserTemp", "ThumbnailCache", "WindowsTemp", "RecycleBin", "WindowsUpdateCache",
            "DeliveryOptimization", "ShaderCache", "LauncherCache", "BrowserCache"
        };

        private static bool Recommended(string category) => category is "UserTemp" or "ThumbnailCache";

        // One rule catalog for both estimation and execution. Earlier categories own
        // overlap; selecting a later category cannot silently expand its scan estimate.
        private static IEnumerable<CleanupRule> RulesFor(string category, Action? incomplete = null)
        {
            var age = TimeSpan.FromDays(2);
            switch (category)
            {
                case "UserTemp":
                    if (MaintenancePaths.VerifiedUserTemp() is string temp) yield return new(category, temp, age);
                    else incomplete?.Invoke();
                    break;
                case "ThumbnailCache":
                    yield return new(category, ExplorerCacheDir, age, false, "thumbcache_*.db");
                    yield return new(category, ExplorerCacheDir, age, false, "iconcache_*.db");
                    break;
                case "WindowsTemp": yield return new(category, WindowsTempDir, TimeSpan.FromDays(7)); break;
                case "WindowsUpdateCache": yield return new(category, WindowsUpdateCacheDir, TimeSpan.FromDays(7)); break;
                case "DeliveryOptimization": yield return new(category, DeliveryOptimizationDir, TimeSpan.FromDays(7)); break;
                case "ShaderCache":
                    foreach (var root in ShaderCacheDirs()) yield return new(category, root, age);
                    break;
                case "LauncherCache":
                    foreach (var root in LauncherCacheDirs()) yield return new(category, root, age);
                    break;
                case "BrowserCache":
                    foreach (var root in HealthCleanupService.AllBrowserCacheDirectories(HealthCleanupService.DetectBrowsers(incomplete), incomplete))
                        yield return new(category, root, age);
                    break;
            }
        }

        internal static bool OwnsFile(CleanupRule rule, string file, DateTime modifiedUtc, DateTime nowUtc)
        {
            if (modifiedUtc > nowUtc - rule.MinAge || !MaintenancePaths.IsWithin(rule.Root, file)) return false;
            if (!rule.Recursive && !string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(rule.Root)), Path.GetDirectoryName(Path.GetFullPath(file)),
                StringComparison.OrdinalIgnoreCase)) return false;
            return System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(rule.Pattern, Path.GetFileName(file), ignoreCase: true);
        }

        private static bool Overlaps(string a, string b) =>
            string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || MaintenancePaths.IsWithin(a, b) || MaintenancePaths.IsWithin(b, a);

        internal static bool CoversRule(CleanupRule earlier, CleanupRule later) =>
            earlier.MinAge <= later.MinAge && (earlier.Pattern == "*" ||
                string.Equals(earlier.Pattern, later.Pattern, StringComparison.OrdinalIgnoreCase)) &&
            (earlier.Recursive
                ? string.Equals(earlier.Root, later.Root, StringComparison.OrdinalIgnoreCase) || MaintenancePaths.IsWithin(earlier.Root, later.Root)
                : !later.Recursive && string.Equals(earlier.Root, later.Root, StringComparison.OrdinalIgnoreCase));

        private static Dictionary<string, long> RunPlan(HashSet<string> selected, bool clean, CancellationToken ct = default, HashSet<string>? incomplete = null)
        {
            var totals = new Dictionary<string, long>(StringComparer.Ordinal);
            var prior = new List<CleanupRule>();
            var now = DateTime.UtcNow;
            int last = Array.FindLastIndex(Categories, selected.Contains);
            for (int i = 0; i <= last; i++)
            {
                ct.ThrowIfCancellationRequested();
                string category = Categories[i];
                bool run = selected.Contains(category);
                long bytes = 0;
                void MarkIncomplete() => incomplete?.Add(category);
                if (category == "RecycleBin" && run)
                {
                    try
                    {
                        var before = QueryRecycleBin();
                        if (clean && before.Count > 0)
                        {
                            EmptyRecycleBin();
                            var after = QueryRecycleBin();
                            bytes = Math.Max(0, before.Bytes - after.Bytes);
                            if (after.Count != 0) MarkIncomplete();
                        }
                        else bytes = clean ? 0 : before.Bytes;
                    }
                    catch (IOException) { MarkIncomplete(); }
                }
                foreach (var raw in RulesFor(category, run ? MarkIncomplete : null))
                {
                    ct.ThrowIfCancellationRequested();
                    if (MaintenancePaths.IsProtectedMaintenancePath(raw.Root)) continue;
                    var status = MaintenancePaths.ClassifyLocalPath(raw.Root);
                    if (status != MaintenancePaths.PathStatus.Ordinary)
                    {
                        if (run && status == MaintenancePaths.PathStatus.Unavailable) MarkIncomplete();
                        continue;
                    }
                    if (!Directory.Exists(raw.Root))
                    {
                        if (run) MarkIncomplete();
                        continue;
                    }
                    var rule = raw with { Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw.Root)) };
                    if (prior.Any(earlier => CoversRule(earlier, rule))) continue;
                    if (run)
                    {
                        var overlapping = prior.Where(earlier => Overlaps(earlier.Root, rule.Root)).ToArray();
                        Func<string, bool>? exclude = overlapping.Length == 0 ? null : file =>
                        {
                            var modified = File.GetLastWriteTimeUtc(file);
                            return overlapping.Any(earlier => OwnsFile(earlier, file, modified, now));
                        };
                        bytes += clean
                            ? MaintenancePaths.CleanFiles(rule.Root, rule.MinAge, rule.Recursive, rule.Pattern, exclude, now, MarkIncomplete)
                            : MaintenancePaths.MeasureFiles(rule.Root, rule.MinAge, rule.Recursive, rule.Pattern, exclude, now, ct, MarkIncomplete);
                    }
                    prior.Add(rule);
                }
                if (run) totals[category] = bytes;
            }
            ct.ThrowIfCancellationRequested();
            return totals;
        }

        public static Task<IReadOnlyList<QuickCleanItem>> ScanAsync() => ScanAsync(default);
        public static Task<IReadOnlyList<QuickCleanItem>> ScanAsync(CancellationToken ct) => ScanCoreAsync(Categories, ct);
        internal static Task<IReadOnlyList<QuickCleanItem>> ScanRecommendedAsync() =>
            ScanCoreAsync(Categories.Where(Recommended), default);

        // Health Check displays only these three categories and must not enumerate unrelated files
        // or depend on the availability of the Recycle Bin API.
        internal static IReadOnlyList<string> HealthCheckCategories() =>
            Categories.Where(category => Recommended(category) || category == "BrowserCache").ToArray();

        internal static Task<IReadOnlyList<QuickCleanItem>> ScanHealthCheckAsync(CancellationToken ct = default) =>
            ScanCoreAsync(HealthCheckCategories(), ct);

        private static Task<IReadOnlyList<QuickCleanItem>> ScanCoreAsync(IEnumerable<string> categories, CancellationToken ct) =>
            GearWinCore.RunAsync(CoreWork.CleanupScan, () => Task.Run(() =>
            {
                var selected = categories.ToHashSet(StringComparer.Ordinal);
                var incomplete = new HashSet<string>(StringComparer.Ordinal);
                var totals = RunPlan(selected, clean: false, ct, incomplete);
                return (IReadOnlyList<QuickCleanItem>)Categories.Where(selected.Contains)
                    .Select(category => new QuickCleanItem(category, LanguageService.T("QuickClean_" + category), totals[category], Recommended(category)) { IsComplete = !incomplete.Contains(category) }).ToArray();
            }, ct), ct: ct);

        // The weekly task bypasses the GUI's single-instance mutex. Use a user-specific
        // mutex spanning processes in the interactive session. Acquire/release on the same thread.
        internal static Task<long> RunExclusiveAsync(Func<long> action, CorePriority priority = CorePriority.User) => GearWinCore.RunAsync(CoreWork.Cleanup, () => Task.Run(() =>
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var sid = identity.User?.Value ?? throw new IOException("Cannot identify maintenance owner.");
            using var mutex = new System.Threading.Mutex(false, @"Local\GearWin.Cleanup." + sid);
            bool acquired = false;
            try
            {
                try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(30)); }
                catch (System.Threading.AbandonedMutexException) { acquired = true; }
                if (!acquired) throw new TimeoutException("Another maintenance operation is active.");
                return action();
            }
            finally
            {
                if (acquired)
                {
                    try { HealthScoreService.Invalidate(); }
                    finally { mutex.ReleaseMutex(); }
                }
            }
        }), priority);

        public static Task<long> CleanAsync(IReadOnlyList<string> keys)
        {
            var selected = keys.Where(key => Categories.Contains(key, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).ToArray();
            if (selected.Length == 0) return Task.FromResult(0L);
            return RunExclusiveAsync(() => CleanCore(selected));
        }

        private static long CleanCore(IReadOnlyList<string> keys)
        {
            var incomplete = new HashSet<string>(StringComparer.Ordinal);
            var removed = RunPlan(keys.ToHashSet(StringComparer.Ordinal), clean: true, incomplete: incomplete).Values.Sum();
            if (incomplete.Count > 0) throw new PartialCleanupException(removed);
            return removed;
        }

        // ===== Κάδος Ανακύκλωσης μέσω shell32.dll - καμία διαθέσιμη διαχειριζόμενη API για
        // μέγεθος/άδειασμα, ίδιο μοτίβο P/Invoke με τα ήδη υπάρχοντα Win32 calls της εφαρμογής. =====
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct SHQUERYRBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern int SHQueryRecycleBin(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);

        private const uint SHERB_NOCONFIRMATION = 0x00000001;
        private const uint SHERB_NOPROGRESSUI = 0x00000002;
        private const uint SHERB_NOSOUND = 0x00000004;

        internal static (long Bytes, long Count) ValidateRecycleBinQuery(int result, long bytes, long count)
        {
            if (result != 0 || bytes < 0 || count < 0)
                throw new IOException($"Recycle Bin inventory unavailable (0x{unchecked((uint)result):X8}).");
            return (bytes, count);
        }

        private static (long Bytes, long Count) QueryRecycleBin()
        {
            var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
            int result = SHQueryRecycleBin(null, ref info);
            return ValidateRecycleBinQuery(result, info.i64Size, info.i64NumItems);
        }

        private static void EmptyRecycleBin()
        {
            int result = SHEmptyRecycleBin(IntPtr.Zero, null, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND);
            if (result != 0) throw new IOException($"Recycle Bin cleanup not confirmed (0x{unchecked((uint)result):X8}).");
        }

        public static string FormatSize(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB" };
            double size = bytes;
            var unit = 0;
            while (size >= 1024 && unit < units.Length - 1) { size /= 1024; unit++; }
            return $"{size:0.#} {units[unit]}";
        }
    }
}
