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

    internal static async Task<long> CleanSelectedAsync(IReadOnlyList<QuickCleanItem> items, bool space, bool browser)
    {
        if (items.Any(i => !i.IsComplete && ((space && i.Recommended) || (browser && i.Key == "BrowserCache"))))
            throw new PartialCleanupException(0);
        var keys = BuildCleanupPlan(items, space, browser);
        if (keys.Count == 0) return 0;
        try
        {
            var removed = await QuickCleanService.CleanAsync(keys);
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
            throw new System.IO.IOException(LanguageService.Current == "el" ?
                "Η σάρωση καθαρισμού είναι ελλιπής. Δεν ξεκίνησε αυτόματος καθαρισμός." :
                "Cleanup inventory is incomplete. Automatic cleanup was not started.");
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
