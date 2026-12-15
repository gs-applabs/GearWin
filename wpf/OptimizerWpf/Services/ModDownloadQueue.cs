using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OptimizerWpf.Services;

// Session-only, download-only queue. No automatic installation or retries.
// The caller supplies and explicitly approves every descriptor independently.
internal sealed class ModDownloadQueue
{
    internal const int MaxItems = 16;
    internal sealed record Item(ModDownloadPlan.Package Package, string Host, string Cache, string GameRoot);
    private readonly List<Item> _pending = new();
    internal IReadOnlyList<Item> Pending => _pending.AsReadOnly();
    internal long Bytes => _pending.Sum(x => x.Package.Bytes);

    internal static Item Validate(Item item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Host) || item.Host.Length > 253 ||
            item.Host.Any(char.IsControl) || !Path.IsPathFullyQualified(item.Cache) ||
            !Path.IsPathFullyQualified(item.GameRoot) ||
            item.Cache.Any(char.IsControl) || item.GameRoot.Any(char.IsControl))
            throw new InvalidDataException("Invalid download queue input.");
        var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { item.Host };
        ModDownloadPlan.ValidatePackage(item.Package, hosts);
        var cache = Path.TrimEndingDirectorySeparator(Path.GetFullPath(item.Cache));
        var game = Path.TrimEndingDirectorySeparator(Path.GetFullPath(item.GameRoot));
        if (string.Equals(cache, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(cache)!), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(game, cache, StringComparison.OrdinalIgnoreCase) ||
            MaintenancePaths.IsWithin(cache, game) || MaintenancePaths.IsWithin(game, cache))
            throw new InvalidDataException("Cache must be separate from the game.");
        return item with { Cache = cache, GameRoot = game,
            Package = item.Package with { Requires = item.Package.Requires.ToArray() } };
    }

    internal void Enqueue(Item candidate)
    {
        var item = Validate(candidate);
        if (_pending.Count >= MaxItems || item.Package.Bytes > ModPackagePreflight.MaxTotalBytes - Bytes)
            throw new InvalidDataException("Download queue limit exceeded.");
        if (_pending.Any(x => string.Equals(x.Cache, item.Cache, StringComparison.OrdinalIgnoreCase) &&
            (string.Equals(x.Package.Sha256, item.Package.Sha256, StringComparison.OrdinalIgnoreCase) ||
             (x.Package.Id == item.Package.Id && x.Package.Version == item.Package.Version))))
            throw new InvalidDataException("Duplicate or conflicting package in cache queue.");
        _pending.Add(item);
    }

    internal bool RemoveFirst(Item expected)
    {
        if (_pending.Count == 0 || !ReferenceEquals(_pending[0], expected)) return false;
        _pending.RemoveAt(0);
        return true;
    }

    internal void Clear() => _pending.Clear();
}
