namespace OptimizerWpf.Services;

// Presentation evidence from the current owned operation, not a second scanner.
internal enum UpdateDeckOutcome { None, NoOffers, Offers, Partial, Cancelled, Recheck, Restart, Error }

internal static class UpdateDeckOutcomePolicy
{
    internal static UpdateDeckOutcome AfterScan(bool cancelled, bool appConfirmed, bool driverConfirmed, int visibleRows) =>
        cancelled ? UpdateDeckOutcome.Cancelled :
        !appConfirmed || !driverConfirmed ? UpdateDeckOutcome.Partial :
        visibleRows == 0 ? UpdateDeckOutcome.NoOffers : UpdateDeckOutcome.Offers;

    internal static UpdateDeckOutcome AfterInstall(bool cancelled, bool failedOrUnconfirmed, bool restart) =>
        cancelled ? UpdateDeckOutcome.Cancelled :
        failedOrUnconfirmed ? UpdateDeckOutcome.Partial :
        restart ? UpdateDeckOutcome.Restart : UpdateDeckOutcome.Recheck;

    // A user-approved sequence is not permission to continue after an
    // unconfirmed predecessor or a provider-reported pending restart.
    internal static bool CanContinuePlan(bool cancelled, bool restartRequired, bool previousUnconfirmed) =>
        !cancelled && !restartRequired && !previousUnconfirmed;

    // Only a completed, confirmed combined scan may clear a post-mutation recheck.
    internal static bool RecheckPendingAfterCombinedScan(bool pending, bool cancelled, bool appConfirmed, bool driverConfirmed) =>
        pending && (cancelled || !appConfirmed || !driverConfirmed);

    internal static UpdateDeckOutcome Visible(UpdateDeckOutcome outcome, bool busy, int rows,
        int? apps, int? windows, int? drivers)
    {
        if (busy) return UpdateDeckOutcome.None;
        // A later invalidation or local edit cannot leave an obsolete success badge.
        if (outcome == UpdateDeckOutcome.NoOffers &&
            (rows != 0 || apps != 0 || windows != 0 || drivers != 0)) return UpdateDeckOutcome.None;
        if (outcome == UpdateDeckOutcome.Offers &&
            (rows == 0 || apps == null || windows == null || drivers == null)) return UpdateDeckOutcome.None;
        return outcome;
    }

    internal static string? LabelKey(UpdateDeckOutcome outcome) => outcome switch
    {
        UpdateDeckOutcome.NoOffers => "Opt_NoUpdatesFound",
        UpdateDeckOutcome.Offers => "Opt_UpgradeSelected",
        UpdateDeckOutcome.Partial => "Mig_ResultUnconfirmed",
        UpdateDeckOutcome.Cancelled => "Health_ToolCancelled",
        UpdateDeckOutcome.Recheck => "Opt_Rescan",
        UpdateDeckOutcome.Restart => "Opt_RestartRequiredAfterUpdates",
        UpdateDeckOutcome.Error => "Opt_FailureTitle",
        _ => null
    };
}
