using System;
using System.Collections.Generic;
using System.Linq;
using OptimizerWpf.Views;

namespace OptimizerWpf.Services;

// Selections in the update list by stable identity, for "retry unfinished" and the saved selection.
// Applying one only ticks rows; installing still asks for confirmation.
internal static class UpdateSelection
{
    internal static string Key(WingetUpdateRow row) => (row.Update.Source ?? "") + "|" + row.Update.Id;
    // Persist only an exact offer. Legacy title-only keys are intentionally
    // ignored: a title can identify multiple devices or a different revision.
    internal static string Key(UnifiedDriverRow row) =>
        Offer(row) is { } offer ? "driver-offer|" + offer : "";

    // A package identity must resolve to one selectable row. Duplicate offers
    // are not restored automatically, even when only one was previously ticked.
    private static HashSet<string> UniquePackageKeys(IEnumerable<WingetUpdateRow> rows) =>
        rows.Where(r => r.CanSelect && !string.IsNullOrWhiteSpace(r.Update.Id) &&
            !string.IsNullOrWhiteSpace(r.Update.Source) && !r.Update.Source.Contains('|') && !r.Update.Id.Contains('|'))
            .GroupBy(Key, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1)
            .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static HashSet<string> UniqueDriverKeys(IEnumerable<UnifiedDriverRow> drivers) =>
        drivers.Where(d => d.CanSelect).Select(Key).Where(k => k.Length != 0)
            .GroupBy(k => k, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1)
            .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal static List<string> Selected(IEnumerable<WingetUpdateRow> rows, IEnumerable<UnifiedDriverRow> drivers)
    {
        var driverRows = drivers.ToArray();
        var unique = UniqueDriverKeys(driverRows);
        var packages = rows.ToArray();
        var packageKeys = UniquePackageKeys(packages);
        return packages.Where(r => r.IsSelected && r.CanSelect && packageKeys.Contains(Key(r))).Select(Key)
            .Concat(driverRows.Where(d => d.IsSelected && d.CanSelect && unique.Contains(Key(d))).Select(Key))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    // Across a rescan only the very same offer stays ticked: the same Windows Update revision,
    // or the same Catalog package for the same device. Titles alone can be shared by devices.
    internal static string? Offer(UnifiedDriverRow row)
    {
        if (!row.CanSelect || (row.WuUpdate != null && row.CatalogCandidate != null)) return null;
        if (row.WuUpdate is { } wu)
            return Guid.TryParseExact(wu.UpdateId, "D", out _) && wu.Revision >= 0
                ? "wu|" + wu.RowId : null;
        if (row.CatalogCandidate is { } catalog)
            return !catalog.SecondaryIdReviewOnly && DriverService.ValidCatalogRow(catalog) &&
                DriverService.ValidDeviceIdentity(catalog.DeviceInstanceId) &&
                !catalog.DeviceInstanceId.Contains('|')
                ? "catalog|" + catalog.DeviceInstanceId + "|" + catalog.UpdateId : null;
        return null;
    }

    internal static HashSet<string> Ticked(IEnumerable<UnifiedDriverRow> drivers)
    {
        var driverRows = drivers.ToArray();
        var unique = UniqueDriverKeys(driverRows);
        return driverRows.Where(d => d.IsSelected && d.CanSelect && unique.Contains(Key(d)))
            .Select(Offer).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    internal static void Retick(IReadOnlySet<string> offers, IEnumerable<UnifiedDriverRow> drivers)
    {
        var driverRows = drivers.ToArray();
        var unique = UniqueDriverKeys(driverRows);
        foreach (var row in driverRows)
            row.IsSelected = row.CanSelect && unique.Contains(Key(row)) && Offer(row) is { } offer && offers.Contains(offer);
    }

    internal static int Matching(IReadOnlyCollection<string> keys, IEnumerable<WingetUpdateRow> rows, IEnumerable<UnifiedDriverRow> drivers)
    {
        if (keys.Count == 0) return 0;
        var set = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
        var driverRows = drivers.ToArray();
        var unique = UniqueDriverKeys(driverRows);
        var packages = rows.ToArray();
        var packageKeys = UniquePackageKeys(packages);
        return packages.Count(r => r.CanSelect && packageKeys.Contains(Key(r)) && set.Contains(Key(r))) +
            driverRows.Count(d => d.CanSelect && unique.Contains(Key(d)) && set.Contains(Key(d)));
    }

    // Exactly the matching rows end up ticked; returns how many.
    internal static int Apply(IReadOnlyCollection<string> keys, IEnumerable<WingetUpdateRow> rows, IEnumerable<UnifiedDriverRow> drivers)
    {
        var set = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
        int count = 0;
        var packages = rows.ToArray();
        var packageKeys = UniquePackageKeys(packages);
        foreach (var row in packages) { row.IsSelected = row.CanSelect && packageKeys.Contains(Key(row)) && set.Contains(Key(row)); if (row.IsSelected) count++; }
        var driverRows = drivers.ToArray();
        var unique = UniqueDriverKeys(driverRows);
        foreach (var row in driverRows) { row.IsSelected = row.CanSelect && unique.Contains(Key(row)) && set.Contains(Key(row)); if (row.IsSelected) count++; }
        return count;
    }
}
