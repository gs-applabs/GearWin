using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OptimizerWpf.Services;

// Explicit, user-provided package descriptors; never infer dependencies from
// filenames or claim a provider's catalog/ownership. Exact version constraints.
internal static class ModDownloadPlan
{
    internal const int MaxPackages = 128;
    internal sealed record Requirement(string Id, string Version);
    internal sealed record Package(string Id, string Version, string Url, string Sha256, long Bytes,
        Requirement[] Requires);
    internal sealed record Installed(string Id, string Version);
    internal sealed record Plan(IReadOnlyList<Package> Queue, long Bytes);

    private static bool ValidToken(string? s) => s is { Length: > 0 and <= 80 } &&
        s.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '+');

    // Host allow-list is independent of the package descriptor. Exact DNS host
    // comparison; no redirects, credentials, IP literals or non-HTTPS ports.
    internal static Uri ValidateUrl(string url, IReadOnlySet<string> allowedHosts)
    {
        if (url == null || url.Length > 2048 || url.Any(char.IsControl) ||
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort ||
            uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 ||
            uri.HostNameType != UriHostNameType.Dns ||
            !allowedHosts.Any(h => string.Equals(h, uri.IdnHost, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Package URL not approved.");
        return uri;
    }

    internal static void ValidatePackage(Package p, IReadOnlySet<string> hosts)
    {
        if (p == null || !ValidToken(p.Id) || !ValidToken(p.Version) ||
            p.Sha256 == null || p.Sha256.Length != 64 || !p.Sha256.All(Uri.IsHexDigit) ||
            p.Bytes <= 0 || p.Bytes > ModPackagePreflight.MaxArchiveBytes ||
            p.Requires == null || p.Requires.Length > MaxPackages ||
            p.Requires.Any(r => r == null || !ValidToken(r.Id) || !ValidToken(r.Version)))
            throw new InvalidDataException("Invalid package descriptor.");
        ValidateUrl(p.Url, hosts);
    }

    internal static Plan Resolve(IEnumerable<Package> requested, IEnumerable<Package> catalog,
        IEnumerable<Installed> installed, IReadOnlySet<string> hosts)
    {
        var roots = requested.Take(MaxPackages + 1).ToArray();
        var descriptors = catalog.Take(MaxPackages + 1).ToArray();
        if (roots.Length > MaxPackages || descriptors.Length > MaxPackages)
            throw new InvalidDataException("Too many package descriptors.");
        var available = new Dictionary<(string Id, string Version), Package>();
        foreach (var p in descriptors.Concat(roots))
        {
            ValidatePackage(p, hosts);
            var key = (p.Id, p.Version);
            if (available.TryGetValue(key, out var existing))
            {
                if (existing.Url != p.Url || !string.Equals(existing.Sha256, p.Sha256, StringComparison.OrdinalIgnoreCase) ||
                    existing.Bytes != p.Bytes || !existing.Requires.SequenceEqual(p.Requires))
                    throw new InvalidDataException("Conflicting package descriptors.");
            }
            else available.Add(key, p);
            if (available.Count > MaxPackages) throw new InvalidDataException("Too many packages.");
        }
        var present = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var p in installed.Take(MaxPackages + 1))
        {
            if (p == null || !ValidToken(p.Id) || !ValidToken(p.Version) ||
                !present.TryAdd(p.Id, p.Version) || present.Count > MaxPackages)
                throw new InvalidDataException("Invalid or ambiguous installed version.");
        }
        var selected = new Dictionary<string, string>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var done = new HashSet<string>(StringComparer.Ordinal);
        var queue = new List<Package>();
        long total = 0;
        void Visit(string id, string version)
        {
            if (selected.TryGetValue(id, out var prior) && prior != version)
                throw new InvalidDataException("Incompatible dependency versions.");
            selected[id] = version;
            if (visiting.Contains(id)) throw new InvalidDataException("Dependency cycle.");
            if (done.Contains(id)) return;
            if (present.TryGetValue(id, out var current))
            {
                if (current != version)
                    throw new InvalidDataException("Installed version differs; explicit replacement required.");
                done.Add(id);
                return;
            }
            if (!available.TryGetValue((id, version), out var p))
                throw new InvalidDataException("Missing dependency.");
            visiting.Add(id);
            foreach (var dependency in p.Requires) Visit(dependency.Id, dependency.Version);
            visiting.Remove(id);
            done.Add(id);
            total = checked(total + p.Bytes);
            if (total > ModPackagePreflight.MaxTotalBytes)
                throw new InvalidDataException("Download queue exceeds byte budget.");
            queue.Add(p);
        }
        foreach (var p in roots)
        {
            ValidatePackage(p, hosts);
            Visit(p.Id, p.Version);
        }
        return new(queue.AsReadOnly(), total);
    }
}
