using System;
using System.Collections.Generic;
using System.Linq;

namespace OptimizerWpf.Services;

// Local organization is user-authored metadata, not an external genre or ownership claim.
public sealed record GameOrganization(string Category, string Series, string Collection);

internal static class GameOrganizationService
{
    internal const int Limit = 2048;
    private static readonly GameOrganization Empty = new("", "", "");

    private static bool ValidLabel(string? value) =>
        value != null && value.Length <= 64 && !value.Any(char.IsControl);

    private static bool Valid(GameOrganization? value) =>
        value != null && ValidLabel(value.Category) && ValidLabel(value.Series) && ValidLabel(value.Collection);

    internal static GameOrganization Get(GameEntry entry, IReadOnlyDictionary<string, GameOrganization>? values)
    {
        if (values == null || values.Count > Limit || GameLibraryService.FavoriteKey(entry) is not string key ||
            !values.TryGetValue(key, out var value) || !Valid(value)) return Empty;
        return value;
    }

    internal static bool Matches(GameEntry entry, IReadOnlyDictionary<string, GameOrganization>? values, string term)
    {
        if (term.Length == 0) return true;
        var item = Get(entry, values);
        return new[] { item.Category, item.Series, item.Collection }
            .Any(label => label.Contains(term, StringComparison.CurrentCultureIgnoreCase));
    }

    internal static bool TryUpdate(IReadOnlyDictionary<string, GameOrganization>? previous, GameEntry entry,
        GameOrganization draft, out Dictionary<string, GameOrganization> next)
    {
        next = new(StringComparer.Ordinal);
        if (GameLibraryService.FavoriteKey(entry) is not string key || !Valid(draft) ||
            previous is { Count: > Limit }) return false;
        if (previous != null)
            foreach (var pair in previous)
                if (!next.TryAdd(pair.Key, pair.Value)) return false;
        var value = new GameOrganization(draft.Category.Trim(), draft.Series.Trim(), draft.Collection.Trim());
        if (value == Empty) { next.Remove(key); return true; }
        if (!next.ContainsKey(key) && next.Count >= Limit) return false;
        next[key] = value;
        return true;
    }
}
