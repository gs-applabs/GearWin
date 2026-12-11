using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace OptimizerWpf.Services;

// Fixed, code-defined groups only. No user-supplied registry paths. Each value
// uses the existing typed journal; no default resets or subtree deletion.
// A partial failure retains all surviving journals for explicit recovery.
internal static class GroupedRegistryTweaks
{
    internal static IReadOnlyList<RegTweak> ClassicMenu => new[]
    {
        Value(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32",
            "", "", RegistryValueKind.String, "ClassicMenu.Default")
    };

    internal static IReadOnlyList<RegTweak> Mouse => new[]
    {
        Value(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", "0", RegistryValueKind.String, "MouseAccel.Speed"),
        Value(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold1", "0", RegistryValueKind.String, "MouseAccel.Threshold1"),
        Value(RegistryHive.CurrentUser, @"Control Panel\Mouse", "MouseThreshold2", "0", RegistryValueKind.String, "MouseAccel.Threshold2")
    };

    internal static IReadOnlyList<RegTweak> GameBar => new[]
    {
        Value(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0, RegistryValueKind.DWord, "GameBar.User"),
        Value(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0, RegistryValueKind.DWord, "GameBar.Policy")
    };

    private static RegTweak Value(RegistryHive hive, string path, string name, object value,
        RegistryValueKind kind, string id) => new("", "", hive, path, name, value, kind, id);

    internal static bool? IsOn(IReadOnlyList<RegTweak> group)
    {
        try { return group.All(TweakRegistryJournal.IsApplied); }
        catch { return null; }
    }

    internal static IReadOnlyList<RegTweak> SelectOwned(IReadOnlyList<RegTweak> group, Func<RegTweak, bool> preflight)
    {
        // Materialize the complete preflight before any write.
        return group.Where(preflight).ToArray();
    }

    internal static bool CanRestore(IReadOnlyList<RegTweak> group) =>
        CanRestoreGroup(group, t => TweakRegistryJournal.Preflight(t, true), false);

    // The caller must have read a valid protected parent plan before enabling
    // empty ownership. No parent means no recovery authorization.
    internal static bool CanRestorePlan(IReadOnlyList<RegTweak> group) =>
        CanRestoreGroup(group, t => TweakRegistryJournal.Preflight(t, true), true);

    internal static bool CanRestoreGroup<T>(IReadOnlyList<T> group, Func<T, bool> preflight, bool hasParentPlan)
    {
        try
        {
            var owned = group.Where(preflight).ToArray();
            return owned.Length != 0 || hasParentPlan;
        }
        catch { return false; }
    }

    internal static void Change(IReadOnlyList<RegTweak> group, string id, bool restore)
    {
        using var lease = CoreProcessLease.TryAcquire(@"Global\GearWin.RegistryGroup.v1." + id)
            ?? throw new IOException("Registry group is busy.");
        var owned = SelectOwned(group, t => TweakRegistryJournal.Preflight(t, restore));
        if (restore && owned.Count == 0)
            throw new InvalidOperationException("No verified original group values; nothing changed.");
        if (restore)
            RestoreAll(owned, TweakRegistryJournal.Restore);
        else
            ApplyAll(group, owned.Contains, TweakRegistryJournal.Apply,
                t => TweakRegistryJournal.Preflight(t, true), TweakRegistryJournal.Restore);
    }

    // Complete preflight before any write. Individual restore operations still
    // verify their own journal under their existing lease. A failed member
    // must not prevent recovery of independent, already-admitted members.
    internal static void RestoreAll<T>(IReadOnlyList<T> owned, Action<T> restore)
    {
        var failures = new List<Exception>();
        for (int i = owned.Count - 1; i >= 0; i--)
        {
            try { restore(owned[i]); }
            catch (Exception ex) { failures.Add(ex); }
        }
        if (failures.Count != 0)
            throw new AggregateException("Group recovery incomplete; failed member journals retained.", failures);
    }

    // Parent plan stays durable until every member is restored and no owned
    // journal remains. Empty ownership is valid after a crash between the
    // last member restore and parent-plan deletion.
    internal static void RestorePlan<T>(IReadOnlyList<T> group, Func<T, bool> preflight,
        Action<T> restore, Action complete)
    {
        var owned = group.Where(preflight).ToArray();
        RestoreAll(owned, restore);
        if (group.Where(preflight).ToArray().Length != 0)
            throw new IOException("Recovery still has owned member journals; plan retained.");
        complete();
    }

    // The registry offers no transaction across these values. When one member fails, the members
    // this call changed go back to their journalled originals (each restore reads the value back).
    // Members GearWin already owned before the call are left as they were.
    internal static void ApplyAll<T>(IReadOnlyList<T> group, Func<T, bool> ownedBefore, Action<T> apply,
        Func<T, bool> hasJournal, Action<T> restore)
    {
        var touched = new List<T>();
        try
        {
            foreach (var member in group)
            {
                if (!ownedBefore(member)) touched.Add(member); // a failing write may already have a journal
                apply(member);
            }
        }
        catch (Exception failure)
        {
            var rollback = new List<Exception>();
            for (int index = touched.Count - 1; index >= 0; index--)
            {
                try { if (hasJournal(touched[index])) restore(touched[index]); }
                catch (Exception ex) { rollback.Add(ex); }
            }
            if (rollback.Count != 0)
                throw new AggregateException("The group was only partly changed and rollback is incomplete; journals retained.",
                    rollback.Prepend(failure));
            throw;
        }
    }

    internal static IEnumerable<(string Id, IReadOnlyList<RegTweak> Values)> Groups()
    {
        yield return ("ClassicMenu", ClassicMenu);
        yield return ("MouseAccel", Mouse);
        yield return ("GameBar", GameBar);
    }
}
