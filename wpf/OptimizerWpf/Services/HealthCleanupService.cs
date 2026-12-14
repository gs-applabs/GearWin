using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    public record RegistryFinding(string Category, string Display, string RegPath, string? ValueName);
    public record BrowserCacheEntry(string Name, string Label, IReadOnlyList<string> Paths);
    public record WinREStatus(bool Success, bool Enabled);
    public enum ServicingOutcome { Completed, RestartRequired, Failed, Unconfirmed }
    public sealed record ServicingResult(ServicingOutcome Outcome, string Output)
    {
        public bool Success => Outcome == ServicingOutcome.Completed;
        public void Deconstruct(out bool success, out string output) { success = Success; output = Output; }
    }
    public enum RegistryBackupState { Unverified, Ready, AlreadyRestored, Conflict, Legacy, Invalid }
    public record RegistryBackupEntry(string FileName, string FullPath, DateTime CreatedAt, long SizeBytes)
    {
        public RegistryBackupState State { get; init; }
        public string? TargetName { get; init; }
    }

    // Port του Optimizer.ps1's Υγεία & Συντήρηση καρτέλα (~13300-13792): Registry Cleaner (ΣΚΟΠΙΜΑ
    // στενός/ασφαλής - μόνο 2 κατηγορίες), Καθαρισμός Cache Περιηγητών, WinRE.
    public static class HealthCleanupService
    {
        // Ίδιες προστατευμένες διαδρομές με το ps1 original - ΠΟΤΕ δεν προτείνονται προς διαγραφή.
        private static readonly string[] ProtectedFolders =
        {
            "System32", "SysWOW64", "Sysnative", "WinSxS", "servicing", "SystemApps", "Microsoft.NET", "Fonts",
        };

        public static Task<IReadOnlyList<RegistryFinding>> ScanRegistryAsync() => ScanRegistryAsync(default);
        public static Task<IReadOnlyList<RegistryFinding>> ScanRegistryAsync(System.Threading.CancellationToken ct) =>
            GearWinCore.RunAsync(CoreWork.Registry, () => Task.Run(() => ScanRegistry(ct), ct), ct: ct);

        private static IReadOnlyList<RegistryFinding> ScanRegistry(System.Threading.CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var findings = new List<RegistryFinding>();
            var systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
            var protectedPaths = ProtectedFolders.Select(f => Path.Combine(systemRoot, f)).ToArray();

            foreach (var (hive, subPath) in new[]
                     {
                         (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                         (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
                         (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
                     })
            {
                using var uninstallKey = hive.OpenSubKey(subPath);
                if (uninstallKey == null) continue;
                foreach (var name in uninstallKey.GetSubKeyNames())
                {
                    ct.ThrowIfCancellationRequested();
                    using var sub = uninstallKey.OpenSubKey(name);
                    if (sub == null) continue;
                    var displayName = sub.GetValue("DisplayName") as string;
                    var uninstallString = sub.GetValue("UninstallString") as string;
                    if (string.IsNullOrEmpty(displayName) || string.IsNullOrEmpty(uninstallString)) continue;
                    if (sub.GetValue("SystemComponent") != null || sub.GetValue("WindowsInstaller") != null || sub.GetValue("NoRemove") != null) continue;

                    var exePath = GetExePath(uninstallString);
                    if (exePath == null || IsProtected(exePath, protectedPaths) || !IsConfirmedMissingLocalPath(exePath)) continue;

                    var fullRegPath = $"{HiveName(hive)}\\{subPath}\\{name}";
                    findings.Add(new RegistryFinding("MissingUninstaller", displayName, fullRegPath, null));
                }
            }

            const string muiKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache";
            using var mui = Registry.CurrentUser.OpenSubKey(muiKey);
            if (mui != null)
            {
                foreach (var valueName in mui.GetValueNames())
                {
                    ct.ThrowIfCancellationRequested();
                    if (valueName.StartsWith("PS", StringComparison.Ordinal)) continue;
                    var cleanPath = System.Text.RegularExpressions.Regex.Replace(valueName, @"\.(FriendlyAppName|ApplicationCompany)$", "");
                    if (!System.Text.RegularExpressions.Regex.IsMatch(cleanPath, @"^[a-zA-Z]:\\")) continue;
                    if (IsProtected(cleanPath, protectedPaths) || !IsConfirmedMissingLocalPath(cleanPath)) continue;
                    findings.Add(new RegistryFinding("ObsoleteMuiCache", cleanPath, $"HKCU\\{muiKey}", valueName));
                }
            }

            // ΝΕΟ - ρητό αίτημα χρήστη ("ενσωμάτωσε τον καθαρισμό registry" ως λειτουργία): 2 ακόμα
            // ΑΣΦΑΛΕΙΣ κατηγορίες (ίδιο αυστηρό κριτήριο με τα παραπάνω - flag ΜΟΝΟ όταν το exe-path
            // που δείχνει η καταχώρηση δεν υπάρχει πια στον δίσκο, ΠΟΤΕ heuristic/μαντεψιά).
            // App Paths: HKLM/HKCU ...\App Paths\<exe> - η (Default) τιμή είναι η πλήρης διαδρομή που
            // χρησιμοποιεί ο Windows Explorer/Run dialog για να εντοπίσει το exe με βάση μόνο το όνομά
            // του· μένει πίσω σαν "ορφανή" καταχώρηση μετά από απεγκατάσταση που δεν καθάρισε το κλειδί.
            foreach (var (hive, subPath) in new[]
                     {
                         (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths"),
                         (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths"),
                     })
            {
                using var appPathsKey = hive.OpenSubKey(subPath);
                if (appPathsKey == null) continue;
                foreach (var name in appPathsKey.GetSubKeyNames())
                {
                    ct.ThrowIfCancellationRequested();
                    using var sub = appPathsKey.OpenSubKey(name);
                    var exePath = sub?.GetValue(null) as string;
                    if (string.IsNullOrWhiteSpace(exePath) || IsProtected(exePath, protectedPaths) || !IsConfirmedMissingLocalPath(exePath)) continue;
                    findings.Add(new RegistryFinding("OrphanedAppPath", exePath, $"{HiveName(hive)}\\{subPath}\\{name}", null));
                }
            }

            // Καταχωρήσεις αυτόματης εκκίνησης (Run) που δείχνουν σε exe που πια δεν υπάρχει - το ίδιο
            // "σκουπίδι μητρώου" που αφήνει πίσω μια απεγκατάσταση/μετακίνηση προγράμματος, ΔΕΝ αγγίζει
            // καμία τρέχουσα λειτουργική καταχώρηση εκκίνησης (ίδιο κριτήριο Exists() με τα παραπάνω).
            foreach (var (hive, subPath) in new[]
                     {
                         (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
                         (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"),
                     })
            {
                using var runKey = hive.OpenSubKey(subPath);
                if (runKey == null) continue;
                foreach (var valueName in runKey.GetValueNames())
                {
                    ct.ThrowIfCancellationRequested();
                    var command = runKey.GetValue(valueName) as string;
                    if (string.IsNullOrWhiteSpace(command)) continue;
                    var exePath = GetExePath(command);
                    if (exePath == null || IsProtected(exePath, protectedPaths) || !IsConfirmedMissingLocalPath(exePath)) continue;
                    findings.Add(new RegistryFinding("OrphanedStartupEntry", valueName, $"{HiveName(hive)}\\{subPath}", valueName));
                }
            }

            // ΝΕΟ - roadmap "Registry Cleaner - περισσότερες ασφαλείς κατηγορίες": Shared DLLs
            // (HKLM ...\SharedDLLs) - κάθε τιμή είναι η πλήρης διαδρομή ενός DLL που καταμετράει
            // αναφορές (reference count) πολλαπλών εγκατεστημένων προγραμμάτων· ένα leftover μετά από
            // ατελή απεγκατάσταση δείχνει σε DLL που πια δεν υπάρχει - ίδιο αυστηρό κριτήριο Exists()
            // με τις υπόλοιπες κατηγορίες.
            using (var sharedDlls = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\SharedDLLs"))
            {
                if (sharedDlls != null)
                {
                    foreach (var valueName in sharedDlls.GetValueNames())
                    {
                    ct.ThrowIfCancellationRequested();
                        if (string.IsNullOrWhiteSpace(valueName) || IsProtected(valueName, protectedPaths) || !IsConfirmedMissingLocalPath(valueName)) continue;
                        findings.Add(new RegistryFinding("OrphanedSharedDll", valueName,
                            @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\SharedDLLs", valueName));
                    }
                }
            }

            ct.ThrowIfCancellationRequested();
            return findings;
        }

        // Only low-risk display-name cache values are eligible for automatic deletion.
        // Uninstall trees, App Paths, startup and SharedDLL entries remain visible for review.
        private const string MuiPath = @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache";
        private static readonly object RegistryGate = new();
        internal sealed record MuiBackup(string Name, string Value);
        private const int MaxRegistryBackupBytes = ProtectedOperationJournal.MaxJournalBytes;

        internal static MuiBackup ParseMuiBackup(Stream stream)
        {
            // Share the strict journal parser: reject duplicate/unknown fields,
            // null values and malformed records before touching the registry.
            using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            var bytes = reader.ReadBytes(MaxRegistryBackupBytes + 1);
            if (bytes.Length > MaxRegistryBackupBytes)
                throw new InvalidDataException("Oversized registry backup.");
            using var copy = new MemoryStream(bytes, writable: false);
            return ProtectedOperationJournal.Parse<MuiBackup>(copy, record =>
                record.Value != null &&
                CanDeleteFinding(new RegistryFinding("ObsoleteMuiCache", "", "HKCU\\" + MuiPath, record.Name)));
        }

        private static MuiBackup ReadTrustedMuiBackup(string path)
        {
            if (!SecureStorage.IsProtectedFile(path)) throw new IOException("Untrusted registry backup.");
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return ParseMuiBackup(stream);
        }

        private static void WriteTrustedMuiBackup(string dir, MuiBackup record)
        {
            var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(record);
            if (bytes.Length > MaxRegistryBackupBytes) throw new InvalidDataException("Oversized registry backup.");
            var final = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".json");
            var staging = final + ".tmp";
            bool owned = false;
            try
            {
                using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    owned = true;
                    stream.Write(bytes);
                    stream.Flush(flushToDisk: true);
                }
                ProtectedOperationJournal.SetTrustedOwner(staging);
                if (ReadTrustedMuiBackup(staging) != record) throw new IOException("Registry backup readback failed.");
                File.Move(staging, final, overwrite: false);
                owned = false;
                if (ReadTrustedMuiBackup(final) != record) throw new IOException("Registry backup readback failed.");
            }
            finally { if (owned) File.Delete(staging); }
        }

        internal static bool CanDeleteFinding(RegistryFinding f) =>
            f.Category == "ObsoleteMuiCache" &&
            string.Equals(f.RegPath, "HKCU\\" + MuiPath, StringComparison.OrdinalIgnoreCase) &&
            f.ValueName is string name && name.Length > 0 && name.Length <= 16383 &&
            !MaintenancePaths.IsProtectedMaintenancePath(name) &&
            System.Text.RegularExpressions.Regex.IsMatch(name, @"^[A-Za-z]:\\.+\.(FriendlyAppName|ApplicationCompany)$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        public static string RegistryBackupsDir
        {
            get
            {
                using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                var sid = identity.User?.Value ?? throw new IOException("Cannot identify user.");
                return Path.Combine(SecureStorage.RootDir, "RegistryBackups", sid);
            }
        }

        private static string EnsureBackupDirectory()
        {
            var root = SecureStorage.RootDir;
            if (Directory.Exists(root) && !MaintenancePaths.IsOrdinaryLocalPath(root)) throw new IOException("Unsafe backup root.");
            SecureStorage.EnsureRoot();
            var dir = RegistryBackupsDir;
            foreach (var item in new[] { Path.GetDirectoryName(dir)!, dir })
            {
                if (Directory.Exists(item) && !MaintenancePaths.IsOrdinaryLocalPath(item)) throw new IOException("Unsafe backup directory.");
                SecureStorage.SecureDirectory(item);
                if (!SecureStorage.IsDirectoryAdminOnlyWritable(item)) throw new IOException("Backup directory is not protected.");
            }
            return dir;
        }

        internal static RegistryBackupState ClassifyMuiValue(string expected, object? current, RegistryValueKind? kind)
        {
            if (current == null) return kind == null ? RegistryBackupState.Ready : RegistryBackupState.Conflict;
            return current is string text && kind == RegistryValueKind.String && text == expected
                ? RegistryBackupState.AlreadyRestored : RegistryBackupState.Conflict;
        }

        private static RegistryBackupState ReadMuiState(RegistryKey? key, MuiBackup record)
        {
            if (key == null) return RegistryBackupState.Ready;
            var value = key.GetValue(record.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            // GetValue can return null for an unsupported value. Verify actual absence
            // rather than overwriting a registry entry that cannot be decoded.
            if (value == null)
                return key.GetValueNames().Any(name => string.Equals(name, record.Name, StringComparison.OrdinalIgnoreCase))
                    ? RegistryBackupState.Conflict : RegistryBackupState.Ready;
            return ClassifyMuiValue(record.Value, value, key.GetValueKind(record.Name));
        }

        private static RegistryBackupEntry InspectRegistryBackup(RegistryBackupEntry entry, RegistryKey? key)
        {
            if (!CanRestoreBackup(entry.FullPath)) return entry with { State = RegistryBackupState.Legacy };
            try
            {
                var record = ReadTrustedMuiBackup(entry.FullPath);
                return entry with { State = ReadMuiState(key, record), TargetName = record.Name };
            }
            catch { return entry with { State = RegistryBackupState.Invalid }; }
        }

        internal static string OpenableRegistryBackupDirectory() => EnsureBackupDirectory();

        public static Task<IReadOnlyList<RegistryBackupEntry>> ListRegistryBackupsAsync() => Task.Run(() =>
        {
            var dir = RegistryBackupsDir;
            var legacy = Path.Combine(OncePerVersionStore.AppDataDir(), "RegistryBackups");
            var list = new List<RegistryBackupEntry>();
            using var key = Registry.CurrentUser.OpenSubKey(MuiPath);
            foreach (var (folder, pattern) in new[] { (dir, "*.json"), (legacy, "*.reg") })
            {
                var folderStatus = MaintenancePaths.ClassifyLocalPath(folder);
                if (folderStatus == MaintenancePaths.PathStatus.Missing) continue;
                if (folderStatus != MaintenancePaths.PathStatus.Ordinary || !Directory.Exists(folder))
                    throw new IOException("Registry backup directory is unavailable.");
                foreach (var path in Directory.EnumerateFiles(folder, pattern))
                {
                    if (!MaintenancePaths.IsOrdinaryLocalPath(path)) continue;
                    var f = new FileInfo(path);
                    list.Add(InspectRegistryBackup(new RegistryBackupEntry(f.Name, f.FullName, f.LastWriteTime, f.Length), key));
                }
            }
            return (IReadOnlyList<RegistryBackupEntry>)list.OrderByDescending(f => f.CreatedAt).ToList();
        });

        internal static bool CanRestoreBackup(string path) =>
            string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase);

        public static Task<bool> RestoreRegistryBackupAsync(string filePath) => GearWinCore.RunAsync(CoreWork.Registry, () => Task.Run(() =>
        {
            lock (RegistryGate)
            {
                try
                {
                    var dir = EnsureBackupDirectory();
                    var full = Path.GetFullPath(filePath);
                    if (!CanRestoreBackup(full) || !string.Equals(Path.GetDirectoryName(full), dir, StringComparison.OrdinalIgnoreCase) ||
                        !SecureStorage.IsProtectedFile(full)) return false;
                    var record = ReadTrustedMuiBackup(full);
                    using var key = Registry.CurrentUser.CreateSubKey(MuiPath);
                    if (key == null) return false;
                    // Never overwrite a value recreated by Windows or another application.
                    var state = ReadMuiState(key, record);
                    if (state == RegistryBackupState.AlreadyRestored) return true;
                    if (state != RegistryBackupState.Ready) return false;
                    if (ReadMuiState(key, record) != RegistryBackupState.Ready) return false;
                    key.SetValue(record.Name, record.Value, RegistryValueKind.String);
                    key.Flush();
                    return ReadMuiState(key, record) == RegistryBackupState.AlreadyRestored;
                }
                catch { return false; }
            }
        }));

        public static Task<bool> DeleteFindingsAsync(IReadOnlyList<RegistryFinding> findings, string backupPath) =>
            GearWinCore.RunAsync(CoreWork.Registry, () => Task.Run(() =>
            {
                lock (RegistryGate)
                {
                    try
                    {
                        if (findings.Count == 0 || findings.Any(f => !CanDeleteFinding(f))) return false;
                        if (findings.Select(f => f.ValueName!).Distinct(StringComparer.OrdinalIgnoreCase).Count() != findings.Count) return false;
                        var dir = EnsureBackupDirectory();
                        var current = ScanRegistry().ToHashSet();
                        if (findings.Any(f => !current.Contains(f))) return false;
                        using var key = Registry.CurrentUser.OpenSubKey(MuiPath, writable: true);
                        if (key == null) return false;
                        var staged = new List<MuiBackup>();
                        foreach (var f in findings.Distinct())
                        {
                            if (key.GetValue(f.ValueName!, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string value ||
                                key.GetValueKind(f.ValueName!) != RegistryValueKind.String) return false;
                            var record = new MuiBackup(f.ValueName!, value);
                            WriteTrustedMuiBackup(dir, record);
                            staged.Add(record);
                        }
                        // Recheck identity immediately before each deletion. A partial failure is
                        // reported as such, with every affected value backed up independently.
                        foreach (var record in staged)
                        {
                            var target = System.Text.RegularExpressions.Regex.Replace(record.Name, @"\.(FriendlyAppName|ApplicationCompany)$", "",
                                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            if (!IsConfirmedMissingLocalPath(target) || key.GetValue(record.Name, null) is not string value ||
                                value != record.Value || key.GetValueKind(record.Name) != RegistryValueKind.String) return false;
                            key.DeleteValue(record.Name, throwOnMissingValue: true);
                            key.Flush();
                            if (ReadMuiState(key, record) != RegistryBackupState.Ready)
                                return false;
                        }
                        return staged.All(record => ReadMuiState(key, record) == RegistryBackupState.Ready);
                    }
                    catch { return false; }
                    finally { HealthScoreService.Invalidate(); }
                }
            }));

        // Μόνο browsers που πραγματικά ανιχνεύτηκαν στο σύστημα (ο φάκελος User Data/Profiles τους
        // υπάρχει) εμφανίζονται - ίδια συμπεριφορά με το ps1's δυναμικό $browserCacheCatalog.
        public static IReadOnlyList<BrowserCacheEntry> DetectBrowsers() => DetectBrowsers(null);

        internal static IReadOnlyList<BrowserCacheEntry> DetectBrowsers(Action? incomplete)
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var candidates = new (string Name, string Label, string BaseDir, string CachePattern)[]
            {
                ("Chrome", "Google Chrome", Path.Combine(localAppData, "Google", "Chrome", "User Data"), "Cache"),
                ("Edge", "Microsoft Edge", Path.Combine(localAppData, "Microsoft", "Edge", "User Data"), "Cache"),
                ("Brave", "Brave", Path.Combine(localAppData, "BraveSoftware", "Brave-Browser", "User Data"), "Cache"),
                ("Opera", "Opera", Path.Combine(appData, "Opera Software", "Opera Stable"), "Cache"),
                // ΝΕΟ - ROADMAP.md REQ-570-05 (ρητό αίτημα χρήστη: "υποστήριξη όλων των υπαρχόντων
                // browsers") - Opera GX είναι μια ξεχωριστή εγκατάσταση/φάκελος προφίλ από την κανονική
                // Opera (πολύ δημοφιλής παραλλαγή για gaming - ταιριάζει και θεματικά με το Gaming Mode
                // της εφαρμογής) - ίδια ακριβώς μεταχείριση με το ήδη υπάρχον Opera παραπάνω (ίδια
                // Chromium-derived δομή, απλώς άλλος φάκελος "Opera GX Stable").
                ("OperaGX", "Opera GX", Path.Combine(appData, "Opera Software", "Opera GX Stable"), "Cache"),
                // ΔΙΟΡΘΩΣΗ (εξονυχιστικός έλεγχος εντόπισε): έλειπε εντελώς το Vivaldi - το ps1 original
                // το ανιχνεύει (ίδιο μοτίβο με Chrome/Edge/Brave, ίδια Chromium-based δομή προφίλ).
                ("Vivaldi", "Vivaldi", Path.Combine(localAppData, "Vivaldi", "User Data"), "Cache"),
                ("Firefox", "Mozilla Firefox", Path.Combine(appData, "Mozilla", "Firefox", "Profiles"), "cache2"),
            };

            var result = new List<BrowserCacheEntry>();
            foreach (var c in candidates)
            {
                var status = MaintenancePaths.ClassifyLocalPath(c.BaseDir);
                if (status == MaintenancePaths.PathStatus.Unavailable) incomplete?.Invoke();
                if (status != MaintenancePaths.PathStatus.Ordinary) continue;
                if (!Directory.Exists(c.BaseDir)) { incomplete?.Invoke(); continue; }
                // ΔΙΟΡΘΩΣΗ (εξονυχιστικός έλεγχος εντόπισε): το Firefox χωρίζει τα δεδομένα προφίλ - το
                // ΙΔΙΟ το προφίλ (bookmarks/prefs) είναι στο Roaming (%APPDATA%), αλλά το ΙΔΙΟ το cache2
                // είναι ΠΑΝΤΑ στο Local (%LOCALAPPDATA%) με το ΙΔΙΟ όνομα υποφακέλου προφίλ - πριν, ο
                // κώδικας έψαχνε cache2 ΜΕΣΑ στο Roaming path (όπου δεν υπάρχει ποτέ), άρα ο καθαρισμός
                // "πετύχαινε" σιωπηλά χωρίς να διαγράφει ποτέ τίποτα πραγματικό.
                var paths = c.Name == "Firefox"
                    ? SafeEnumerateDirectories(c.BaseDir, incomplete).Select(p => Path.Combine(localAppData, "Mozilla", "Firefox", "Profiles", Path.GetFileName(p), c.CachePattern)).ToList()
                    : new List<string> { c.BaseDir }; // Chrome/Edge/Brave/Vivaldi: κάθε προφίλ υποφάκελος μέσα εδώ, το caller σαρώνει *\Cache
                result.Add(new BrowserCacheEntry(c.Name, c.Label, paths));
            }
            return result;
        }

        // Same normalized root plan for aggregate estimate and aggregate cleaning.
        internal static IReadOnlyList<string> UniqueCacheRoots(IEnumerable<string> paths)
        {
            var normalized = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in paths)
            {
                try
                {
                    if (Path.IsPathFullyQualified(path))
                        normalized.Add(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)));
                }
                catch { }
            }
            var roots = new List<string>();
            foreach (var path in normalized.OrderBy(x => x.Length).ThenBy(x => x, StringComparer.OrdinalIgnoreCase))
                if (!roots.Any(root => MaintenancePaths.IsWithin(root, path))) roots.Add(path);
            return roots;
        }

        internal static IReadOnlyList<string> AllBrowserCacheDirectories(IEnumerable<BrowserCacheEntry> browsers) =>
            UniqueCacheRoots(browsers.SelectMany(BrowserCacheDirectories));

        internal static IReadOnlyList<string> AllBrowserCacheDirectories(IEnumerable<BrowserCacheEntry> browsers, Action? incomplete) =>
            UniqueCacheRoots(browsers.SelectMany(browser => BrowserCacheDirectories(browser, incomplete)));

        internal static IEnumerable<string> BrowserCacheDirectories(BrowserCacheEntry browser) => BrowserCacheDirectories(browser, null);

        private static IEnumerable<string> BrowserCacheDirectories(BrowserCacheEntry browser, Action? incomplete)
        {
            foreach (var basePath in browser.Paths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var status = MaintenancePaths.ClassifyLocalPath(basePath);
                if (status == MaintenancePaths.PathStatus.Unavailable) incomplete?.Invoke();
                if (status != MaintenancePaths.PathStatus.Ordinary) continue;
                if (browser.Name is "Chrome" or "Edge" or "Brave" or "Vivaldi")
                {
                    foreach (var profileDir in SafeEnumerateDirectories(basePath, incomplete))
                        foreach (var cacheSub in new[] { "Cache", "Code Cache", "GPUCache" })
                            yield return Path.Combine(profileDir, cacheSub);
                }
                else if (browser.Name is "Opera" or "OperaGX")
                {
                    // Opera paths are profile roots, NEVER cache roots. Only named cache
                    // subdirectories can be touched; bookmarks, cookies, logins stay intact.
                    foreach (var cacheSub in new[] { "Cache", "Code Cache", "GPUCache" })
                        yield return Path.Combine(basePath, cacheSub);
                }
                else if (browser.Name == "Firefox" &&
                    string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(basePath)), "cache2", StringComparison.OrdinalIgnoreCase))
                    yield return basePath;
                // Unknown browsers: fail closed.
            }
        }

        public static Task<long> ClearBrowserCacheAsync(BrowserCacheEntry browser) =>
            QuickCleanService.RunExclusiveAsync(() => ClearBrowserCacheCore(browser));

        internal static long ClearBrowserCacheCore(BrowserCacheEntry browser)
        {
            bool incomplete = false;
            void MarkIncomplete() => incomplete = true;
            var roots = UniqueCacheRoots(BrowserCacheDirectories(browser, MarkIncomplete));
            if (incomplete) throw new PartialCleanupException(0);
            long removed = roots.Sum(path => MaintenancePaths.CleanFiles(path, TimeSpan.FromDays(2), incomplete: MarkIncomplete));
            if (incomplete) throw new PartialCleanupException(removed);
            return removed;
        }

        public static async Task<WinREStatus> GetWinREStatusAsync(System.Threading.CancellationToken ct = default)
        {
            var result = await RecoveryMetadataProbe.WinReAsync(ct).ConfigureAwait(false);
            return ParseWinREStatus(result.Success, result.Output);
        }

        // reagentc output is localized; only a recognized, unambiguous status
        // is evidence. Unknown language/format is not evidence of Disabled.
        internal static WinREStatus ParseWinREStatus(bool success, string output)
        {
            if (!success) return new(false, false);
            var values = output.Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.StartsWith("Windows RE status:", StringComparison.OrdinalIgnoreCase))
                .Select(line => line[(line.IndexOf(':') + 1)..].Trim())
                .ToArray();
            if (values.Length != 1) return new(false, false);
            if (values[0].Equals("Enabled", StringComparison.OrdinalIgnoreCase)) return new(true, true);
            if (values[0].Equals("Disabled", StringComparison.OrdinalIgnoreCase)) return new(true, false);
            return new(false, false);
        }

        public static Task<bool> EnableWinREAsync() =>
            BoundedProcessOutput.SucceedsAsync(BoundedProcessOutput.Hidden(SystemExecutables.System32("reagentc.exe"), "/enable"));

        // ===== Εργαλεία Υγείας & Συντήρησης Συστήματος (ρητό αίτημα χρήστη: "τα εργαλεία υγείας
        // συντήρησης συστήματος δεν φαίνονται πουθενά" - ολόκληρη αυτή η ενότητα, port του ps1's
        // Add-HealthToolButton (~13302-13400), έλειπε εντελώς από το WPF port). Σε αντίθεση με το
        // ps1 original (ανοίγει ελαχιστοποιημένο console παράθυρο PowerShell, Invoke-DiagnosticCommand
        // ~63), εδώ η έξοδος καταγράφεται και εμφανίζεται σε MessageBox μέσα στην ίδια την εφαρμογή -
        // πιο καθαρό WPF-native αποτέλεσμα, καμία λειτουργική διαφορά.

        public static Task<ServicingResult> RunSfcScanAsync(System.Threading.CancellationToken ct = default, IProgress<int>? progress = null) => RunCommandCaptureAsync("sfc.exe", "/scannow", ct: ct, progress: progress);
        public static Task<ServicingResult> RunDismCheckHealthAsync(System.Threading.CancellationToken ct = default, IProgress<int>? progress = null) => RunCommandCaptureAsync("Dism.exe", "/Online /Cleanup-Image /CheckHealth", ct: ct, progress: progress);
        public static Task<ServicingResult> RunDismRestoreHealthAsync(System.Threading.CancellationToken ct = default, IProgress<int>? progress = null) => RunCommandCaptureAsync("Dism.exe", "/Online /Cleanup-Image /RestoreHealth", ct: ct, progress: progress);
        public static Task<ServicingResult> RunChkdskAsync(System.Threading.CancellationToken ct = default, IProgress<int>? progress = null)
        {
            var drive = Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd(Path.DirectorySeparatorChar);
            if (drive == null || drive.Length != 2 || !char.IsAsciiLetter(drive[0]) || drive[1] != ':')
                return Task.FromResult(new ServicingResult(ServicingOutcome.Failed, LanguageService.T("PcmHome_Unknown")));
            return RunCommandCaptureAsync("chkdsk.exe", drive + " /f", stdin: "Y\r\n", ct: ct, progress: progress);
        }
        public static Task<ServicingResult> RunWinSxsCleanupAsync(System.Threading.CancellationToken ct = default, IProgress<int>? progress = null) => RunCommandCaptureAsync("Dism.exe", "/online /Cleanup-Image /StartComponentCleanup", ct: ct, progress: progress);

        // ΝΕΟ - roadmap "Διαγνωστική αναφορά με ένα κλικ" - συμπίεση βασικών logs/πληροφοριών σε ένα
        // .zip, έτοιμο να μοιραστεί όταν κάποιος ζητά βοήθεια. Μαζεύει systeminfo (ίδια πηγή με το ήδη
        // υπάρχον AdvancedToolsService.CreateSystemReport) + οι τελευταίες 50 καταχωρήσεις Application/
        // System Event Log (Error/Warning μόνο - όχι θόρυβος) + το ίδιο το in-app Ιστορικό Ενεργειών.
        public static async Task<string?> GenerateDiagnosticsZipAsync()
        {
            string? tempDir = null;
            try
            {
                tempDir = SecureStorage.NewPrivateTempDir("Diagnostics");
                var sysInfoPath = Path.Combine(tempDir, "systeminfo.txt");
                if (!await AdvancedToolsService.WriteSystemInfoAsync(sysInfoPath))
                    File.WriteAllText(sysInfoPath, "systeminfo was not captured.");

                File.WriteAllText(Path.Combine(tempDir, "action_log.txt"), string.Join("\n", ActionLogService.Entries));

                var eventLogText = await Task.Run(() => CaptureRecentEventErrors());
                File.WriteAllText(Path.Combine(tempDir, "recent_event_errors.txt"), eventLogText);

                var zipPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    $"OptimizerWpf_Diagnostics_{DateTime.Now:yyyyMMdd_HHmmss}.zip");
                System.IO.Compression.ZipFile.CreateFromDirectory(tempDir, zipPath);
                Process.Start(new ProcessStartInfo(SystemExecutables.Explorer, $"/select,\"{zipPath}\"") { UseShellExecute = true });
                return zipPath;
            }
            catch { return null; }
            finally { if (tempDir != null) try { Directory.Delete(tempDir, true); } catch { } }
        }

        private static string CaptureRecentEventErrors()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var logName in new[] { "Application", "System" })
            {
                try
                {
                    var session = new System.Diagnostics.Eventing.Reader.EventLogQuery(logName, System.Diagnostics.Eventing.Reader.PathType.LogName,
                        "*[System[(Level=1 or Level=2)]]");
                    using var reader = new System.Diagnostics.Eventing.Reader.EventLogReader(session);
                    sb.AppendLine(string.Format(LanguageService.T("Health_EventLogHeader"), logName));
                    var count = 0;
                    for (var e = reader.ReadEvent(); e != null && count < 25; e = reader.ReadEvent())
                    {
                        sb.AppendLine($"[{e.TimeCreated:yyyy-MM-dd HH:mm}] {e.LevelDisplayName} - {e.ProviderName}: {e.FormatDescription()?.Split('\n').FirstOrDefault()}");
                        count++;
                    }
                    sb.AppendLine();
                }
                catch (Exception ex) { sb.AppendLine($"=== {logName}: {ex.Message} ===\n"); }
            }
            return sb.ToString();
        }

        // ΝΕΟ - roadmap "Αναφορά μπαταρίας" - powercfg /batteryreport είναι το επίσημο εργαλείο των
        // Windows (υγεία μπαταρίας, χωρητικότητα σχεδίασης έναντι πραγματικής) - η εφαρμογή απλώς
        // παράγει την αναφορά και την ανοίγει στον προεπιλεγμένο browser (ίδιο πνεύμα με το ήδη
        // υπάρχον AdvancedToolsService.CreateSystemReport). Σε desktop χωρίς μπαταρία το powercfg
        // επιστρέφει μη-μηδενικό κωδικό εξόδου - honest failure, καμία ψεύτικη αναφορά.
        public static async Task<bool> GenerateBatteryReportAsync()
        {
            string path;
            try { path = SecureStorage.NewReportPath("Battery", ".html"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
            var exit = await BoundedProcessOutput.RunForExitAsync(
                BoundedProcessOutput.Hidden(SystemExecutables.System32("powercfg.exe"), $"/batteryreport /output \"{path}\""));
            if (exit != 0 || !System.IO.File.Exists(path)) return false;
            return ShellLauncher.Open(path);
        }

        public static Task<bool> OptimizeSsdRetrimAsync() => BoundedProcessOutput.SucceedsAsync(
            BoundedProcessOutput.HiddenPowerShell("$ErrorActionPreference='Stop'; Optimize-Volume -DriveLetter C -ReTrim"));

        // Read-only fixed-drive shortcut scan. An inaccessible root or
        // failed COM/target query makes the count unknown, not zero.
        public static async Task<int?> FixBrokenShortcutsAsync()
        {
            const string script = @"
$shellCom = New-Object -ComObject WScript.Shell
$searchPaths = @([Environment]::GetFolderPath('DesktopDirectory'), [Environment]::GetFolderPath('StartMenu')) | Select-Object -Unique
$brokenCount = 0
foreach ($root in $searchPaths) {
    if ([string]::IsNullOrWhiteSpace($root)) { throw 'Shortcut root unavailable' }
    if (-not (Test-Path -LiteralPath $root -ErrorAction Stop)) { continue }
    foreach ($item in (Get-ChildItem -LiteralPath $root -Recurse -Filter *.lnk -File -ErrorAction Stop)) {
        $shortcut = $shellCom.CreateShortcut($item.FullName)
        if ($shortcut.Hotkey) { continue }
        $target = $shortcut.TargetPath
        if ($target -notmatch '^[A-Za-z]:\\' -or ($target -match '%')) { continue }
        $drive = [IO.DriveInfo]::new($target.Substring(0,3))
        if (-not $drive.IsReady -or $drive.DriveType -ne [IO.DriveType]::Fixed) { continue }
        if (-not (Test-Path -LiteralPath $target -ErrorAction Stop)) { $brokenCount++ }
    }
}
Write-Output $brokenCount
";
            var result = await RecoveryMetadataProbe.ReadPowerShellQueryAsync(script, TimeSpan.FromSeconds(45), 128)
                .ConfigureAwait(false);
            return ParseShortcutCount(result.Success, result.Output);
        }

        internal static int? ParseShortcutCount(bool success, string output) =>
            success && int.TryParse(output.Trim(), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var count) ? count : null;

        // Απευθείας ανάγνωση μητρώου (ΟΧΙ shell-out σε PowerShell, πιο απλό/γρήγορο για μια απλή τιμή) -
        // port του ps1's .NET Framework version check (~13398).
        public static string GetDotNetFrameworkVersionInfo()
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full");
            var release = key?.GetValue("Release") as int?;
            return release switch
            {
                >= 528040 => $"{LanguageService.T("HealthSvc_DotNetInstalledPrefix")}{release}{LanguageService.T("HealthSvc_DotNet48Plus")}",
                >= 461808 => $"{LanguageService.T("HealthSvc_DotNetInstalledPrefix")}{release}{LanguageService.T("HealthSvc_DotNet472")}",
                not null => $"{LanguageService.T("HealthSvc_DotNetInstalledPrefix")}{release}{LanguageService.T("HealthSvc_DotNetOlder")}",
                null => LanguageService.T("HealthSvc_DotNetNotFound"),
            };
        }

        // ===== helpers =====

        internal static string? GetExePath(string uninstallString)
        {
            var s = Environment.ExpandEnvironmentVariables(uninstallString.Trim());
            if (s.StartsWith('"'))
            {
                var endQuote = s.IndexOf('"', 1);
                if (endQuote <= 1) return null;
                s = s[1..endQuote];
            }
            else
            {
                // An unquoted command with spaces is ambiguous: do not infer a missing executable.
                var match = System.Text.RegularExpressions.Regex.Match(s, @"^([A-Za-z]:\\[^\s""]+\.exe)(?:\s|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (!match.Success) return null;
                s = match.Groups[1].Value;
            }
            return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s : null;
        }

        private static bool IsProtected(string path, string[] protectedPaths)
        {
            if (MaintenancePaths.IsProtectedMaintenancePath(path)) return true;
            try
            {
                var full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));
                return protectedPaths.Any(p => string.Equals(Path.GetFullPath(p), full, StringComparison.OrdinalIgnoreCase) ||
                    MaintenancePaths.IsWithin(p, full));
            }
            catch { return true; }
        }

        internal static bool IsConfirmedMissingLocalPath(string path)
        {
            try
            {
                var expanded = Environment.ExpandEnvironmentVariables(path);
                if (!System.Text.RegularExpressions.Regex.IsMatch(expanded, @"^[A-Za-z]:\\") || expanded.Contains('%')) return false;
                var full = Path.GetFullPath(expanded);
                var root = Path.GetPathRoot(full);
                if (root == null || root.Equals(full, StringComparison.OrdinalIgnoreCase)) return false;
                var drive = new DriveInfo(root);
                if (!drive.IsReady || drive.DriveType != DriveType.Fixed) return false;
                // Validate every component before probing: a missing ancestor must
                // not make an alternate stream, wildcard or ambiguous name eligible.
                var relative = full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
                if (relative.Any(part => part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    part.EndsWith('.') || part.EndsWith(' '))) return false;
                return MaintenancePaths.ClassifyLocalPath(full) == MaintenancePaths.PathStatus.Missing;
            }
            catch { return false; }
        }

        private static string HiveName(RegistryKey hive) => hive == Registry.LocalMachine ? "HKLM" : "HKCU";

        private static (RegistryKey? Hive, string SubKey) SplitRegPath(string fullPath)
        {
            if (fullPath.StartsWith("HKLM\\")) return (Registry.LocalMachine, fullPath["HKLM\\".Length..]);
            if (fullPath.StartsWith("HKCU\\")) return (Registry.CurrentUser, fullPath["HKCU\\".Length..]);
            return (null, "");
        }

        private static string SafeFileName(string name) =>
            string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

        private static IEnumerable<string> SafeEnumerateDirectories(string root, Action? incomplete = null)
        {
            try
            {
                var status = MaintenancePaths.ClassifyLocalPath(root);
                if (status is MaintenancePaths.PathStatus.Unavailable or MaintenancePaths.PathStatus.Missing)
                    incomplete?.Invoke();
                return status == MaintenancePaths.PathStatus.Ordinary ? Directory.GetDirectories(root) : Array.Empty<string>();
            }
            catch { incomplete?.Invoke(); return Array.Empty<string>(); }
        }

        private static IEnumerable<string> SafeEnumerateFilesTopDown(string dir)
        {
            try { return Directory.EnumerateFiles(dir); } catch { return Array.Empty<string>(); }
        }

        // Χρησιμοποιείται από τα εργαλεία υγείας (SFC/DISM/CHKDSK/WinSxS) - μπορεί να πάρει αρκετά
        // λεπτά (ειδικά DISM RestoreHealth), γι' αυτό Task.Run + καμία timeout εδώ (ο καλών code-behind
        // δείχνει StatusService.SetBusy όσο περιμένει).
        private static Task<ServicingResult> RunCommandCaptureAsync(string fileName, string arguments, string? stdin = null,
            System.Threading.CancellationToken ct = default, IProgress<int>? progress = null) =>
            GearWinCore.RunAsync(CoreWork.Repair, async () =>
            {
                // Cancellation is an admission decision, not a forced termination of servicing.
                ct.ThrowIfCancellationRequested();
                try
                {
                    var psi = new ProcessStartInfo(NativeServicingPath(fileName, Environment.SystemDirectory,
                        Environment.Is64BitOperatingSystem, Environment.Is64BitProcess), arguments)
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        RedirectStandardInput = stdin != null,
                        StandardOutputEncoding = ServicingOutput.EncodingFor(fileName),
                        StandardErrorEncoding = ServicingOutput.EncodingFor(fileName),
                    };
                    using var process = Process.Start(psi);
                    if (process == null) return new ServicingResult(ServicingOutcome.Failed, LanguageService.T("HealthSvc_ProcessStartFailed"));
                    var stdout = ReadBoundedOutputAsync(progress == null ? process.StandardOutput
                        : new ServicingOutput.ProgressReader(process.StandardOutput, progress));
                    var stderr = ReadBoundedOutputAsync(process.StandardError);
                    if (stdin != null)
                    {
                        try { await process.StandardInput.WriteAsync(stdin); }
                        catch (IOException) { /* child already closed its input */ }
                        finally { try { process.StandardInput.Close(); } catch (IOException) { } }
                    }
                    // Keep the repair lease until the actual transaction process exits.
                    await process.WaitForExitAsync();
                    await Task.WhenAll(stdout, stderr);
                    var output = await stdout;
                    var error = await stderr;
                    if (!string.IsNullOrWhiteSpace(error)) output += Environment.NewLine + error;
                    return DescribeServicingExit(fileName, process.ExitCode, output);
                }
                catch (Exception ex)
                {
                    return new ServicingResult(ServicingOutcome.Failed, $"{LanguageService.T("HealthSvc_ErrorPrefix")}{ex.Message}");
                }
            }, ct: ct);

        internal static string NativeServicingPath(string fileName, string systemDirectory, bool is64BitOs, bool is64BitProcess)
        {
            if (fileName is not ("sfc.exe" or "Dism.exe" or "chkdsk.exe")) throw new ArgumentException("Unknown servicing executable.", nameof(fileName));
            var directory = is64BitOs && !is64BitProcess
                ? Path.Combine(Path.GetDirectoryName(systemDirectory)!, "Sysnative")
                : systemDirectory;
            return Path.Combine(directory, fileName);
        }

        internal static ServicingResult DescribeServicingExit(string fileName, int exitCode, string output)
        {
            // A successful DISM transaction requiring restart must not chain SFC.
            // CHKDSK can schedule an offline check rather than complete it now;
            // the command exit alone does not verify the disk or a scheduled run.
            var outcome = exitCode == 3010 && string.Equals(fileName, "Dism.exe", StringComparison.OrdinalIgnoreCase)
                ? ServicingOutcome.RestartRequired
                : string.Equals(fileName, "chkdsk.exe", StringComparison.OrdinalIgnoreCase) && exitCode is 0 or 1
                    ? ServicingOutcome.Unconfirmed
                    : exitCode == 0 ? ServicingOutcome.Completed : ServicingOutcome.Failed;
            var detail = outcome == ServicingOutcome.RestartRequired ? " [ERROR_SUCCESS_REBOOT_REQUIRED]" : "";
            // Put exit evidence first so the existing bounded message box never
            // truncates it away behind lengthy servicing output.
            return new ServicingResult(outcome, "Exit code: " + exitCode + detail + Environment.NewLine + output);
        }

        internal static async Task<string> ReadBoundedOutputAsync(TextReader reader, int limit = 32768)
        {
            if (limit < 1 || limit > 65536) throw new ArgumentOutOfRangeException(nameof(limit));
            // Mutation clients retain the bounded display prefix, but never
            // cancel or terminate a running servicing transaction.
            var result = await BoundedProcessOutput.ReadAsync(reader, limit, System.Threading.CancellationToken.None)
                .ConfigureAwait(false);
            return result.Exceeded ? result.Text + "\n[Output truncated]" : result.Text;
        }

    }
}
