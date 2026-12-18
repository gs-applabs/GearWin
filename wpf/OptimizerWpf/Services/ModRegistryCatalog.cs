using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace OptimizerWpf.Services;

// An explicitly selected registry is an untrusted source of inventory claims.
// Never follow paths from a receipt, inspect payload files, or mutate anything here.
internal static class ModRegistryCatalog
{
    internal const int MaxScanned = 512;
    internal const long MaxReadBytes = 32L * 1024 * 1024;
    internal sealed record Row(string ReceiptId, string Package, string ActiveRoot, string DisabledRoot,
        int Files, long Bytes, bool Duplicate, ModVersionPolicy.DeclaredVersion? DeclaredVersion = null);
    internal sealed record Result(IReadOnlyList<Row> Rows, int Rejected, int OtherGame, bool Partial);

    internal static bool MatchesGame(GameEntry game, ModLifecycleReceipt.Receipt receipt)
    {
        try
        {
            return GameLibraryService.FavoriteKey(game) is string key && key == receipt.ProviderKey &&
                Path.IsPathFullyQualified(game.InstallDir) &&
                string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(game.InstallDir)),
                    Path.TrimEndingDirectorySeparator(Path.GetFullPath(receipt.GameRoot)),
                    StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    internal static IReadOnlyList<Row> Summarize(IEnumerable<(string Id, ModLifecycleReceipt.Receipt Receipt)> receipts)
    {
        var rows = receipts.Select(r => new Row(r.Id, r.Receipt.PackageName,
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(r.Receipt.ActiveRoot)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(r.Receipt.DisabledRoot)),
            r.Receipt.Files.Length, r.Receipt.Files.Sum(f => f.Bytes), false, r.Receipt.DeclaredVersion)).ToArray();
        // Both active and disabled locations participate in collisions, even when
        // a different receipt names one of them as the opposite state.
        var locations = rows.SelectMany(r => new[] { Path.Combine(r.ActiveRoot, r.Package),
            Path.Combine(r.DisabledRoot, r.Package) }).GroupBy(p => p, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return rows.Select(r => r with
        {
            Duplicate = locations.Contains(Path.Combine(r.ActiveRoot, r.Package)) ||
                locations.Contains(Path.Combine(r.DisabledRoot, r.Package))
        }).OrderBy(r => r.Package, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.ReceiptId, StringComparer.Ordinal).ToArray();
    }

    internal static Result ReadCatalog(GameEntry game, string registry, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (GameLibraryService.FavoriteKey(game) == null || !Path.IsPathFullyQualified(game.InstallDir) ||
            !MaintenancePaths.IsOrdinaryLocalPath(registry) || !Directory.Exists(registry))
            throw new InvalidDataException("Registry or game identity unavailable.");
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(registry));
        var gameRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(game.InstallDir));
        if (string.Equals(root, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(root)!), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(root, gameRoot, StringComparison.OrdinalIgnoreCase) ||
            MaintenancePaths.IsWithin(root, gameRoot) || MaintenancePaths.IsWithin(gameRoot, root))
            throw new InvalidDataException("Select a separate receipt directory.");
        var rows = new List<(string, ModLifecycleReceipt.Receipt)>();
        int rejected = 0, other = 0, scanned = 0;
        long remaining = MaxReadBytes;
        bool partial = false;
        foreach (var file in Directory.EnumerateFileSystemEntries(root))
        {
            ct.ThrowIfCancellationRequested();
            if (++scanned > MaxScanned) { partial = true; break; }
            var name = Path.GetFileNameWithoutExtension(file);
            if (!string.Equals(Path.GetExtension(file), ".json", StringComparison.OrdinalIgnoreCase) ||
                !Guid.TryParseExact(name, "N", out _)) continue;
            try
            {
                if (!MaintenancePaths.IsOrdinaryLocalPath(file) || !MaintenancePaths.IsWithin(root, file) ||
                    !File.Exists(file)) { rejected++; continue; }
                using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                var length = input.Length;
                if (length <= 0 || length > ModLifecycleReceipt.MaxReceiptBytes) { rejected++; continue; }
                if (length > remaining) { partial = true; break; }
                remaining -= length;
                var bytes = new byte[checked((int)length)];
                input.ReadExactly(bytes);
                var receipt = ModLifecycleReceipt.Parse(bytes);
                if (!MatchesGame(game, receipt)) { other++; continue; }
                rows.Add((name, receipt));
            }
            catch (OperationCanceledException) { throw; }
            catch { rejected++; }
        }
        ct.ThrowIfCancellationRequested();
        return new(Summarize(rows), rejected, other, partial);
    }
}
