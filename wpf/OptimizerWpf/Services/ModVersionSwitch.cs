using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace OptimizerWpf.Services;

// Switch two already registered isolated versions. Never overwrite or delete.
// A crash between moves can leave both disabled; inspect both receipts to recover.
internal static class ModVersionSwitch
{
    internal sealed record Outcome(string State, bool Matches);

    internal static bool IsPair(ModLifecycleReceipt.Receipt current, ModLifecycleReceipt.Receipt candidate)
    {
        if (current.DeclaredVersion is not { } a || candidate.DeclaredVersion is not { } b ||
            !ModVersionPolicy.IsValid(a) || !ModVersionPolicy.IsValid(b)) return false;
        var relation = ModVersionPolicy.Assess(a.PackageId, a.Version, b.PackageId, b.Version);
        return (relation is ModVersionPolicy.Relation.UpdateAvailable or ModVersionPolicy.Relation.OlderCandidate) &&
            current.ProviderKey == candidate.ProviderKey &&
            Same(current.GameRoot, candidate.GameRoot) && Same(current.ActiveRoot, candidate.ActiveRoot) &&
            Same(current.DisabledRoot, candidate.DisabledRoot) &&
            !string.Equals(current.PackageName, candidate.PackageName, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Same(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    internal static Outcome Switch(GameEntry game, string active, string disabled, string registry,
        string currentId, string candidateId, CancellationToken ct = default)
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser())
            throw new UnauthorizedAccessException("Non-admin process required.");
        if (!Guid.TryParseExact(currentId, "N", out var from) ||
            !Guid.TryParseExact(candidateId, "N", out var to) || from == to)
            throw new InvalidDataException("Two distinct receipt IDs required.");
        using var guard = ModLifecycleReceipt.AcquireRegistryLock(registry, game.InstallDir);
        var catalog = ModRegistryCatalog.ReadCatalog(game, registry, ct);
        if (catalog.Partial || catalog.Rejected != 0 || catalog.Rows.Any(r => r.Duplicate))
            throw new IOException("Registry incomplete or ambiguous.");
        var ids = catalog.Rows.Select(r => r.ReceiptId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!ids.Contains(from.ToString("N")) || !ids.Contains(to.ToString("N")))
            throw new IOException("Receipts not found for selected game.");
        var current = ModLifecycleReceipt.Read(registry, Path.Combine(registry, from.ToString("N") + ".json"));
        var candidate = ModLifecycleReceipt.Read(registry, Path.Combine(registry, to.ToString("N") + ".json"));
        if (!IsPair(current, candidate)) throw new InvalidDataException("Incompatible version pair.");
        // Refuse ambiguous third versions rather than guess which one the loader uses.
        if (catalog.Rows.Count(r => r.DeclaredVersion?.PackageId == current.DeclaredVersion!.PackageId) != 2)
            throw new IOException("Expected exactly two registered versions.");
        var a = ModLifecycleReceipt.Inspect(game, active, disabled, current, ct);
        var b = ModLifecycleReceipt.Inspect(game, active, disabled, candidate, ct);
        if (!a.Matches || a.State != ModLifecycleReceipt.Location.Active ||
            !b.Matches || b.State != ModLifecycleReceipt.Location.Disabled)
            throw new IOException("Expected a verified active version and a verified disabled candidate.");
        ct.ThrowIfCancellationRequested();
        // After the first move, finish or attempt recovery without cancellation.
        // Never restore the old version unless the new version is still verified disabled.
        try
        {
            var retired = ModLifecycleReceipt.SetEnabled(game, active, disabled, current, false, CancellationToken.None);
            if (!retired.Matches || retired.State != ModLifecycleReceipt.Location.Disabled)
                return new("RecoveryRequired", false);
            var promoted = ModLifecycleReceipt.SetEnabled(game, active, disabled, candidate, true, CancellationToken.None);
            if (promoted.Matches && promoted.State == ModLifecycleReceipt.Location.Active)
                return new("VersionSwitched", true);
        }
        catch { /* Inspect both actual states before any compensating move. */ }
        var oldState = ModLifecycleReceipt.Inspect(game, active, disabled, current, CancellationToken.None);
        var newState = ModLifecycleReceipt.Inspect(game, active, disabled, candidate, CancellationToken.None);
        if (oldState.Matches && oldState.State == ModLifecycleReceipt.Location.Disabled &&
            newState.Matches && newState.State == ModLifecycleReceipt.Location.Disabled)
        {
            try
            {
                var restored = ModLifecycleReceipt.SetEnabled(game, active, disabled, current, true, CancellationToken.None);
                if (restored.Matches && restored.State == ModLifecycleReceipt.Location.Active)
                    return new("PreviousVersionRestored", false);
            }
            catch { }
        }
        if (oldState.Matches && oldState.State == ModLifecycleReceipt.Location.Active &&
            newState.Matches && newState.State == ModLifecycleReceipt.Location.Disabled)
            return new("PreviousVersionRetained", false);
        return new("RecoveryRequired", false);
    }
}
