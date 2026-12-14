using System;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// Active: the saved profile is fully in place. Interrupted: its activation never completed.
// Changed: the plan or a value was changed afterwards, by the user or another program.
internal enum PowerProfileState { None, Active, Interrupted, Changed }

internal sealed record PowerStatus(string? Mode, PowerProfileState State, bool UltimateOwnsPlan)
{
    internal bool CanRestore => State != PowerProfileState.None || UltimateOwnsPlan;
}

internal sealed record PowerRestoreResult(bool Profile, bool Ultimate, bool KeptCurrentPlan);

// One way back for Office, Gaming and Ultimate Performance. Each journal still restores only
// what it owns; this only chooses the order, so that layered activations unwind completely.
internal static class PowerRestore
{
    internal static PowerProfileState Classify(bool? committed, bool matchesApplied) =>
        committed == false ? PowerProfileState.Interrupted
        : matchesApplied ? PowerProfileState.Active : PowerProfileState.Changed;

    internal static PowerRestoreResult Run(PowerStatus before, Func<bool> ultimateOwnsPlan, Action restoreUltimate,
        Action<string> restoreProfile)
    {
        bool ultimate = false;
        void Ultimate()
        {
            if (ultimate || !ultimateOwnsPlan()) return;
            restoreUltimate();
            ultimate = true;
        }
        Ultimate(); // activated after the profile
        if (before.Mode != null) restoreProfile(before.Mode);
        Ultimate(); // activated before the profile, so the profile returned to it
        return new(before.Mode != null, ultimate, before.State == PowerProfileState.Changed && !ultimate);
    }

    internal static PowerStatus Read()
    {
        var (mode, state) = PowerModeService.InspectProfile();
        return new(mode, state, UltimatePlanJournal.OwnsActivePlan());
    }

    // Called only under the caller's core mutation lease. Preserve the
    // existing layer order, but do not discard external-conflict evidence.
    internal static void RestoreTrackedStrict()
    {
        if (UltimatePlanJournal.OwnsActivePlan()) UltimatePlanJournal.Disable();
        var (mode, _) = PowerModeService.InspectProfile();
        if (mode != null) PowerModeService.RestoreProfileStrict(mode);
        if (UltimatePlanJournal.HasPendingRestore()) UltimatePlanJournal.Disable();
    }

    internal static bool HasPendingTracked() =>
        PowerModeService.HasSavedProfile() || UltimatePlanJournal.HasPendingRestore();

    internal static async Task<PowerRestoreResult> RestoreAsync()
    {
        using var lease = await GearWinCore.EnterAsync(CoreWork.ProfileChange);
        var result = await Task.Run(() => Run(Read(), UltimatePlanJournal.OwnsActivePlan, UltimatePlanJournal.Disable,
            PowerModeService.RestoreProfile));
        if (result.Profile)
        {
            var settings = AppSettingsService.Current;
            settings.OfficeModeActive = settings.GamingModeActive = false;
            AppSettingsService.Save();
        }
        return result;
    }
}
