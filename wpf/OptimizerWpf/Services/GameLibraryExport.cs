using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace OptimizerWpf.Services;

// Portable read-only inventory. No executable targets, absolute installation
// paths, account identifiers, credentials or inferred store entitlements.
internal static class GameLibraryExport
{
    // Export only the snapshot owned by this view, never another view's static cache.
    internal static bool CanExport(GameLibraryService.LibraryScan? current,
        GameLibraryService.LibraryScan? requested, bool scanning, bool exporting) =>
        current != null && ReferenceEquals(current, requested) && !scanning && !exporting;

    internal static void Save(string destination, IReadOnlyList<GameEntry> games,
        IReadOnlyList<string> incompleteProviders, CancellationToken ct,
        IReadOnlyDictionary<string, GameOrganization>? organizations = null)
    {
        ct.ThrowIfCancellationRequested();
        if (games.Count > 20000 || incompleteProviders.Count > 32 ||
            !string.Equals(Path.GetExtension(destination), ".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid inventory scope or output.");
        if (organizations is { Count: > GameOrganizationService.Limit })
            throw new InvalidDataException("Too many organization entries.");
        var rows = new List<object>(games.Count);
        int omitted = 0;
        foreach (var g in games)
        {
            ct.ThrowIfCancellationRequested();
            if (GameLibraryService.FavoriteKey(g) == null || string.IsNullOrWhiteSpace(g.Name) || g.Name.Length > 512 ||
                g.Name.Any(char.IsControl)) { omitted++; continue; }
            var m = g.Metadata;
            var org = GameOrganizationService.Get(g, organizations);
            string? Safe(string? s) => s is { Length: > 0 and <= 256 } && !s.Any(char.IsControl) ? s : null;
            rows.Add(new {
                provider = g.Launcher, id = g.Id, name = g.Name,
                reportedBytes = g.SizeBytes > 0 ? (long?)g.SizeBytes : null,
                version = Safe(m?.Version), build = Safe(m?.BuildId), targetBuild = Safe(m?.TargetBuildId),
                updateReported = m?.UpdateKnown == true ? (bool?)g.UpdatePending : null,
                installedDepots = m?.InstalledDepots,
                userOrganization = organizations != null && (org.Category.Length != 0 || org.Series.Length != 0 || org.Collection.Length != 0)
                    ? new { category = org.Category, series = org.Series, collection = org.Collection } : null,
                evidence = "local installed inventory only"
            });
        }
        var snapshot = new {
            schema = 1, exportedAtUtc = DateTimeOffset.UtcNow,
            complete = incompleteProviders.Count == 0 && omitted == 0,
            incompleteProviders = incompleteProviders.Select(p => p.Length <= 80 && !p.Any(char.IsControl) ? p : "unknown").Distinct().ToArray(),
            omittedRows = omitted, includesUserOrganization = organizations != null, games = rows
        };
        LocalJsonReport.Save(destination, snapshot, ct, maxBytes: 32 * 1024 * 1024);
    }
}
