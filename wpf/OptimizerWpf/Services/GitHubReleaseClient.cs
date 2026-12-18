using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    public sealed record ReleaseAsset(string Name, string Url, long Size, string? Sha256);

    public sealed record ReleaseData(string Tag, ReleaseVersion Version, string PageUrl, string Notes, IReadOnlyList<ReleaseAsset> Assets, string Json);

    public enum ReleaseFetchStatus { Ok, NotModified, NoStableRelease, Failed }

    public sealed record ReleaseFetchResult(ReleaseFetchStatus Status, ReleaseData? Release, string? ETag);

    // Ελάχιστος πελάτης για GET https://api.github.com/repos/<owner>/<repo>/releases/latest - χωρίς token, με ETag/If-None-Match (το 304
    // δεν μετράει στο όριο του API), timeout, αγνόηση draft/pre-release, και ΜΟΝΟ links που ανήκουν στο συγκεκριμένο repo.
    // Η μόνη αποστολή δεδομένων είναι αυτό το GET (καμία τηλεμετρία).
    public static class GitHubReleaseClient
    {
        public static string ApiUrl(string owner, string repo) => $"https://api.github.com/repos/{owner}/{repo}/releases/latest";

        public static string DownloadPrefix(string owner, string repo) => $"https://github.com/{owner}/{repo}/releases/download/";

        public static bool IsRepoDownloadUrl(string? url, string owner, string repo) =>
            Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.Host == "github.com"
            && string.IsNullOrEmpty(u.UserInfo) && u.IsDefaultPort && OwnerAliases(owner).Any(o => url!.StartsWith(DownloadPrefix(o, repo), StringComparison.Ordinal));

        // Bind the official repository, exact tag and filename, not just a URL prefix.
        internal static bool IsExactAssetUrl(string? url, string owner, string repo, string tag, string name)
        {
            if (!IsRepoDownloadUrl(url, owner, repo) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
                !SuiteInstallerService.IsPlainFileName(name)) return false;
            return OwnerAliases(owner).Any(o => string.Equals(uri.AbsolutePath,
                $"/{o}/{repo}/releases/download/{Uri.EscapeDataString(tag)}/{Uri.EscapeDataString(name)}",
                StringComparison.Ordinal));
        }

        internal static string ExactReleasePage(string owner, string repo, string tag, string? supplied)
        {
            var suffix = $"/{repo}/releases/tag/{Uri.EscapeDataString(tag)}";
            var fallback = $"https://github.com/{owner}{suffix}";
            return OwnerAliases(owner).Any(o => string.Equals(supplied, $"https://github.com/{o}{suffix}", StringComparison.Ordinal))
                ? supplied! : fallback;
        }

        // Μετονομασία λογαριασμού: ο γνωστός owner ισχύει και με το παλιό και με το νέο όνομα.
        private static string[] OwnerAliases(string owner) => SuiteCatalogService.IsKnownOwner(owner) ? new[] { SuiteCatalogService.Owner, SuiteCatalogService.LegacyOwner } : new[] { owner };

        // Καθαρή συνάρτηση (δοκιμάζεται χωρίς δίκτυο).
        public static ReleaseData? Parse(string json, string owner, string repo)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !UniqueFields(root)) return null;
                if (!root.TryGetProperty("tag_name", out var tagEl) || tagEl.ValueKind != JsonValueKind.String) return null;
                var tag = tagEl.GetString()!;
                if (!ReleaseVersion.TryParse(tag, out var version) || version.IsPrerelease) return null;
                if (root.TryGetProperty("draft", out var d) && d.ValueKind != JsonValueKind.False) return null;
                if (root.TryGetProperty("prerelease", out var p) && p.ValueKind != JsonValueKind.False) return null;
                var notes = root.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? "" : "";
                var page = root.TryGetProperty("html_url", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() : null;
                page = ExactReleasePage(owner, repo, tag, page);
                var assets = new List<ReleaseAsset>();
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (root.TryGetProperty("assets", out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var a in arr.EnumerateArray())
                    {
                        // Non-object rows carry no asset identity. Skip them as
                        // before; ambiguous object fields remain fail-closed.
                        if (a.ValueKind != JsonValueKind.Object) continue;
                        if (!UniqueFields(a)) return null;
                        var name = a.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
                        var url = a.TryGetProperty("browser_download_url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null;
                        if (!IsExactAssetUrl(url, owner, repo, tag, name)) continue;
                        if (!names.Add(name)) return null;
                        var size = a.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number &&
                            s.TryGetInt64(out var sz) && sz >= 0 ? sz : 0;
                        var digest = SelfUpdateService.ParseDigest(a.TryGetProperty("digest", out var dg) && dg.ValueKind == JsonValueKind.String ? dg.GetString() : null);
                        assets.Add(new ReleaseAsset(name, url!, size, digest));
                    }
                }
                return new ReleaseData(tag, version, page!, notes, assets, json);
            }
            catch (JsonException) { return null; }
        }

        private static bool UniqueFields(JsonElement element)
        {
            var fields = new HashSet<string>(StringComparer.Ordinal);
            return element.EnumerateObject().All(property => fields.Add(property.Name));
        }

        public static async Task<ReleaseFetchResult> GetLatestAsync(string owner, string repo, string? etag = null,
            HttpMessageHandler? handler = null, TimeSpan? timeout = null, CancellationToken ct = default)
        {
            // Never send a wildcard or malformed cache validator.
            etag = System.Net.Http.Headers.EntityTagHeaderValue.TryParse(etag, out var requestedTag) && requestedTag.Tag != "*"
                ? requestedTag.ToString() : null;
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(timeout ?? TimeSpan.FromSeconds(8));
                using var http = SuiteCatalogService.CreateDownloadClient(handler);
                http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                using var resp = await SuiteCatalogService.GetTrustedResponseAsync(http, ApiUrl(owner, repo), false, deadline.Token, etag);
                if (resp.StatusCode == HttpStatusCode.NotModified)
                {
                    // A 304 is evidence only for a valid conditional request.
                    if (!System.Net.Http.Headers.EntityTagHeaderValue.TryParse(etag, out var conditional) || conditional.Tag == "*")
                        return new ReleaseFetchResult(ReleaseFetchStatus.Failed, null, null);
                    return new ReleaseFetchResult(ReleaseFetchStatus.NotModified, null, etag);
                }
                if (resp.StatusCode == HttpStatusCode.NotFound) return new ReleaseFetchResult(ReleaseFetchStatus.NoStableRelease, null, null);
                if (!resp.IsSuccessStatusCode) return new ReleaseFetchResult(ReleaseFetchStatus.Failed, null, etag);
                var json = await SuiteCatalogService.ReadBoundedTextAsync(resp, 2 * 1024 * 1024, deadline.Token);
                if (json == null) return new ReleaseFetchResult(ReleaseFetchStatus.Failed, null, etag);
                var data = Parse(json, owner, repo);
                var newTag = resp.Headers.ETag?.ToString();
                // An invalid 200 response is not proof that no stable release
                // exists. Never adopt its validator or replace known-good state.
                return data == null ? new ReleaseFetchResult(ReleaseFetchStatus.Failed, null, etag) : new ReleaseFetchResult(ReleaseFetchStatus.Ok, data, newTag);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or InvalidOperationException or System.IO.IOException or UriFormatException)
            {
                return new ReleaseFetchResult(ReleaseFetchStatus.Failed, null, etag);
            }
        }
    }
}
