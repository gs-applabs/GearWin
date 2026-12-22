using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    // Launcher = "Steam" | "Epic" | "GOG" | "EA" | "Ubisoft" | "Xbox". LaunchTarget: URI (steam://, epic) ή διαδρομή .exe.
    public record GameEntry(string Launcher, string Id, string Name, string InstallDir, long SizeBytes,
        DateTime? LastPlayed, bool UpdatePending, string? LaunchTarget, string? UninstallTarget, string? VerifyTarget)
    {
        public GameInstallMetadata? Metadata { get; init; }
        public IReadOnlyList<WorkshopItem>? WorkshopItems { get; init; }
    }

    // Manifest-reported installation evidence, not subscription or entitlement.
    public sealed record WorkshopItem(string Id, long? Bytes, string? ManifestId, DateTime? Updated);

    public sealed record DlcDepotEvidence(string AppId, string DepotId, string? ManifestId, long? Bytes);

    // Local provider evidence, not store/catalog metadata. Null means not reported.
    public sealed record GameInstallMetadata(string Source, string? Version = null,
        string? BuildId = null, string? TargetBuildId = null, DateTime? LastUpdated = null,
        long? DownloadBytes = null, long? DownloadedBytes = null, int? InstalledDepots = null,
        bool? UpdateKnown = null, long? PlaytimeMinutes = null, string? DlcDepotAppIds = null,
        IReadOnlyList<DlcDepotEvidence>? DlcDepots = null);


    // 6.1.0 - βιβλιοθήκη παιχνιδιών: εντοπίζει τοπικά εγκατεστημένα παιχνίδια από Steam, Epic Games, GOG, Ubisoft
    // Connect και Xbox/Game Pass (φάκελος XboxGames), σε μία λίστα - ΜΟΝΟ ανάγνωση τοπικών αρχείων/μητρώου,
    // καμία σύνδεση σε λογαριασμό/δίκτυο. Ό,τι ξέρει ο ίδιος ο launcher (π.χ. εκκρεμής ενημέρωση Steam) το
    // διαβάζουμε από τα δικά του manifests· ενημέρωση/εγκατάσταση γίνεται από τον launcher (ανοίγουμε το
    // steam:// URI) - δεν παριστάνουμε ότι κατεβάζουμε οι ίδιοι.
    public static class GameLibraryService
    {
        // Patchback provider/ID identity; do not merge editions by title.
        internal const int LibraryPageSize = 24;
        internal const int FavoriteLimit = 2048;

        internal static string? FavoriteKey(GameEntry entry)
        {
            if (entry.Launcher is not ("Steam" or "Epic" or "GOG" or "EA" or "Ubisoft" or "Xbox") ||
                string.IsNullOrWhiteSpace(entry.Id) || entry.Id.Length > 256 ||
                entry.Id.Any(char.IsControl)) return null;
            return entry.Launcher + ":" + entry.Id;
        }

        internal enum LibrarySort { Name, LastPlayed, ReportedSize, UpdatePending }

        internal static IReadOnlyList<GameEntry> FilterLibrary(IEnumerable<GameEntry> entries,
            IEnumerable<string>? favoriteKeys, string launcher, string term, bool onlyFavorites,
            bool onlyUpdates = false, LibrarySort sort = LibrarySort.Name)
        {
            var favorites = new HashSet<string>((favoriteKeys ?? Array.Empty<string>()).Take(FavoriteLimit),
                StringComparer.Ordinal);
            var filtered = entries.Where(g => launcher.Length == 0 || g.Launcher == launcher)
                .Where(g => term.Length == 0 || g.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase))
                .Where(g => !onlyFavorites || FavoriteKey(g) is string key && favorites.Contains(key))
                .Where(g => !onlyUpdates || g.UpdatePending);
            var pinned = filtered.OrderByDescending(g => FavoriteKey(g) is string key && favorites.Contains(key));
            var ordered = sort switch
            {
                LibrarySort.LastPlayed => pinned.ThenByDescending(g => g.LastPlayed.HasValue).ThenByDescending(g => g.LastPlayed),
                LibrarySort.ReportedSize => pinned.ThenByDescending(g => g.SizeBytes > 0).ThenByDescending(g => Math.Max(0, g.SizeBytes)),
                LibrarySort.UpdatePending => pinned.ThenByDescending(g => g.UpdatePending),
                _ => pinned
            };
            return ordered.ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(g => g.Launcher, StringComparer.Ordinal).ThenBy(g => g.Id, StringComparer.Ordinal)
                .ThenBy(g => g.InstallDir, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        // Sum only reported nonnegative byte sizes. Do not claim that unknown
        // sizes are zero, and never overflow a UI summary on malformed metadata.
        internal sealed record LibrarySize(long ReportedBytes, int UnknownCount, bool Overflow);
        internal static LibrarySize SummarizeSize(IEnumerable<GameEntry> entries)
        {
            long sum = 0;
            int unknown = 0;
            bool overflow = false;
            foreach (var entry in entries)
            {
                if (entry.SizeBytes <= 0) { unknown++; continue; }
                if (entry.SizeBytes > long.MaxValue - sum) { sum = long.MaxValue; overflow = true; }
                else sum += entry.SizeBytes;
            }
            return new(sum, unknown, overflow);
        }

        // Title groups are presentation candidates only, never ownership or edition
        // matches. Preserve every provider/id/install directory and all original actions.
        internal static IReadOnlyList<IReadOnlyList<GameEntry>> GroupProviderChoices(IEnumerable<GameEntry> entries)
            => entries.GroupBy(g => g.Name.Trim(), StringComparer.CurrentCultureIgnoreCase)
                .Select(g => (IReadOnlyList<GameEntry>)g.ToArray()).ToArray();

        internal static string? SteamInstallTarget(GameEntry game) =>
            game.Launcher == "Steam" && uint.TryParse(game.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && id > 0 ? $"steam://install/{id}" : null;

        // Match every destructive/repair URI to the selected Steam identity.
        // Never forward a raw manifest-provided command or cross-app target.
        internal static string? SteamRecordedAction(GameEntry game, string kind)
        {
            if (game.Launcher != "Steam" || !uint.TryParse(game.Id, NumberStyles.None,
                CultureInfo.InvariantCulture, out var id) || id == 0) return null;
            var (expected, recorded) = kind switch
            {
                "play" => ($"steam://rungameid/{id}", game.LaunchTarget),
                "verify" => ($"steam://validate/{id}", game.VerifyTarget),
                "uninstall" => ($"steam://uninstall/{id}", game.UninstallTarget),
                _ => ((string?)null, (string?)null)
            };
            return expected != null && string.Equals(expected, recorded, StringComparison.Ordinal) ? expected : null;
        }

        internal static bool CanOpenGameFolder(GameEntry game)
        {
            if (FavoriteKey(game) == null || !IsLocalDrivePath(game.InstallDir)) return false;
            try
            {
                var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(game.InstallDir));
                return !string.Equals(full, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full)!),
                    StringComparison.OrdinalIgnoreCase) && MaintenancePaths.IsOrdinaryLocalPath(full) && Directory.Exists(full);
            }
            catch { return false; }
        }

        // Client handoff only; no ownership, transfer or installation result.
        // Fixed Program Files candidates avoid executing registry-provided commands.
        internal static IReadOnlyList<string> ProviderClientCandidates(string provider, string programFiles, string programFilesX86)
        {
            string? relative = provider switch
            {
                "EA" => @"Electronic Arts\EA Desktop\EA Desktop\EADesktop.exe",
                "GOG" => @"GOG Galaxy\GalaxyClient.exe",
                "Ubisoft" => @"Ubisoft\Ubisoft Game Launcher\UbisoftConnect.exe",
                _ => null
            };
            if (relative == null) return Array.Empty<string>();
            return new[] { programFiles, programFilesX86 }
                .Where(root => !string.IsNullOrWhiteSpace(root) && Path.IsPathFullyQualified(root))
                .Select(root => Path.Combine(root, relative))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal static string? ProviderLibraryTarget(GameEntry game) =>
            FavoriteKey(game) == null || game.Launcher == "Steam" ? null : ProviderHubTarget(game.Launcher);

        internal static string? ProviderHubTarget(string provider) => ResolveProviderHub(provider,
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            p => MaintenancePaths.IsOrdinaryLocalPath(p) && File.Exists(p));

        // Dependency-injected path admission for deterministic tests; use only fixed
        // client candidates and explicit store/library URIs.
        internal static string? ResolveProviderHub(string provider, string programFiles,
            string programFilesX86, Func<string, bool> isOrdinaryFile)
        {
            if (provider == "Steam") return "steam://open/games";
            if (provider == "Epic") return "com.epicgames.launcher://store/library";
            if (provider == "Xbox") return "ms-windows-store://mylibrary";
            foreach (var candidate in ProviderClientCandidates(provider, programFiles, programFilesX86))
                if (isOrdinaryFile(candidate)) return candidate;
            return null;
        }

        // Fixed provider-owned web destinations. These are navigation handoffs,
        // never evidence of ownership, download completion, or mod installation.
        internal static string? ContentManagementTarget(GameEntry game, string kind)
        {
            if (game.Launcher == "Steam" &&
                uint.TryParse(game.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var appId) && appId > 0)
                return kind switch
                {
                    "downloads" => "steam://open/downloads",
                    "library" => "steam://open/games",
                    "dlc" => $"https://store.steampowered.com/dlc/{appId}/",
                    "mods" => $"https://steamcommunity.com/app/{appId}/workshop/",
                    "dlc-help" => "https://help.steampowered.com/en/faqs/view/6948-51e6-e624-8a84",
                    _ => null
                };
            if (FavoriteKey(game) == null) return null;
            if (game.Launcher == "Xbox" && kind == "store-updates")
                return "ms-windows-store://downloadsandupdates";
            if (kind == "provider-dlc-help")
                return game.Launcher switch
                {
                    "EA" => "https://help.ea.com/en/articles/platforms/download-and-play-ea-app-games/",
                    "GOG" => "https://support.gog.com/hc/en-us/articles/4411524216977-How-do-I-install-my-DLC?product=gog",
                    "Ubisoft" => "https://www.ubisoft.com/en-ca/help/purchases-and-rewards/article/checking-if-your-content-is-installed-on-ubisoft-connect-pc/000061437",
                    _ => null
                };
            if (kind == "provider-install-help")
                return game.Launcher switch
                {
                    "Ubisoft" => "https://www.ubisoft.com/en-au/help/connectivity-and-performance/article/installing-a-game-through-ubisoft-connect-pc/000060552",
                    "GOG" => "https://www.gog.com/account",
                    _ => null
                };
            if (kind == "provider-remove-help" && game.Launcher == "Ubisoft")
                return "https://www.ubisoft.com/en-gb/help/connectivity-and-performance/article/uninstalling-a-game-in-ubisoft-connect-pc/000060777";
            if (kind == "help")
                return game.Launcher switch
                {
                    "EA" => "https://help.ea.com/en/articles/platforms/download-and-play-ea-app-games/",
                    "Epic" => "https://www.epicgames.com/help/",
                    "GOG" => "https://support.gog.com/",
                    "Ubisoft" => "https://www.ubisoft.com/help",
                    "Xbox" => "https://support.xbox.com/",
                    _ => null
                };
            return null;
        }

        // Explicitly selected local artwork for all providers, using the same
        // provider-scoped key as favorites. No arbitrary URL or directory scan.
        internal static bool IsCoverPath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length > 1024) return false;
            try
            {
                if (!Path.IsPathFullyQualified(path) ||
                    !System.Text.RegularExpressions.Regex.IsMatch(path, @"^[A-Za-z]:[\\/]")) return false;
                var ext = Path.GetExtension(path).ToLowerInvariant();
                return ext is ".jpg" or ".jpeg" or ".png";
            }
            catch { return false; }
        }

        // All supported providers can expose a conventional local portrait.
        // Look only at exact names within the registered installation root;
        // never guess from screenshots or scan unrelated directories.
        internal static IReadOnlyList<string> LocalCoverCandidates(GameEntry entry)
        {
            if (FavoriteKey(entry) == null || string.IsNullOrWhiteSpace(entry.InstallDir))
                return Array.Empty<string>();
            try
            {
                if (!Path.IsPathFullyQualified(entry.InstallDir) ||
                    !System.Text.RegularExpressions.Regex.IsMatch(entry.InstallDir, @"^[A-Za-z]:[\\/]"))
                    return Array.Empty<string>();
                var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(entry.InstallDir));
                if (string.Equals(root, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(root)!),
                    StringComparison.OrdinalIgnoreCase)) return Array.Empty<string>();
                return new[] { "cover.jpg", "cover.jpeg", "cover.png", "folder.jpg" }
                    .Select(name => Path.Combine(root, name)).ToArray();
            }
            catch { return Array.Empty<string>(); }
        }

        // Local launcher artwork only; no account, HTTP, webview or new service.
        // Old flat Steam cache and current per-app/hash layout. Reject untrusted
        // IDs, paths and oversized files. Bounded traversal of one hash level.
        internal static string? FindLocalSteamCover(string? root, GameEntry entry)
        {
            if (entry.Launcher != "Steam" || root == null ||
                entry.Id.Length is < 1 or > 20 || !entry.Id.All(c => c >= '0' && c <= '9')) return null;
            try
            {
                var cache = Path.Combine(root, "appcache", "librarycache");
                if (!MaintenancePaths.IsOrdinaryLocalPath(cache)) return null;
                bool Safe(string p)
                {
                    try
                    {
                        return MaintenancePaths.IsWithin(cache, p) && MaintenancePaths.IsOrdinaryLocalPath(p) &&
                            File.Exists(p) && new FileInfo(p).Length is > 0 and <= 8 * 1024 * 1024;
                    }
                    catch { return false; }
                }
                var flat = Path.Combine(cache, entry.Id + "_library_600x900.jpg");
                if (Safe(flat)) return flat;
                var app = Path.Combine(cache, entry.Id);
                if (!MaintenancePaths.IsOrdinaryLocalPath(app) || !Directory.Exists(app)) return null;
                var direct = Path.Combine(app, "library_600x900.jpg");
                if (Safe(direct)) return direct;
                foreach (var sub in Directory.EnumerateDirectories(app).Take(32))
                {
                    if (!MaintenancePaths.IsOrdinaryLocalPath(sub)) continue;
                    var candidate = Path.Combine(sub, "library_600x900.jpg");
                    if (Safe(candidate)) return candidate;
                }
            }
            catch { /* Missing/unavailable art is a normal fallback. */ }
            return null;
        }

        // ── Steam ────────────────────────────────────────────────────────────────────────────

        // Ελάχιστος parser για το Valve KeyValues (VDF): "key" "value" και "key" { ... } εμφωλευμένα.
        internal const int MaxManifestCharacters = 8 * 1024 * 1024;
        internal const int MaxProviderEntries = 10000;

        public static Dictionary<string, object> ParseVdf(string text)
        {
            if (text.Length > MaxManifestCharacters) throw new FormatException("VDF size limit");
            int i = 0, nodes = 0;
            return ParseBlock(text, ref i, ref nodes, topLevel: true);
        }

        private static Dictionary<string, object> ParseBlock(string s, ref int i, ref int nodes, bool topLevel, int depth = 0)
        {
            if (depth > 64) throw new FormatException("VDF nesting limit");
            var result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length)
                {
                    if (!topLevel) throw new FormatException("Unclosed VDF block");
                    return result;
                }
                if (s[i] == '}')
                {
                    if (topLevel) throw new FormatException("Unexpected VDF block end");
                    i++;
                    return result;
                }
                if (s[i] != '"') throw new FormatException("Expected VDF key");
                if (++nodes > 200000) throw new FormatException("VDF node limit");
                var key = ReadQuoted(s, ref i);
                SkipWs(s, ref i);
                object value;
                if (i < s.Length && s[i] == '{') { i++; value = ParseBlock(s, ref i, ref nodes, false, depth + 1); }
                else if (i < s.Length && s[i] == '"') value = ReadQuoted(s, ref i);
                else throw new FormatException("Missing VDF value");
                if (!result.TryAdd(key, value)) throw new FormatException("Ambiguous duplicate VDF key");
            }
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length)
            {
                if (char.IsWhiteSpace(s[i]) || (i == 0 && s[i] == '\uFEFF')) i++;
                else if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; }
                else break;
            }
        }

        private static string ReadQuoted(string s, ref int i)
        {
            i++;
            var sb = new System.Text.StringBuilder();
            while (i < s.Length && s[i] != '"')
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char next = s[i + 1];
                    if (next is '\\' or '"' or 'n' or 't')
                    {
                        sb.Append(next == 'n' ? '\n' : next == 't' ? '\t' : next);
                        i += 2;
                        continue;
                    }
                    // Older library records may contain unescaped Windows separators.
                    sb.Append('\\');
                    i++;
                    continue;
                }
                sb.Append(s[i++]);
            }
            if (i >= s.Length) throw new FormatException("Unclosed VDF string");
            i++;
            return sb.ToString();
        }

        internal static bool IsLocalDrivePath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length > 1024 || path.Any(char.IsControl)) return false;
            try
            {
                return System.Text.RegularExpressions.Regex.IsMatch(path, @"^[A-Za-z]:[\\/]") &&
                    Path.IsPathFullyQualified(path) && !path[2..].Contains(':');
            }
            catch { return false; }
        }

        private static string? SteamInstallDirectory(string library, string folder)
        {
            if (!IsLocalDrivePath(library) || ModPackagePreflight.RelativePath(folder, false) != folder ||
                folder.Contains('/')) return null;
            try
            {
                var common = Path.GetFullPath(Path.Combine(library, "steamapps", "common"));
                var directory = Path.GetFullPath(Path.Combine(common, folder));
                return MaintenancePaths.IsWithin(common, directory) && !string.Equals(common, directory, StringComparison.OrdinalIgnoreCase)
                    ? directory : null;
            }
            catch { return null; }
        }

        private static string? Str(Dictionary<string, object> d, string key) => d.TryGetValue(key, out var v) ? v as string : null;
        internal static string? MetadataText(string? value) =>
            !string.IsNullOrWhiteSpace(value) && value.Length <= 256 && !value.Any(char.IsControl) ? value.Trim() : null;
        private static long? Nonnegative(string? value) =>
            long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) && n >= 0 ? n : null;
        private static string? Build(string? value) => Nonnegative(value) is > 0 ? value : null;
        private static DateTime? LocalUnix(long? seconds) =>
            seconds is > 0 and <= 253402300799L ? DateTimeOffset.FromUnixTimeSeconds(seconds.Value).LocalDateTime : null;

        // A depot explicitly naming a DLC app is evidence of a reported local
        // depot only. Some DLC has no separate depot; absence is not non-ownership.
        internal static IReadOnlyList<DlcDepotEvidence>? ReadDlcDepots(Dictionary<string, object> app)
        {
            if (!app.TryGetValue("InstalledDepots", out var raw) ||
                raw is not Dictionary<string, object> depots || depots.Count > 10000) return null;
            var rows = new List<DlcDepotEvidence>();
            foreach (var pair in depots)
            {
                if (!uint.TryParse(pair.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var depotId) ||
                    depotId == 0 || pair.Value is not Dictionary<string, object> row ||
                    !uint.TryParse(Str(row, "dlcappid"), NumberStyles.None, CultureInfo.InvariantCulture, out var dlcId) ||
                    dlcId == 0) continue;
                var manifest = ulong.TryParse(Str(row, "manifest"), NumberStyles.None, CultureInfo.InvariantCulture, out var m)
                    && m > 0 ? m.ToString(CultureInfo.InvariantCulture) : null;
                rows.Add(new(dlcId.ToString(CultureInfo.InvariantCulture), depotId.ToString(CultureInfo.InvariantCulture),
                    manifest, Nonnegative(Str(row, "size"))));
            }
            return rows.OrderBy(x => x.AppId, StringComparer.Ordinal).ThenBy(x => x.DepotId, StringComparer.Ordinal).ToArray();
        }

        internal static string? DlcStoreTarget(GameEntry game, string dlcId)
        {
            if (game.Launcher != "Steam" ||
                !uint.TryParse(game.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var baseId) || baseId == 0 ||
                !uint.TryParse(dlcId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == 0 ||
                game.Metadata?.DlcDepots?.Any(x => x.AppId == dlcId) != true) return null;
            return $"https://store.steampowered.com/app/{id}/";
        }

        internal static GameInstallMetadata SteamMetadata(Dictionary<string, object> app, bool updatePending)
        {
            long? total = updatePending ? Nonnegative(Str(app, "BytesToDownload")) : null;
            long? done = updatePending ? Nonnegative(Str(app, "BytesDownloaded")) : null;
            if (total is not > 0 || done > total) { total = null; done = null; }
            int? depots = app.TryGetValue("InstalledDepots", out var raw) && raw is Dictionary<string, object> entries
                ? entries.Count : null;
            string? dlcIds = null;
            if (raw is Dictionary<string, object> depotRows)
            {
                var ids = depotRows.Values.OfType<Dictionary<string, object>>()
                    .Select(d => Build(Str(d, "dlcappid"))).OfType<string>()
                    .Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).Take(100).ToArray();
                if (ids.Length > 0) dlcIds = string.Join(", ", ids);
            }
            return new("appmanifest.acf", BuildId: Build(Str(app, "buildid")),
                TargetBuildId: updatePending ? Build(Str(app, "TargetBuildID")) : null,
                LastUpdated: LocalUnix(Nonnegative(Str(app, "LastUpdated"))), DownloadBytes: total,
                DownloadedBytes: done, InstalledDepots: depots,
                UpdateKnown: int.TryParse(Str(app, "StateFlags"), out _) ? updatePending : null, DlcDepotAppIds: dlcIds,
                DlcDepots: ReadDlcDepots(app));
        }

        // Φάκελοι βιβλιοθήκης Steam από το libraryfolders.vdf (η ίδια η εγκατάσταση + πρόσθετοι δίσκοι).
        public static IReadOnlyList<string> ParseSteamLibraryPaths(string libraryFoldersVdf) =>
            ParseSteamLibraryPaths(libraryFoldersVdf, null);

        private static IReadOnlyList<string> ParseSteamLibraryPaths(string libraryFoldersVdf, Action? incomplete)
        {
            var paths = new List<string>();
            var root = ParseVdf(libraryFoldersVdf);
            if (!root.TryGetValue("libraryfolders", out var raw) || raw is not Dictionary<string, object> folders)
            { incomplete?.Invoke(); return paths; }
            foreach (var pair in folders)
            {
                if (!uint.TryParse(pair.Key, NumberStyles.None, CultureInfo.InvariantCulture, out _)) continue;
                var path = pair.Value is Dictionary<string, object> entry ? Str(entry, "path") : pair.Value as string;
                if (!IsLocalDrivePath(path)) { incomplete?.Invoke(); continue; }
                if (paths.Count >= 128) { incomplete?.Invoke(); break; }
                paths.Add(path!);
            }
            return paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public static GameEntry? ParseSteamManifest(string acfText, string libraryPath) =>
            ParseSteamManifest(acfText, libraryPath, null);

        private static GameEntry? ParseSteamManifest(string acfText, string libraryPath, Action? incomplete)
        {
            try
            {
                var root = ParseVdf(acfText);
                if (!root.TryGetValue("AppState", out var raw) || raw is not Dictionary<string, object> app ||
                    !uint.TryParse(Str(app, "appid"), NumberStyles.None, CultureInfo.InvariantCulture, out var appId) || appId == 0 ||
                    MetadataText(Str(app, "name")) is not string name)
                { incomplete?.Invoke(); return null; }
                if (name.StartsWith("Steamworks Common", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase)) return null;
                var installDir = SteamInstallDirectory(libraryPath, Str(app, "installdir") ?? name);
                if (installDir == null) { incomplete?.Invoke(); return null; }
                var id = appId.ToString(CultureInfo.InvariantCulture);
                var size = Nonnegative(Str(app, "SizeOnDisk")) ?? 0;
                var bytesToDownload = Nonnegative(Str(app, "BytesToDownload")) ?? 0;
                int.TryParse(Str(app, "StateFlags"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var flags);
                var updatePending = (flags & 0x2) != 0 || (flags & 0x100) != 0 || (flags != 4 && bytesToDownload > 0);
                return new GameEntry("Steam", id, name, installDir, size, LocalUnix(Nonnegative(Str(app, "LastPlayed"))), updatePending,
                    $"steam://rungameid/{id}", $"steam://uninstall/{id}", $"steam://validate/{id}") { Metadata = SteamMetadata(app, updatePending) };
            }
            catch (FormatException) { incomplete?.Invoke(); return null; }
        }

        // internal (όχι private) - το QuickCleanService το ξαναχρησιμοποιεί για τον φάκελο
        // Steam\appcache\httpcache (καθαρισμός cache launcher) αντί να ξαναμαντέψει τη διαδρομή.
        internal static string? SteamRoot() => SteamRoot(null);

        private static string? SteamRoot(Action? incomplete)
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
                if (k?.GetValue("SteamPath") is string p && Directory.Exists(p)) return p.Replace('/', '\\');
            }
            catch { incomplete?.Invoke(); }
            foreach (var cand in new[] { @"C:\Program Files (x86)\Steam", @"C:\Program Files\Steam" })
                if (Directory.Exists(cand)) return cand;
            return null;
        }

        // Read only the currently active local account. Do not select another
        // account, merge histories or retain personal identity/other config values.
        internal static IReadOnlyDictionary<string, long> ParseSteamPlaytime(string vdf)
        {
            var result = new Dictionary<string, long>(StringComparer.Ordinal);
            if (vdf.Length > 8 * 1024 * 1024) return result;
            try
            {
                var node = ParseVdf(vdf);
                foreach (var key in new[] { "UserLocalConfigStore", "Software", "Valve", "Steam", "apps" })
                {
                    if (!node.TryGetValue(key, out var value) || value is not Dictionary<string, object> next) return result;
                    node = next;
                }
                foreach (var pair in node.Take(50000))
                    if (pair.Key.Length is > 0 and <= 20 && pair.Key.All(c => c >= '0' && c <= '9') &&
                        pair.Value is Dictionary<string, object> app && Nonnegative(Str(app, "Playtime")) is long minutes)
                        result[pair.Key] = minutes;
            }
            catch (FormatException) { result.Clear(); }
            return result;
        }

        private static IReadOnlyDictionary<string, long> ReadActiveSteamPlaytime(string root)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess");
                if (key?.GetValue("ActiveUser") is int active && active != 0)
                {
                    var account = unchecked((uint)active).ToString(CultureInfo.InvariantCulture);
                    var path = Path.Combine(root, "userdata", account, "config", "localconfig.vdf");
                    if (ReadBoundedEpicFile(path) is string text) return ParseSteamPlaytime(text);
                }
            }
            catch { }
            return new Dictionary<string, long>();
        }

        internal static IReadOnlyList<WorkshopItem>? ParseWorkshopManifest(string text, string expectedAppId)
        {
            if (text.Length > 8 * 1024 * 1024 ||
                !uint.TryParse(expectedAppId, NumberStyles.None, CultureInfo.InvariantCulture, out var appId) || appId == 0) return null;
            try
            {
                var root = ParseVdf(text);
                if (!root.TryGetValue("AppWorkshop", out var value) || value is not Dictionary<string, object> app ||
                    !uint.TryParse(Str(app, "appid"), NumberStyles.None, CultureInfo.InvariantCulture, out var actual) ||
                    actual != appId ||
                    !app.TryGetValue("WorkshopItemsInstalled", out var raw) || raw is not Dictionary<string, object> installed ||
                    installed.Count > 10000) return null;
                var rows = new List<WorkshopItem>();
                foreach (var pair in installed)
                {
                    if (!ulong.TryParse(pair.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
                        id == 0 || pair.Value is not Dictionary<string, object> item) continue;
                    rows.Add(new(id.ToString(CultureInfo.InvariantCulture), Nonnegative(Str(item, "size")),
                        MetadataText(Str(item, "manifest")), LocalUnix(Nonnegative(Str(item, "timeupdated")))));
                }
                return rows.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
            }
            catch (FormatException) { return null; }
        }

        // Only a published-file ID actually reported for the selected Steam
        // installation is eligible. Opening a page never changes subscriptions.
        internal static string? WorkshopItemTarget(GameEntry game, string itemId)
        {
            if (game.Launcher != "Steam" ||
                !uint.TryParse(game.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var appId) || appId == 0 ||
                !ulong.TryParse(itemId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == 0 ||
                game.WorkshopItems?.Any(item => item.Id == itemId) != true) return null;
            return $"https://steamcommunity.com/sharedfiles/filedetails/?id={id}";
        }

        private static IReadOnlyList<WorkshopItem>? ReadWorkshopManifest(string library, string gameId)
        {
            if (!uint.TryParse(gameId, NumberStyles.None, CultureInfo.InvariantCulture, out var appId) || appId == 0)
                return null;
            try
            {
                var path = Path.Combine(library, "steamapps", "workshop", $"appworkshop_{appId}.acf");
                return ReadBoundedEpicFile(path) is string text ? ParseWorkshopManifest(text, gameId) : null;
            }
            catch { return null; }
        }

        private static IEnumerable<GameEntry> ScanSteam(Action incomplete)
        {
            var root = SteamRoot(incomplete);
            if (root == null) yield break;
            var playtime = ReadActiveSteamPlaytime(root);
            var libraries = new List<string> { root };
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            try
            {
                if (MaintenancePaths.ClassifyLocalPath(vdf) != MaintenancePaths.PathStatus.Missing)
                {
                    if (ReadBoundedEpicFile(vdf) is string text) libraries.AddRange(ParseSteamLibraryPaths(text, incomplete));
                    else incomplete();
                }
            }
            catch { incomplete(); }
            int examined = 0;
            foreach (var lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var apps = Path.Combine(lib, "steamapps");
                if (!IsLocalDrivePath(lib) || !Directory.Exists(apps) || !MaintenancePaths.IsOrdinaryLocalPath(apps))
                { incomplete(); continue; }
                string[] files;
                int remaining = MaxProviderEntries - examined;
                try { files = Directory.EnumerateFiles(apps, "appmanifest_*.acf").Take(remaining + 1).ToArray(); }
                catch { incomplete(); continue; }
                if (files.Length > remaining) incomplete();
                foreach (var f in files.Take(remaining))
                {
                    examined++;
                    GameEntry? g = null;
                    try
                    {
                        if (ReadBoundedEpicFile(f) is string text)
                        {
                            g = ParseSteamManifest(text, lib, incomplete);
                            if (g != null && !string.Equals(Path.GetFileName(f), $"appmanifest_{g.Id}.acf", StringComparison.OrdinalIgnoreCase))
                            { incomplete(); g = null; }
                        }
                        else incomplete();
                    }
                    catch { incomplete(); }
                    if (g != null)
                    {
                        // The manifest remains useful for reinstall/navigation even
                        // when its directory is unavailable; disclose that coverage gap.
                        if (!MaintenancePaths.IsOrdinaryLocalPath(g.InstallDir) || !Directory.Exists(g.InstallDir))
                            incomplete();
                        if (g.Metadata is { } metadata && playtime.TryGetValue(g.Id, out var minutes))
                            g = g with { Metadata = metadata with { PlaytimeMinutes = minutes } };
                        yield return g with { WorkshopItems = ReadWorkshopManifest(lib, g.Id) };
                    }
                }
            }
        }

        // ── Epic Games ───────────────────────────────────────────────────────────────────────

        public static GameEntry? ParseEpicManifest(string json) => ParseEpicManifest(json, null);

        private static GameEntry? ParseEpicManifest(string json, Action? incomplete)
        {
            if (json.Length > MaxManifestCharacters) { incomplete?.Invoke(); return null; }
            try
            {
                using var doc = JsonDocument.Parse(json);
                var r = doc.RootElement;
                string? S(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                var name = S("DisplayName");
                var appName = S("AppName");
                var location = S("InstallLocation");
                if (MetadataText(name) == null || MetadataText(appName) == null) { incomplete?.Invoke(); return null; }
                // Τα DLC/εργαλεία (π.χ. Unreal) έχουν bIsIncompleteInstall ή δεν έχουν δική τους εκτελέσιμη εκκίνηση.
                if (r.TryGetProperty("bIsIncompleteInstall", out var inc) && inc.ValueKind == JsonValueKind.True) return null;
                long size = r.TryGetProperty("InstallSize", out var sz) && sz.TryGetInt64(out var n) ? n : 0;
                var ns = S("CatalogNamespace");
                var item = S("CatalogItemId");
                if (location != null && !IsLocalDrivePath(location)) { incomplete?.Invoke(); return null; }
                var uri = MetadataText(ns) != null && MetadataText(item) != null
                    ? $"com.epicgames.launcher://apps/{Uri.EscapeDataString(ns)}%3A{Uri.EscapeDataString(item)}%3A{Uri.EscapeDataString(appName)}?action=launch&silent=true"
                    : null;
                return new GameEntry("Epic", appName, name, location ?? "", Math.Max(0, size), null, false, uri, null, null)
                { Metadata = new("Epic .item", Version: MetadataText(S("AppVersionString"))) };
            }
            catch { incomplete?.Invoke(); return null; }
        }

        // EGL Preview installation log (community-observed format, not a
        // stable API). Last record per installation ID wins.
        internal sealed record EpicPreviewRow(string InstallationId, string ArtifactId,
            string? Directory, string? Namespace, string? ItemId, bool Complete);

        internal static IReadOnlyList<EpicPreviewRow> ParseEpicPreview(string jsonl) => ParseEpicPreview(jsonl, null);

        private static IReadOnlyList<EpicPreviewRow> ParseEpicPreview(string jsonl, Action? incomplete)
        {
            if (jsonl.Length > MaxManifestCharacters) { incomplete?.Invoke(); return Array.Empty<EpicPreviewRow>(); }
            var latest = new Dictionary<string, EpicPreviewRow>(StringComparer.OrdinalIgnoreCase);
            using var reader = new StringReader(jsonl);
            int count = 0;
            while (reader.ReadLine() is string line)
            {
                if (++count > 50000) { incomplete?.Invoke(); break; }
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (line.Length > 65536) { incomplete?.Invoke(); continue; }
                try
                {
                    using var doc = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 16 });
                    var r = doc.RootElement;
                    if (r.ValueKind != JsonValueKind.Object) { incomplete?.Invoke(); continue; }
                    string? S(string key) => r.TryGetProperty(key, out var value) &&
                        value.ValueKind == JsonValueKind.String ? value.GetString() : null;
                    bool Valid(string? value) => !string.IsNullOrWhiteSpace(value) &&
                        value.Length <= 256 && !value.Any(char.IsControl);
                    var id = S("installationId");
                    var artifact = S("artifactId");
                    if (!Valid(id)) { incomplete?.Invoke(); continue; }
                    if (!r.TryGetProperty("complete", out var complete) ||
                        complete.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) { incomplete?.Invoke(); continue; }
                    var platform = S("platform");
                    bool windows = string.Equals(platform, "Windows", StringComparison.OrdinalIgnoreCase);
                    // Incomplete states supersede prior installed state.
                    if (!Valid(artifact) && latest.TryGetValue(id!, out var previous))
                        artifact = previous.ArtifactId;
                    latest[id!] = new EpicPreviewRow(id!, Valid(artifact) ? artifact! : "",
                        S("dir"), S("namespace"), S("itemId"), complete.ValueKind == JsonValueKind.True &&
                        windows && Valid(artifact));
                }
                catch (JsonException) { incomplete?.Invoke(); /* preserve earlier records, disclose torn append */ }
            }
            return latest.Values.ToArray();
        }

        internal static IReadOnlyList<GameEntry> MergeEpicInstallations(IEnumerable<GameEntry> legacy,
            IEnumerable<EpicPreviewRow> preview, Func<string, bool> directoryExists, Action? incomplete = null)
        {
            var old = legacy.ToList();
            var states = preview.ToList();
            var previewIds = new HashSet<string>(states.Where(r => !string.IsNullOrEmpty(r.ArtifactId))
                .Select(r => r.ArtifactId), StringComparer.OrdinalIgnoreCase);
            var results = old.Where(g => !previewIds.Contains(g.Id)).ToList();
            foreach (var row in states)
            {
                if (!row.Complete) continue;
                if (string.IsNullOrWhiteSpace(row.Directory)) { incomplete?.Invoke(); continue; }
                try
                {
                    if (!IsLocalDrivePath(row.Directory) || !directoryExists(row.Directory)) { incomplete?.Invoke(); continue; }
                    var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(row.Directory));
                    if (string.Equals(full, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full)!),
                        StringComparison.OrdinalIgnoreCase)) { incomplete?.Invoke(); continue; }
                    var prior = old.FirstOrDefault(g => string.Equals(g.Id, row.ArtifactId, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(Path.TrimEndingDirectorySeparator(g.InstallDir), Path.TrimEndingDirectorySeparator(full),
                            StringComparison.OrdinalIgnoreCase));
                    bool SafePart(string? value) => !string.IsNullOrWhiteSpace(value) &&
                        value.Length <= 256 && !value.Any(char.IsControl);
                    var uri = SafePart(row.Namespace) && SafePart(row.ItemId)
                        ? $"com.epicgames.launcher://apps/{Uri.EscapeDataString(row.Namespace!)}%3A{Uri.EscapeDataString(row.ItemId!)}%3A{Uri.EscapeDataString(row.ArtifactId)}?action=launch&silent=true"
                        : null;
                    var name = prior?.Name ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(full));
                    if (string.IsNullOrWhiteSpace(name)) name = row.ArtifactId;
                    results.Add(new GameEntry("Epic", row.ArtifactId, name, full,
                        prior?.SizeBytes ?? 0, prior?.LastPlayed, false, uri, null, null)
                    { Metadata = prior?.Metadata ?? new("Epic installations.jsonl") });
                }
                catch { incomplete?.Invoke(); /* malformed or unavailable path is not a verified installation */ }
            }
            return results.GroupBy(g => g.Id + "\0" + g.InstallDir, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First()).ToArray();
        }

        private static string? ReadBoundedEpicFile(string path)
        {
            try
            {
                if (!MaintenancePaths.IsOrdinaryLocalPath(path)) return null;
                using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (input.Length > 8 * 1024 * 1024) return null;
                using var reader = new StreamReader(input);
                var buffer = new char[8192];
                var text = new System.Text.StringBuilder();
                int read;
                while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (text.Length + read > 8 * 1024 * 1024) return null;
                    text.Append(buffer, 0, read);
                }
                return text.ToString();
            }
            catch { return null; }
        }

        private static IEnumerable<GameEntry> ScanEpic(Action incomplete)
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
            var legacy = new List<GameEntry>();
            try
            {
                var status = MaintenancePaths.ClassifyLocalPath(dir);
                if (status != MaintenancePaths.PathStatus.Missing)
                {
                    if (status != MaintenancePaths.PathStatus.Ordinary || !Directory.Exists(dir)) incomplete();
                    else
                    {
                        int count = 0;
                        foreach (var file in Directory.EnumerateFiles(dir, "*.item"))
                        {
                            if (++count > 10000) { incomplete(); break; }
                            var json = ReadBoundedEpicFile(file);
                            if (json == null) { incomplete(); continue; }
                            if (ParseEpicManifest(json, incomplete) is GameEntry game)
                            {
                                if (IsLocalDrivePath(game.InstallDir) && MaintenancePaths.IsOrdinaryLocalPath(game.InstallDir) && Directory.Exists(game.InstallDir)) legacy.Add(game);
                                else incomplete();
                            }
                        }
                    }
                }
            }
            catch { incomplete(); /* retain already parsed rows */ }
            string? preview = null;
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Epic Games\EpicGamesLauncher");
                if (key?.GetValue("AppDataPath") is string root &&
                    Path.IsPathFullyQualified(root) && MaintenancePaths.IsOrdinaryLocalPath(root))
                {
                    var candidate = Path.Combine(root, "installations.jsonl");
                    preview = ReadBoundedEpicFile(candidate);
                    if (preview == null && MaintenancePaths.ClassifyLocalPath(candidate) != MaintenancePaths.PathStatus.Missing) incomplete();
                }
            }
            catch { incomplete(); }
            var previewPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "com.epicgames.eglv2", "installations.jsonl");
            if (preview == null)
            {
                preview = ReadBoundedEpicFile(previewPath);
                if (preview == null && MaintenancePaths.ClassifyLocalPath(previewPath) != MaintenancePaths.PathStatus.Missing) incomplete();
            }
            return MergeEpicInstallations(legacy, preview == null ? Array.Empty<EpicPreviewRow>() :
                ParseEpicPreview(preview, incomplete), path => MaintenancePaths.IsOrdinaryLocalPath(path) && Directory.Exists(path), incomplete);
        }

        // ── EA app ──────────────────────────────────────────────────────────────────────────
        // Conservative, read-only installed-game inventory from explicit EA game
        // registry records. This is not an account library or entitlement catalog.
        // Entries without a valid local install directory are not counted.
        internal static GameEntry? ParseEaGameRegistry(string id, string? installDir, string? displayName, string? version,
            Func<string, bool> directoryExists)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length > 256 || id.Any(char.IsControl) ||
                string.IsNullOrWhiteSpace(installDir) || installDir.Length > 1024) return null;
            try
            {
                if (!IsLocalDrivePath(installDir)) return null;
                var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installDir));
                if (string.Equals(path, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(path)!),
                    StringComparison.OrdinalIgnoreCase) || !directoryExists(path)) return null;
                var name = MetadataText(displayName) ?? MetadataText(id);
                if (name == null) return null;
                return new GameEntry("EA", id, name, path, 0, null, false, null, null, null)
                { Metadata = new("EA Games Registry", Version: MetadataText(version)) };
            }
            catch { return null; }
        }

        private static IEnumerable<GameEntry> ScanEa(Action incomplete)
        {
            // HKLM EA Games is installed-game evidence, not proof of purchase.
            // Collect first, then return: C# iterators cannot yield in try/catch.
            var entries = new List<GameEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                    using var games = baseKey.OpenSubKey(@"SOFTWARE\EA Games");
                    if (games == null) continue;
                    var ids = games.GetSubKeyNames();
                    if (ids.Length > 10000) incomplete();
                    foreach (var id in ids.Take(10000))
                    {
                        try
                        {
                            using var game = games.OpenSubKey(id);
                            var dir = game?.GetValue("Install Dir") as string ??
                                      game?.GetValue("InstallDir") as string;
                            var name = game?.GetValue("DisplayName") as string ??
                                       game?.GetValue("Display Name") as string;
                            var version = game?.GetValue("DisplayVersion") as string;
                            var entry = ParseEaGameRegistry(id, dir, name, version,
                                p => MaintenancePaths.IsOrdinaryLocalPath(p) && Directory.Exists(p));
                            if (entry != null && seen.Add(entry.Id + "\0" + entry.InstallDir))
                                entries.Add(entry);
                            else if (entry == null && !string.IsNullOrWhiteSpace(dir) &&
                                MaintenancePaths.ClassifyLocalPath(dir) is MaintenancePaths.PathStatus.Unavailable or MaintenancePaths.PathStatus.Excluded)
                                incomplete();
                        }
                        catch { incomplete(); /* Invalid per-game record does not hide other games. */ }
                    }
                }
                catch { incomplete(); /* Registry unavailable: preserve other provider results. */ }
            }
            return entries;
        }

        // ── GOG / Ubisoft / Xbox ─────────────────────────────────────────────────────────────

        // Registry values are evidence, not commands. Only admit an existing local
        // game directory; GOG executable must be an ordinary .exe below that root.
        internal static GameEntry? ParseRegistryGame(string provider, string id, string? installDir,
            string? name, string? exe, string? version, Func<string, bool> directoryExists,
            Func<string, bool> ordinaryFile)
        {
            if (provider is not ("GOG" or "Ubisoft") || string.IsNullOrWhiteSpace(id) ||
                id.Length > 256 || id.Any(char.IsControl) ||
                string.IsNullOrWhiteSpace(installDir) || installDir.Length > 1024) return null;
            try
            {
                if (!IsLocalDrivePath(installDir))
                    return null;
                var dir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installDir));
                if (string.Equals(dir, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(dir)!),
                    StringComparison.OrdinalIgnoreCase) || !directoryExists(dir)) return null;
                var title = MetadataText(name) ?? MetadataText(Path.GetFileName(dir));
                if (title == null) return null;
                string? launch = null;
                if (provider == "Ubisoft")
                {
                    if (uint.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var gameId) && gameId > 0)
                        launch = $"uplay://launch/{gameId}/0";
                }
                else if (!string.IsNullOrWhiteSpace(exe) && exe.Length <= 1024 &&
                    !exe.Any(char.IsControl) && !exe.Contains('"'))
                {
                    try
                    {
                        if (Path.IsPathRooted(exe) && !Path.IsPathFullyQualified(exe))
                            throw new InvalidDataException("Ambiguous executable path.");
                        var full = Path.GetFullPath(Path.IsPathFullyQualified(exe) ? exe : Path.Combine(dir, exe));
                        if (System.Text.RegularExpressions.Regex.IsMatch(full, @"^[A-Za-z]:[\\/]") &&
                            !full[2..].Contains(':') && MaintenancePaths.IsWithin(dir, full) &&
                            string.Equals(Path.GetExtension(full), ".exe", StringComparison.OrdinalIgnoreCase) &&
                            ordinaryFile(full))
                            launch = full;
                    }
                    catch { /* Still display installed game; omit ambiguous launch. */ }
                }
                return new GameEntry(provider, id, title, dir, 0, null, false, launch, null, null)
                { Metadata = new(provider + " Registry", Version: MetadataText(version)) };
            }
            catch { return null; }
        }

        private static IEnumerable<GameEntry> ScanRegistryProvider(string provider, string registryPath, Action incomplete)
        {
            var result = new List<GameEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                    using var games = root.OpenSubKey(registryPath);
                    if (games == null) continue;
                    var ids = games.GetSubKeyNames();
                    if (ids.Length > 10000) incomplete();
                    foreach (var id in ids.Take(10000))
                    {
                        try
                        {
                            using var k = games.OpenSubKey(id);
                            var game = ParseRegistryGame(provider, id,
                                k?.GetValue(provider == "GOG" ? "path" : "InstallDir") as string,
                                k?.GetValue("gameName") as string, k?.GetValue("exe") as string,
                                k?.GetValue("version") as string,
                                p => MaintenancePaths.IsOrdinaryLocalPath(p) && Directory.Exists(p),
                                p => MaintenancePaths.IsOrdinaryLocalPath(p) && File.Exists(p));
                            if (game != null && seen.Add(game.Id + "\0" + game.InstallDir)) result.Add(game);
                        }
                        catch { incomplete(); }
                    }
                }
                catch { incomplete(); }
            }
            return result;
        }

        private static IEnumerable<GameEntry> ScanGog(Action incomplete) =>
            ScanRegistryProvider("GOG", @"SOFTWARE\GOG.com\Games", incomplete);

        private static IEnumerable<GameEntry> ScanUbisoft(Action incomplete) =>
            ScanRegistryProvider("Ubisoft", @"SOFTWARE\Ubisoft\Launcher\Installs", incomplete);

        // The Xbox app records a custom library folder in "<drive>\.GamingRoot":
        // "RGBX", a 32-bit count, then a null-terminated UTF-16 path relative to the drive.
        internal static string? ParseGamingRoot(byte[] data)
        {
            if (data.Length < 10 || data.Length > 4096 || data[0] != 'R' || data[1] != 'G' || data[2] != 'B' || data[3] != 'X') return null;
            var text = System.Text.Encoding.Unicode.GetString(data, 8, (data.Length - 8) & ~1);
            var end = text.IndexOf('\0');
            var relative = (end < 0 ? text : text[..end]).Replace('/', '\\').Trim('\\');
            if (relative.Length == 0 || relative.Contains(':') || relative.Split('\\').Any(part => part is ".." or "." or "") ||
                relative.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            return relative;
        }

        private static string? XboxLibraryRoot(string drive, Action incomplete)
        {
            try
            {
                var marker = Path.Combine(drive, ".GamingRoot");
                var status = MaintenancePaths.ClassifyLocalPath(marker);
                if (status == MaintenancePaths.PathStatus.Missing) return Path.Combine(drive, "XboxGames");
                if (status != MaintenancePaths.PathStatus.Ordinary) { incomplete(); return null; }
                using var input = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (input.Length is < 10 or > 4096) { incomplete(); return null; }
                var bytes = new byte[checked((int)input.Length)];
                input.ReadExactly(bytes);
                var relative = ParseGamingRoot(bytes);
                if (relative == null) { incomplete(); return null; }
                var root = Path.GetFullPath(Path.Combine(drive, relative));
                if (!MaintenancePaths.IsWithin(drive, root)) { incomplete(); return null; }
                return root;
            }
            catch { incomplete(); return null; }
        }

        // The title the game itself declares in Content\MicrosoftGame.config. A resource
        // reference cannot be read from this file, so the folder name stays in that case.
        internal static string? ParseMicrosoftGameConfig(Stream stream) => ReadXboxConfigTitle(stream, out _);

        private static string? ReadXboxConfigTitle(Stream stream, out bool valid)
        {
            valid = false;
            try
            {
                var settings = new System.Xml.XmlReaderSettings
                { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxGameConfigBytes };
                using var reader = System.Xml.XmlReader.Create(stream, settings);
                var root = System.Xml.Linq.XDocument.Load(reader).Root;
                if (root?.Name.LocalName != "Game") return null;
                valid = true;
                var title = root.Elements().FirstOrDefault(e => e.Name.LocalName == "ShellVisuals")?.Attribute("DefaultDisplayName")?.Value.Trim();
                return string.IsNullOrEmpty(title) || title.Length > 200 || title.Any(char.IsControl) ||
                    title.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) ? null : title;
            }
            catch (System.Xml.XmlException) { return null; }
        }

        private const int MaxGameConfigBytes = 262144;

        internal static string XboxTitle(string folder)
        {
            try
            {
                var config = Path.Combine(folder, "Content", "MicrosoftGame.config");
                if (File.Exists(config) && new FileInfo(config).Length <= MaxGameConfigBytes)
                {
                    using var stream = File.OpenRead(config);
                    if (ParseMicrosoftGameConfig(stream) is { } title) return title;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return Path.GetFileName(folder);
        }

        // Game Pass: κάθε υποφάκελος του X:\XboxGames\<Παιχνίδι> (η προεπιλεγμένη τοποθεσία εγκατάστασης).
        private static IEnumerable<GameEntry> ScanXbox(Action incomplete)
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.Fixed) continue;
                if (!drive.IsReady) { incomplete(); continue; }
                var root = XboxLibraryRoot(drive.Name, incomplete);
                if (root == null) continue;
                var status = MaintenancePaths.ClassifyLocalPath(root);
                if (status == MaintenancePaths.PathStatus.Missing) continue;
                if (status != MaintenancePaths.PathStatus.Ordinary || !Directory.Exists(root))
                { incomplete(); continue; }
                string[] dirs;
                try { dirs = Directory.EnumerateDirectories(root).Take(MaxProviderEntries + 1).ToArray(); }
                catch { incomplete(); continue; }
                if (dirs.Length > MaxProviderEntries) incomplete();
                foreach (var d in dirs.Take(MaxProviderEntries))
                {
                    var name = Path.GetFileName(d);
                    if (name.Equals("GameSave", StringComparison.OrdinalIgnoreCase) || name.StartsWith("$", StringComparison.Ordinal)) continue;
                    if (!MaintenancePaths.IsWithin(root, d) || !MaintenancePaths.IsOrdinaryLocalPath(d))
                    { incomplete(); continue; }
                    // Folder names alone are not game evidence. Require a real, ordinary config.
                    var config = Path.Combine(d, "Content", "MicrosoftGame.config");
                    var configStatus = MaintenancePaths.ClassifyLocalPath(config);
                    if (configStatus != MaintenancePaths.PathStatus.Ordinary)
                    { incomplete(); continue; }
                    string? title = null;
                    try
                    {
                        using var stream = new FileStream(config, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        if (stream.Length is > 0 and <= MaxGameConfigBytes)
                            title = ReadXboxConfigTitle(stream, out var valid) is string value ? value : valid ? name : null;
                    }
                    catch { incomplete(); }
                    if (title == null) { incomplete(); continue; }
                    yield return new GameEntry("Xbox", name, title, d, 0, null, false, null, null, null)
                    { Metadata = new("XboxGames / MicrosoftGame.config") };
                }
            }
        }

        // ── Σύνολο ──────────────────────────────────────────────────────────────────────────

        internal sealed record LibraryScan(IReadOnlyList<GameEntry> Games, IReadOnlyList<string> IncompleteProviders)
        {
            internal bool Complete => IncompleteProviders.Count == 0;
        }

        internal sealed record ProviderEvidence(string Provider, int? Records, bool Partial);
        internal static IReadOnlyList<ProviderEvidence> ProviderCounts(LibraryScan? snapshot)
        {
            // Production snapshots always attempt these six providers.
            // Incomplete counts are observed lower bounds, never exact totals.
            return new[] { "Steam", "Epic", "GOG", "EA", "Ubisoft", "Xbox" }
                .Select(provider => new ProviderEvidence(provider,
                    snapshot?.Games.Count(game => game.Launcher == provider),
                    snapshot?.IncompleteProviders.Contains(provider, StringComparer.Ordinal) == true)).ToArray();
        }

        private static readonly object ScanGate = new();
        private static Task<LibraryScan>? _activeDetailedScan;
        private static Task<IReadOnlyList<GameEntry>>? _activeScan;

        private static Task<LibraryScan> EnsureScanLocked()
        {
            if (_activeDetailedScan is { IsCompleted: false }) return _activeDetailedScan;
            var scan = _activeDetailedScan = Task.Run(() => CollectProviders(new (string, Func<Action, IEnumerable<GameEntry>>)[] {
                ("Steam", ScanSteam), ("Epic", ScanEpic), ("GOG", ScanGog), ("EA", ScanEa),
                ("Ubisoft", ScanUbisoft), ("Xbox", ScanXbox)
            }));
            _activeScan = GamesOnly(scan);
            return scan;
        }

        private static async Task<IReadOnlyList<GameEntry>> GamesOnly(Task<LibraryScan> scan) =>
            (await scan.ConfigureAwait(false)).Games;

        public static Task<IReadOnlyList<GameEntry>> ScanAllAsync()
        {
            lock (ScanGate) { EnsureScanLocked(); return _activeScan!; }
        }

        internal static Task<LibraryScan> ScanDetailedAsync()
        {
            lock (ScanGate) return EnsureScanLocked();
        }

        internal static LibraryScan CollectProviders(IEnumerable<(string Name, Func<Action, IEnumerable<GameEntry>> Read)> providers)
        {
            var all = new List<GameEntry>();
            var incomplete = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (name, read) in providers)
            {
                try
                {
                    int examined = 0;
                    var seen = new HashSet<(string Id, string Path)>();
                    foreach (var game in read(() => incomplete.Add(name)))
                    {
                        if (++examined > MaxProviderEntries) { incomplete.Add(name); break; }
                        if (game.Launcher != name || FavoriteKey(game) == null)
                        { incomplete.Add(name); continue; }
                        string path = game.InstallDir;
                        if (IsLocalDrivePath(path))
                            path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)).ToUpperInvariant();
                        if (seen.Add((game.Id, path))) all.Add(game);
                    }
                }
                catch { incomplete.Add(name); }
            }
            return new(all.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToArray(),
                incomplete.OrderBy(name => name, StringComparer.Ordinal).ToArray());
        }

        internal sealed record GameInventory(long Files, long Bytes, bool Complete);
        // Explicit read-only measurement, bounded by entries, time and cancellation.
        // Partial measurements are lower bounds and must never be shown as exact totals.
        internal static GameInventory MeasureGameInventory(GameEntry game, System.Threading.CancellationToken ct,
            int entryLimit = 200000)
        {
            long files = 0, bytes = 0;
            bool complete = true;
            int visited = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                ct.ThrowIfCancellationRequested();
                if (FavoriteKey(game) == null || string.IsNullOrWhiteSpace(game.InstallDir) ||
                    !Path.IsPathFullyQualified(game.InstallDir)) return new(0, 0, false);
                var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(game.InstallDir));
                if (string.Equals(root, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(root)!),
                    StringComparison.OrdinalIgnoreCase) || !Directory.Exists(root) ||
                    !MaintenancePaths.IsOrdinaryLocalPath(root)) return new(0, 0, false);
                var pending = new Stack<string>();
                pending.Push(root);
                while (pending.Count > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    if (clock.Elapsed.TotalSeconds >= 15) return new(files, bytes, false);
                    var dir = pending.Pop();
                    if (!MaintenancePaths.IsOrdinaryLocalPath(dir)) { complete = false; continue; }
                    try
                    {
                        foreach (var item in Directory.EnumerateFileSystemEntries(dir))
                        {
                            ct.ThrowIfCancellationRequested();
                            if (++visited > entryLimit || clock.Elapsed.TotalSeconds >= 15) return new(files, bytes, false);
                            try
                            {
                                if (!MaintenancePaths.IsWithin(root, item)) { complete = false; continue; }
                                var attributes = File.GetAttributes(item);
                                if ((attributes & FileAttributes.ReparsePoint) != 0) { complete = false; continue; }
                                if ((attributes & FileAttributes.Directory) != 0) { pending.Push(item); continue; }
                                if (!MaintenancePaths.IsOrdinaryLocalPath(item)) { complete = false; continue; }
                                var length = new FileInfo(item).Length;
                                bytes = checked(bytes + length);
                                files++;
                            }
                            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OverflowException)
                            { complete = false; }
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    { complete = false; }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            { complete = false; }
            return new(files, bytes, complete);
        }

        // Μέγεθος φακέλου για launchers που δεν το δίνουν στο manifest (GOG/Ubisoft/Xbox) - υπολογίζεται ΜΟΝΟ όταν
        // το ζητήσει ο χρήστης (μπορεί να είναι αργό σε μεγάλα παιχνίδια).
        public static long FolderSize(string dir, System.Threading.CancellationToken ct = default)
        {
            long sum = 0;
            if (!Directory.Exists(dir)) return 0;
            var stack = new Stack<string>();
            stack.Push(dir);
            while (stack.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var d = stack.Pop();
                try { foreach (var f in Directory.EnumerateFiles(d)) { try { sum += new FileInfo(f).Length; } catch { } } } catch { }
                try
                {
                    foreach (var sub in Directory.EnumerateDirectories(d))
                    {
                        try { if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                        stack.Push(sub);
                    }
                }
                catch { }
            }
            return sum;
        }
    }
}
