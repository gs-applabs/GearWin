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
    internal static string Key(UnifiedDriverRow row) => "driver|" + row.Title;

    internal static List<string> Selected(IEnumerable<WingetUpdateRow> rows, IEnumerable<UnifiedDriverRow> drivers) =>
        rows.Where(r => r.IsSelected && r.CanSelect).Select(Key)
            .Concat(drivers.Where(d => d.IsSelected && d.CanSelect).Select(Key))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    // Across a rescan only the very same offer stays ticked: the same Windows Update revision,
    // or the same Catalog package for the same device. Titles alone can be shared by devices.
    internal static string? Offer(UnifiedDriverRow row) =>
        row.WuUpdate != null ? "wu|" + row.WuUpdate.RowId
        : row.CatalogCandidate != null ? "catalog|" + row.CatalogCandidate.DeviceInstanceId + "|" + row.CatalogCandidate.UpdateId
        : null;

    internal static HashSet<string> Ticked(IEnumerable<UnifiedDriverRow> drivers) =>
        drivers.Where(d => d.IsSelected && d.CanSelect).Select(Offer).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal static void Retick(IReadOnlySet<string> offers, IEnumerable<UnifiedDriverRow> drivers)
    {
        foreach (var row in drivers)
            if (row.CanSelect && Offer(row) is { } offer && offers.Contains(offer)) row.IsSelected = true;
    }

    internal static int Matching(IReadOnlyCollection<string> keys, IEnumerable<WingetUpdateRow> rows, IEnumerable<UnifiedDriverRow> drivers)
    {
        if (keys.Count == 0) return 0;
        var set = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
        return rows.Count(r => r.CanSelect && set.Contains(Key(r))) + drivers.Count(d => d.CanSelect && set.Contains(Key(d)));
    }

    // Exactly the matching rows end up ticked; returns how many.
    internal static int Apply(IReadOnlyCollection<string> keys, IEnumerable<WingetUpdateRow> rows, IEnumerable<UnifiedDriverRow> drivers)
    {
        var set = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
        int count = 0;
        foreach (var row in rows) { row.IsSelected = row.CanSelect && set.Contains(Key(row)); if (row.IsSelected) count++; }
        foreach (var row in drivers) { row.IsSelected = row.CanSelect && set.Contains(Key(row)); if (row.IsSelected) count++; }
        return count;
    }
}
