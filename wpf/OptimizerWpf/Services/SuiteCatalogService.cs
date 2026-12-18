using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    public sealed record SuiteApp(
        string Id, string Name, string Repo, string InstallerAssetPattern, string? ChecksumAsset, string UninstallDisplayName,
        IReadOnlyList<string> Paths, IReadOnlyDictionary<string, string> Tagline, IReadOnlyDictionary<string, IReadOnlyList<string>> Capabilities)
    {
        public string RepoUrl => $"https://github.com/{SuiteCatalogService.Owner}/{Repo}";
        public string ReleasesUrl => RepoUrl + "/releases";

        public string TaglineFor(string lang) => Tagline.TryGetValue(lang, out var t) ? t : Tagline.TryGetValue("en", out var e) ? e : "";

        public IReadOnlyList<string> CapabilitiesFor(string lang) =>
            Capabilities.TryGetValue(lang, out var c) && c.Count > 0 ? c : Capabilities.TryGetValue("en", out var e) ? e : Array.Empty<string>();
    }

    public sealed record SuiteCatalog(int Schema, string Updated, IReadOnlyList<SuiteApp> Apps);

    // Κατάλογος της σουίτας εφαρμογών (suite/apps.json στο repo Opsis). Κάθε εφαρμογή κρατά ένα ενσωματωμένο αντίγραφο ως fallback,
    // κατεβάζει το ζωντανό αρχείο το πολύ μία φορά το 24ωρο (timeout 5 s, σιωπηλή αποτυχία), το επικυρώνει αυστηρά και κρατά cache στον
    // φάκελο δεδομένων. Επικύρωση: μόνο https, μόνο github.com / raw.githubusercontent.com / api.github.com, μέγιστο μέγεθος 256 KB,
    // άγνωστα πεδία αγνοούνται, ο owner πρέπει να είναι ο γνωστός λογαριασμός (ώστε ένας αλλοιωμένος κατάλογος να μην οδηγεί σε ξένο repo).
    public static class SuiteCatalogService
    {
        public const string Owner = "gs-applabs";
        // Το παλιό όνομα λογαριασμού (πριν τη μετονομασία, 6.9.11): οι έλεγχοι trusted-URL δέχονται ΚΑΙ τα δύο (παλιές εκδόσεις/ανακατευθύνσεις GitHub).
        public const string LegacyOwner = "giorstergiopoulos-design";
        public static bool IsKnownOwner(string? o) => string.Equals(o, Owner, StringComparison.Ordinal) || string.Equals(o, LegacyOwner, StringComparison.Ordinal);
        public const string CatalogUrl = "https://raw.githubusercontent.com/gs-applabs/Opsis/main/suite/apps.json";
        public const int MaxBytes = 256 * 1024;
        public const int MaxApps = 24;
        public static readonly string[] AllowedHosts = { "github.com", "raw.githubusercontent.com", "api.github.com" };
        // τα GitHub release assets ανακατευθύνονται εδώ (ο έλεγχος SHA-256 ισχύει ούτως ή άλλως)
        private static readonly string[] RedirectHosts = { "objects.githubusercontent.com", "release-assets.githubusercontent.com" };

        private static readonly Regex IdRegex = new(@"\A[a-z0-9][a-z0-9_-]{0,31}\z", RegexOptions.Compiled);
        private static readonly Regex RepoRegex = new(@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,99}\z", RegexOptions.Compiled);
        private static readonly Regex AssetNameRegex = new(@"\A[A-Za-z0-9][A-Za-z0-9._ -]{0,119}\z", RegexOptions.Compiled);
        private static readonly object CacheGate = new();

        public static bool IsAllowedUrl(string? url, bool allowRedirectHosts = false)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return false;
            if (u.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(u.UserInfo) || !u.IsDefaultPort) return false;
            var host = u.Host.ToLowerInvariant();
            return AllowedHosts.Contains(host) || (allowRedirectHosts && RedirectHosts.Contains(host));
        }

        // Καθαρή συνάρτηση (δοκιμάζεται χωρίς δίκτυο). Επιστρέφει null + λόγο όταν το JSON δεν είναι αποδεκτό· εφαρμογές με
        // κακά πεδία παραλείπονται μία-μία (ένα κακό στοιχείο δεν ακυρώνει όλο τον κατάλογο), αλλά αν δεν μείνει καμία → απόρριψη.
        public static SuiteCatalog? Parse(string? json, out string? error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(json)) { error = "empty"; return null; }
            if (Encoding.UTF8.GetByteCount(json) > MaxBytes) { error = "too-large"; return null; }
            try
            {
                using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16, AllowTrailingCommas = true });
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) { error = "not-object"; return null; }
                if (!UniqueFields(root)) { error = "duplicate-field"; return null; }
                if (!root.TryGetProperty("schema", out var sch) || sch.ValueKind != JsonValueKind.Number || !sch.TryGetInt32(out var schema) || schema != 1)
                { error = "schema"; return null; }
                var owner = Str(root, "owner");
                if (root.TryGetProperty("owner", out _) && !IsKnownOwner(owner)) { error = "owner"; return null; }
                var updated = Str(root, "updated");
                if (root.TryGetProperty("updated", out _) &&
                    !DateOnly.TryParseExact(updated, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out _))
                { error = "updated"; return null; }
                if (!root.TryGetProperty("apps", out var apps) || apps.ValueKind != JsonValueKind.Array) { error = "apps"; return null; }
                var list = new List<SuiteApp>();
                var ids = new HashSet<string>();
                foreach (var a in apps.EnumerateArray())
                {
                    if (list.Count >= MaxApps) break;
                    var app = ParseApp(a);
                    if (app == null) continue;
                    if (!ids.Add(app.Id)) { error = "duplicate-app"; return null; }
                    list.Add(app);
                }
                if (list.Count == 0) { error = "no-valid-apps"; return null; }
                return new SuiteCatalog(schema, updated ?? "", list);
            }
            catch (JsonException) { error = "malformed"; return null; }
        }

        private static bool UniqueFields(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Array) return e.EnumerateArray().All(UniqueFields);
            if (e.ValueKind != JsonValueKind.Object) return true;
            var fields = new HashSet<string>(StringComparer.Ordinal);
            return e.EnumerateObject().All(p => fields.Add(p.Name) && UniqueFields(p.Value));
        }

        private static string? Str(JsonElement e, string name) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static SuiteApp? ParseApp(JsonElement a)
        {
            if (a.ValueKind != JsonValueKind.Object) return null;
            var id = Str(a, "id"); var name = Str(a, "name"); var repo = Str(a, "repo");
            var pattern = Str(a, "installerAsset"); var display = Str(a, "uninstallDisplayName");
            if (id == null || !IdRegex.IsMatch(id)) return null;
            if (string.IsNullOrWhiteSpace(name) || name.Length > 60) return null;
            if (repo == null || !RepoRegex.IsMatch(repo) || repo is "." or "..") return null;
            if (pattern == null || pattern.Length > 120) return null;
            try { _ = new Regex(pattern, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(50)); } catch (ArgumentException) { return null; }
            var checksum = Str(a, "checksumAsset");
            if (checksum != null && (!AssetNameRegex.IsMatch(checksum) || !SuiteInstallerService.IsPlainFileName(checksum))) return null;
            var paths = new List<string>();
            if (a.TryGetProperty("paths", out var pa) && pa.ValueKind == JsonValueKind.Array)
                foreach (var p in pa.EnumerateArray())
                    if (p.ValueKind == JsonValueKind.String && p.GetString() is { Length: > 0 and <= 260 } s && !s.Contains("..")) paths.Add(s);
            return new SuiteApp(id, name.Trim(), repo, pattern, checksum, (display ?? name).Trim(), paths,
                LocalizedString(a, "tagline"), LocalizedList(a, "capabilities"));
        }

        private static Dictionary<string, string> LocalizedString(JsonElement a, string prop)
        {
            var d = new Dictionary<string, string>();
            if (a.TryGetProperty(prop, out var t) && t.ValueKind == JsonValueKind.Object)
                foreach (var kv in t.EnumerateObject())
                    if (kv.Value.ValueKind == JsonValueKind.String && kv.Name.Length <= 8 && kv.Value.GetString() is { Length: > 0 and <= 200 } s) d[kv.Name] = s;
            return d;
        }

        private static Dictionary<string, IReadOnlyList<string>> LocalizedList(JsonElement a, string prop)
        {
            var d = new Dictionary<string, IReadOnlyList<string>>();
            if (a.TryGetProperty(prop, out var t) && t.ValueKind == JsonValueKind.Object)
                foreach (var kv in t.EnumerateObject())
                {
                    if (kv.Value.ValueKind != JsonValueKind.Array || kv.Name.Length > 8) continue;
                    var items = kv.Value.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!)
                        .Where(s => s.Length is > 0 and <= 240).Take(8).ToList();
                    if (items.Count > 0) d[kv.Name] = items;
                }
            return d;
        }

        public static SuiteCatalog LoadEmbedded()
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("suite-apps.json")
                ?? throw new InvalidOperationException("suite-apps.json resource missing");
            using var r = new StreamReader(s, Encoding.UTF8);
            return Parse(r.ReadToEnd(), out var err) ?? throw new InvalidOperationException("embedded catalogue invalid: " + err);
        }

        private static string CachePath(string dir) => Path.Combine(dir, "suite-apps.cache.json");

        private static SuiteCatalog? ReadCache(string path)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (stream.Length > MaxBytes) return null;
                using var reader = new BinaryReader(stream);
                var bytes = reader.ReadBytes(MaxBytes + 1);
                if (bytes.Length > MaxBytes) return null;
                int offset = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
                return Parse(new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset), out _);
            }
            catch { return null; }
        }

        // Επιστρέφει τον πιο πρόσφατο έγκυρο κατάλογο (ενσωματωμένος / cache / ζωντανός, με βάση το πεδίο "updated"· σε ισοπαλία κερδίζει ο
        // ενσωματωμένος που έχει ελεγχθεί κατά το build). `fetched` = true αν έγινε πραγματική λήψη τώρα.
        public static async Task<(SuiteCatalog Catalog, bool Live, string Source)> LoadAsync(
            string? cacheDir = null, HttpMessageHandler? handler = null, DateTime? now = null, TimeSpan? timeout = null, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            cacheDir ??= OncePerVersionStore.AppDataDir();
            var clock = now ?? DateTime.UtcNow;
            var best = LoadEmbedded();
            var source = "embedded";

            var cachePath = CachePath(cacheDir);
            var cached = ReadCache(cachePath);
            if (cached != null && string.CompareOrdinal(cached.Updated, best.Updated) > 0) { best = cached; source = "cache"; }

            var fresh = false;
            try
            {
                var age = clock - File.GetLastWriteTimeUtc(cachePath);
                fresh = cached != null && age >= TimeSpan.Zero && age < TimeSpan.FromHours(24);
            }
            catch { }
            if (fresh) return (best, false, source);

            var json = await FetchAsync(CatalogUrl, handler, timeout ?? TimeSpan.FromSeconds(5), ct);
            ct.ThrowIfCancellationRequested();
            if (json != null)
            {
                var live = Parse(json, out _);
                if (live != null)
                {
                    // Keep the last known good catalogue if a stale server response arrives.
                    // Atomic replacement prevents a retired reader from seeing partial JSON.
                    lock (CacheGate)
                    {
                        // Re-read after the network wait; another request may
                        // have published a newer catalogue in the meantime.
                        var latestCache = ReadCache(cachePath);
                        if (latestCache != null && string.CompareOrdinal(latestCache.Updated, best.Updated) > 0)
                        { best = latestCache; source = "cache"; }
                        if (latestCache == null || string.CompareOrdinal(live.Updated, latestCache.Updated) > 0)
                        {
                            try { Directory.CreateDirectory(cacheDir); AppSettingsService.WriteIfChanged(cachePath, json, null); } catch { }
                        }
                        else if (live.Updated == latestCache.Updated &&
                            JsonSerializer.Serialize(live) == JsonSerializer.Serialize(latestCache))
                        {
                            // Refresh the age only for the same accepted catalogue.
                            // Do not admit divergent content under an unchanged date.
                            try { File.SetLastWriteTimeUtc(cachePath, clock); } catch { }
                        }
                    }
                    if (string.CompareOrdinal(live.Updated, best.Updated) > 0) { best = live; source = "live"; }
                    return (best, true, source);
                }
            }
            // αποτυχία λήψης: ξανά προσπάθεια όχι νωρίτερα από την επόμενη ημέρα δεν χρειάζεται - η επόμενη εκκίνηση του παραθύρου ξαναδοκιμάζει
            return (best, false, source);
        }

        // Μικρό αρχείο κειμένου (π.χ. .sha256 ενός release) από github.com - ίδιο όριο: ως 4 KB.
        public static Task<string?> FetchSmallTextAsync(string url, HttpMessageHandler? handler, CancellationToken ct = default) =>
            FetchTextAsync(url, handler, TimeSpan.FromSeconds(10), 4096, true, ct);

        public static Task<string?> FetchAsync(string url, HttpMessageHandler? handler, TimeSpan timeout, CancellationToken ct = default) =>
            FetchTextAsync(url, handler, timeout, MaxBytes, false, ct);

        internal static HttpClient CreateDownloadClient(HttpMessageHandler? handler)
        {
            // Validate every hop BEFORE issuing the request. Default automatic
            // redirects would connect to an untrusted host before inspection.
            var http = handler != null ? new HttpClient(handler, disposeHandler: false) :
                new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            http.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
            http.DefaultRequestHeaders.UserAgent.ParseAdd("GearWin-Suite/1.0");
            return http;
        }

        internal static async Task<HttpResponseMessage> GetTrustedResponseAsync(HttpClient http,
            string url, bool assetRedirects, CancellationToken ct, string? etag = null)
        {
            if (!IsAllowedUrl(url)) throw new InvalidOperationException("untrusted-url");
            var uri = new Uri(url);
            for (int hop = 0; hop <= 5; hop++)
            {
                ct.ThrowIfCancellationRequested();
                if (!IsAllowedUrl(uri.AbsoluteUri, assetRedirects))
                    throw new InvalidOperationException("untrusted-redirect");
                using var req = new HttpRequestMessage(HttpMethod.Get, uri);
                if (hop == 0 && !string.IsNullOrEmpty(etag)) req.Headers.TryAddWithoutValidation("If-None-Match", etag);
                var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                var responseUri = resp.RequestMessage?.RequestUri;
                if (responseUri != null && !IsAllowedUrl(responseUri.AbsoluteUri, assetRedirects))
                { resp.Dispose(); throw new InvalidOperationException("untrusted-redirect"); }
                // The conditional header is intentionally not forwarded across
                // redirects. A 304 from an unconditional hop cannot validate the
                // previous repository response.
                if (resp.StatusCode == System.Net.HttpStatusCode.NotModified &&
                    (hop != 0 || !req.Headers.Contains("If-None-Match") ||
                        (responseUri != null && responseUri != uri)))
                { resp.Dispose(); throw new InvalidOperationException("unsolicited-not-modified"); }
                if ((int)resp.StatusCode is not (301 or 302 or 303 or 307 or 308)) return resp;
                using (resp)
                {
                    if (hop == 5 || resp.Headers.Location == null)
                        throw new InvalidOperationException("redirect-limit");
                    uri = new Uri(uri, resp.Headers.Location);
                }
            }
            throw new InvalidOperationException("redirect-limit");
        }

        internal static async Task<string?> ReadBoundedTextAsync(HttpResponseMessage response, int maxBytes, CancellationToken ct)
        {
            if (response.Content.Headers.ContentLength is long length && (length < 0 || length > maxBytes)) return null;
            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var ms = new MemoryStream();
            var buffer = new byte[8192];
            while (true)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, maxBytes - (int)ms.Length + 1)), ct).ConfigureAwait(false);
                if (read == 0) break;
                if (read > maxBytes - ms.Length) return null;
                ms.Write(buffer, 0, read);
            }
            // Malformed byte sequences must not be silently normalized into
            // otherwise valid catalogue or release identities.
            try { return new UTF8Encoding(false, true).GetString(ms.ToArray()); }
            catch (DecoderFallbackException) { return null; }
        }

        private static async Task<string?> FetchTextAsync(string url, HttpMessageHandler? handler,
            TimeSpan timeout, int maxBytes, bool assetRedirects, CancellationToken ct)
        {
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(timeout);
                using var http = CreateDownloadClient(handler);
                using var resp = await GetTrustedResponseAsync(http, url, assetRedirects, deadline.Token).ConfigureAwait(false);
                return resp.IsSuccessStatusCode
                    ? await ReadBoundedTextAsync(resp, maxBytes, deadline.Token).ConfigureAwait(false) : null;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidOperationException or UriFormatException) { return null; }
        }
    }
}
