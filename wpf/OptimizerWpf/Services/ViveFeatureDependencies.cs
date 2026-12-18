using System;
using System.Collections.Generic;
using System.Linq;

namespace OptimizerWpf.Services;

// The same immutable group definitions drive UI labels and both mutation gates.
// Shared IDs are deliberately not disabled automatically: no ownership of
// another Windows feature can be inferred from its configuration alone.
internal static class ViveFeatureDependencies
{
    private static readonly string[][] Groups =
    {
        new[] { "57645315" },
        new[] { "57048231", "47205210", "56328729", "48433719" },
        new[] { "48433719" },
        new[] { "41356296", "48433719" },
        new[] { "57703775" },
        new[] { "55994763", "59162732" },
        new[] { "57857165", "57994323", "48433719", "49453572", "58383338", "59270880", "59203365" },
        new[] { "45172197", "51406324" },
        new[] { "57741219" },
        new[] { "54792954", "55345819" },
        new[] { "59213768" },
        new[] { "61090762" },
        new[] { "60813048" },
        new[] { "58989092", "60716524", "48433719", "61391826" },
        new[] { "59728252" },
    };

    internal static string[] IdsFor(int group) => (string[])Groups[group - 1].Clone();

    internal static bool Allows(IReadOnlyCollection<string> ids, bool enable)
    {
        if (ids.Count is < 1 or > 64 || ids.Any(id => !ViveToolService.ValidId(id) || ViveCandidateCatalog.IsUncertified(id)))
            return false;
        var requested = ids.ToHashSet(StringComparer.Ordinal);
        if (requested.Count != ids.Count) return false;
        foreach (var id in requested)
        {
            var containing = Groups.Where(group => group.Contains(id, StringComparer.Ordinal)).ToArray();
            if (containing.Length == 0) continue;
            if (!enable && containing.Length > 1) return false;
            if (!containing.Any(group => group.All(requested.Contains))) return false;
        }
        return true;
    }
}
