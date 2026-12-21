using System;
using System.Collections.Generic;
using System.Linq;

namespace OptimizerWpf.Services;

// Compare only the same unambiguous device instance AND primary Hardware ID.
// Missing, newly enumerated, duplicate and unversioned devices are unknown,
// not successful installations. This is observation, not causal attribution.
internal sealed record SdioReadback(bool Available, int Higher, int Lower, int Same, int Unknown,
    IReadOnlyList<SdioVersionChange> Changes)
{
    internal const int PreviewLimit = 25;

    // Independent version observations, not proof of installation success.
    internal IReadOnlyList<SdioVersionChange> PreviewChanges() => Available
        ? Changes.Take(PreviewLimit).ToArray() : Array.Empty<SdioVersionChange>();

    internal static SdioReadback Compare(IReadOnlyList<PnpDeviceInfo>? before, IReadOnlyList<PnpDeviceInfo>? after)
    {
        if (before == null || after == null || before.Count == 0 || after.Count == 0)
            return new(false, 0, 0, 0, 0, Array.Empty<SdioVersionChange>());
        var comparer = StringComparer.OrdinalIgnoreCase;
        var a = before.Where(r => DriverService.ValidDeviceIdentity(r.DeviceInstanceId))
            .GroupBy(r => r.DeviceInstanceId, comparer).ToDictionary(g => g.Key, g => g.ToArray(), comparer);
        var b = after.Where(r => DriverService.ValidDeviceIdentity(r.DeviceInstanceId))
            .GroupBy(r => r.DeviceInstanceId, comparer).ToDictionary(g => g.Key, g => g.ToArray(), comparer);
        int higher = 0, lower = 0, same = 0;
        int unknown = before.Count(r => !DriverService.ValidDeviceIdentity(r.DeviceInstanceId)) +
                      after.Count(r => !DriverService.ValidDeviceIdentity(r.DeviceInstanceId));
        var changes = new List<SdioVersionChange>();
        foreach (var id in a.Keys.Union(b.Keys, comparer).OrderBy(x => x, comparer))
        {
            if (!a.TryGetValue(id, out var left) || left.Length != 1 ||
                !b.TryGetValue(id, out var right) || right.Length != 1 ||
                !DriverService.ValidDeviceIdentity(left[0].HardwareId) ||
                !comparer.Equals(left[0].HardwareId, right[0].HardwareId) ||
                !DriverService.KnownDriverVersion(left[0].CurrentVersion) ||
                !DriverService.KnownDriverVersion(right[0].CurrentVersion))
            { unknown++; continue; }
            var previous = left[0].CurrentVersion;
            var current = right[0].CurrentVersion;
            int order = current.CompareTo(previous);
            if (order == 0) { same++; continue; }
            if (order > 0) higher++; else lower++;
            changes.Add(new(id, left[0].HardwareId, previous.ToString(), current.ToString()));
        }
        return new(true, higher, lower, same, unknown, changes.ToArray());
    }
}

internal sealed record SdioVersionChange(string DeviceInstanceId, string HardwareId, string Before, string After);
