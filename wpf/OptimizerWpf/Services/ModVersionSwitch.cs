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
        ModSwitchJournal.RequireClear(registry);
        var (current, candidate) = LoadPair(game, registry, from, to, ct);
        var a = ModLifecycleReceipt.Inspect(game, active, disabled, current, ct);
        var b = ModLifecycleReceipt.Inspect(game, active, disabled, candidate, ct);
        if (!a.Matches || a.State != ModLifecycleReceipt.Location.Active ||
            !b.Matches || b.State != ModLifecycleReceipt.Location.Disabled)
            throw new IOException("Expected a verified active version and a verified disabled candidate.");
        ct.ThrowIfCancellationRequested();
        var intent = ModSwitchJournal.Create(from, to, current, candidate);
        ModSwitchJournal.Write(registry, intent);
        var outcome = MovePair(game, active, disabled, current, candidate);
        if (outcome.State != "RecoveryRequired")
        {
            try { ModSwitchJournal.Archive(registry, intent); }
            catch { return new("RecoveryRequired", false); }
        }
        return outcome;
    }

    private static (ModLifecycleReceipt.Receipt Current, ModLifecycleReceipt.Receipt Candidate)
        LoadPair(GameEntry game, string registry, Guid from, Guid to, CancellationToken ct)
    {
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
        return (current, candidate);
    }

    // Caller holds registry lock. A tagged version can be restored directly
    // only when all other registered versions of the same identity are verified disabled.
    internal static void RequireExclusiveActivation(GameEntry game, string active, string disabled,
        string registry, string receiptId, ModLifecycleReceipt.Receipt receipt,
        ModRegistryCatalog.Result catalog, CancellationToken ct)
    {
        if (receipt.DeclaredVersion is not { } tag) return;
        if (catalog.Partial || catalog.Rejected != 0 || catalog.Rows.Any(r => r.Duplicate))
            throw new IOException("Registry incomplete or ambiguous.");
        foreach (var row in catalog.Rows.Where(x => x.DeclaredVersion?.PackageId == tag.PackageId &&
                     !x.ReceiptId.Equals(receiptId, StringComparison.OrdinalIgnoreCase)))
        {
            if (!Guid.TryParseExact(row.ReceiptId, "N", out var id))
                throw new IOException("Invalid competing receipt.");
            var other = ModLifecycleReceipt.Read(registry, Path.Combine(registry, id.ToString("N") + ".json"));
            if (!IsPair(receipt, other))
                throw new IOException("Competing version does not match the selected isolated layout.");
            var state = ModLifecycleReceipt.Inspect(game, active, disabled, other, ct);
            if (!state.Matches || state.State != ModLifecycleReceipt.Location.Disabled)
                throw new IOException("Another version is active or cannot be verified. Use version switch.");
        }
    }

    internal enum Recovery { Ambiguous, OldActive, NewActive, BothDisabled }

    internal static Recovery Classify(ModLifecycleReceipt.Inspection oldState, ModLifecycleReceipt.Inspection newState)
    {
        if (!oldState.Matches || !newState.Matches) return Recovery.Ambiguous;
        return (oldState.State, newState.State) switch
        {
            (ModLifecycleReceipt.Location.Active, ModLifecycleReceipt.Location.Disabled) => Recovery.OldActive,
            (ModLifecycleReceipt.Location.Disabled, ModLifecycleReceipt.Location.Active) => Recovery.NewActive,
            (ModLifecycleReceipt.Location.Disabled, ModLifecycleReceipt.Location.Disabled) => Recovery.BothDisabled,
            _ => Recovery.Ambiguous
        };
    }

    // Explicit recovery only. Never trust a journal as approval and never
    // restore while a candidate remains active or its state cannot be verified.
    internal static Outcome Recover(GameEntry game, string active, string disabled, string registry,
        string currentId, string candidateId, CancellationToken ct = default)
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser())
            throw new UnauthorizedAccessException("Non-admin process required.");
        if (!Guid.TryParseExact(currentId, "N", out var from) ||
            !Guid.TryParseExact(candidateId, "N", out var to) || from == to)
            throw new InvalidDataException("Two distinct receipt IDs required.");
        using var guard = ModLifecycleReceipt.AcquireRegistryLock(registry, game.InstallDir);
        var intent = ModSwitchJournal.Read(registry);
        if (intent.From != from || intent.To != to) throw new IOException("Receipt IDs do not match pending intent.");
        var (current, candidate) = LoadPair(game, registry, from, to, ct);
        if (!ModSwitchJournal.Matches(intent, current, candidate))
            throw new IOException("Receipt evidence changed since switch began.");
        var state = Classify(ModLifecycleReceipt.Inspect(game, active, disabled, current, ct),
            ModLifecycleReceipt.Inspect(game, active, disabled, candidate, ct));
        ct.ThrowIfCancellationRequested();
        if (state == Recovery.Ambiguous) return new("RecoveryRequired", false);
        if (state == Recovery.BothDisabled)
        {
            try
            {
                var restored = ModLifecycleReceipt.SetEnabled(game, active, disabled, current, true, CancellationToken.None);
                if (!restored.Matches || restored.State != ModLifecycleReceipt.Location.Active)
                    return new("RecoveryRequired", false);
            }
            catch { return new("RecoveryRequired", false); }
            state = Recovery.OldActive;
        }
        try { ModSwitchJournal.Archive(registry, intent); }
        catch { return new("RecoveryRequired", false); }
        return new(state == Recovery.NewActive ? "RecoveredNewActive" : "RecoveredOldActive", true);
    }

    private static Outcome MovePair(GameEntry game, string active, string disabled,
        ModLifecycleReceipt.Receipt current, ModLifecycleReceipt.Receipt candidate)
    {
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
