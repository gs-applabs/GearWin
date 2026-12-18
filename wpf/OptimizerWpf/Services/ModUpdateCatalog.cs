using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace OptimizerWpf.Services;

// Compare against explicitly selected local metadata, not a live provider API.
// Catalog content is untrusted; no network or filesystem mutation on discovery.
internal static class ModUpdateCatalog
{
    internal const int MaxBytes = 512 * 1024;
    internal sealed record Catalog(int Schema, ModDownloadPlan.Package[] Packages);
    internal sealed record Candidate(ModDownloadPlan.Package Package, bool HasRequirements);

    internal static Candidate? FindNewest(ReadOnlySpan<byte> bytes, string installedId, string installedVersion,
        string approvedHost)
    {
        if (bytes.Length == 0 || bytes.Length > MaxBytes ||
            !ModVersionPolicy.IsValid(new(installedId, installedVersion)) ||
            string.IsNullOrWhiteSpace(approvedHost) || approvedHost.Length > 253)
            throw new InvalidDataException("Invalid catalog input.");
        var catalog = JsonSerializer.Deserialize<Catalog>(bytes);
        if (catalog == null || catalog.Schema != 1 || catalog.Packages == null ||
            catalog.Packages.Length > ModDownloadPlan.MaxPackages)
            throw new InvalidDataException("Invalid catalog schema or size.");
        var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { approvedHost };
        var seen = new HashSet<(string, string)>();
        ModDownloadPlan.Package? best = null;
        bool ambiguous = false;
        foreach (var p in catalog.Packages)
        {
            ModDownloadPlan.ValidatePackage(p, hosts);
            if (!ModVersionPolicy.IsValid(new(p.Id, p.Version)) ||
                !seen.Add((p.Id, p.Version)) ||
                ModDownloadPlan.ValidateUrl(p.Url, hosts).Query.Length != 0)
                throw new InvalidDataException("Unsupported or duplicate catalog descriptor.");
            if (ModVersionPolicy.Assess(installedId, installedVersion, p.Id, p.Version) !=
                ModVersionPolicy.Relation.UpdateAvailable) continue;
            if (best == null) { best = p; continue; }
            var order = ModVersionPolicy.Assess(best.Id, best.Version, p.Id, p.Version);
            if (order == ModVersionPolicy.Relation.UpdateAvailable) { best = p; ambiguous = false; }
            else if (order == ModVersionPolicy.Relation.Same) ambiguous = true;
        }
        if (ambiguous) throw new InvalidDataException("Equal-precedence update candidates are ambiguous.");
        return best == null ? null : new(best, best.Requires.Length != 0);
    }

    internal static Candidate? ReadNewest(string path, string installedId, string installedVersion, string approvedHost)
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser() ||
            !Path.IsPathFullyQualified(path) || !MaintenancePaths.IsOrdinaryLocalPath(path) ||
            !string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose an ordinary local JSON catalog.");
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length <= 0 || input.Length > MaxBytes) throw new InvalidDataException("Catalog size invalid.");
        var bytes = new byte[checked((int)input.Length)];
        input.ReadExactly(bytes);
        return FindNewest(bytes, installedId, installedVersion, approvedHost);
    }
}
