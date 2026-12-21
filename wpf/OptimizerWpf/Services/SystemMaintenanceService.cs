using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// Shared execution policy for the existing Full Health Check, Fix All and tray Quick Clean.
// No registry, personal tweaks, startup changes, servicing cache or recycle bin in this plan.
internal static class SystemMaintenanceService
{
    internal static IReadOnlyList<string> BuildCleanupPlan(IEnumerable<QuickCleanItem> items, bool space, bool browser)
        => items.Where(i => i.SizeBytes > 0 &&
            ((space && i.Recommended && i.Key is "UserTemp" or "ThumbnailCache") ||
             (browser && i.Key == "BrowserCache")))
            .Select(i => i.Key).Distinct(StringComparer.Ordinal).ToArray();

    // A selected category must have one complete observation even when its
    // estimate is zero. Reject ambiguous/missing rows instead of broadening the plan.
    internal static IReadOnlyDictionary<string, long> BuildReviewedCleanup(
        IReadOnlyList<QuickCleanItem> items, bool space, bool browser)
    {
        var required = new List<string>();
        if (space) required.AddRange(new[] { "UserTemp", "ThumbnailCache" });
        if (browser) required.Add("BrowserCache");
        var reviewed = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var key in required)
        {
            var rows = items.Where(i => i.Key == key).ToArray();
            if (rows.Length != 1 || !rows[0].IsComplete || rows[0].SizeBytes < 0 ||
                (key != "BrowserCache" && !rows[0].Recommended))
                throw new System.IO.IOException(LanguageService.T("Clean_ScanIncompleteNoAuto"));
            if (rows[0].SizeBytes > 0) reviewed.Add(key, rows[0].SizeBytes);
        }
        return reviewed;
    }

    internal static async Task<long> CleanSelectedAsync(IReadOnlyList<QuickCleanItem> items, bool space, bool browser)
    {
        return await CleanReviewedSelectionAsync(BuildReviewedCleanup(items, space, browser));
    }

    // Already-consented bounds are passed unchanged to the existing exclusive
    // cleanup provider, which remeasures them immediately before deleting.
    internal static async Task<long> CleanReviewedSelectionAsync(IReadOnlyDictionary<string, long> reviewed)
    {
        if (reviewed.Count == 0) return 0;
        try
        {
            var removed = await QuickCleanService.CleanReviewedAsync(reviewed);
            if (removed > 0) ImpactTrackingService.RecordBytesFreed(removed);
            return removed;
        }
        catch (PartialCleanupException partial)
        {
            if (partial.BytesRemoved > 0) ImpactTrackingService.RecordBytesFreed(partial.BytesRemoved);
            throw;
        }
    }

    internal static async Task<long> QuickCleanAsync()
    {
        var items = await QuickCleanService.ScanRecommendedAsync();
        if (items.Any(i => !i.IsComplete))
            throw new System.IO.IOException(LanguageService.T("Clean_ScanIncompleteNoAuto"));
        return await CleanSelectedAsync(items, true, false);
    }

    internal static Task<long> ScheduledCleanAsync() => QuickCleanService.RunExclusiveAsync(() =>
    {
        // Check after admission: a queued task must not run using a revoked preference.
        if (!AppSettingsService.ScheduledMaintenanceOptedIn())
            throw new OperationCanceledException("Scheduled maintenance is not opted in.");
        if (MaintenancePaths.VerifiedUserTemp() is not string temp)
            throw new PartialCleanupException(0);
        bool incomplete = false;
        long removed = MaintenancePaths.CleanFiles(temp, TimeSpan.FromDays(7), recursive: false,
            incomplete: () => incomplete = true);
        if (incomplete) throw new PartialCleanupException(removed);
        return removed;
    }, CorePriority.Background);
}
