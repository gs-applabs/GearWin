using System;
using System.Globalization;
using System.Linq;

namespace OptimizerWpf.Services;

// Compare only explicitly supplied versions of the same package identity.
// Strict SemVer 2.0.0 subset, no assumption about arbitrary vendor versions.
internal static class ModVersionPolicy
{
    internal enum Relation { Unknown, Same, UpdateAvailable, OlderCandidate }

    // User-declared metadata, not authenticated publisher evidence.
    internal sealed record DeclaredVersion(string PackageId, string Version);
    internal static bool IsValid(DeclaredVersion tag) =>
        tag != null && Assess(tag.PackageId, tag.Version, tag.PackageId, tag.Version) == Relation.Same;


    private sealed record SemVersion(ulong[] Core, string[] Pre);

    private static bool Numeric(string s) => s.Length > 0 && s.All(char.IsAsciiDigit);
    private static bool Identifier(string s) => s.Length > 0 &&
        s.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static SemVersion? Parse(string? version)
    {
        if (version is not { Length: > 0 and <= 80 }) return null;
        var build = version.Split('+');
        if (build.Length > 2 || (build.Length == 2 && !build[1].Split('.').All(Identifier))) return null;
        var parts = build[0].Split('-', 2);
        var core = parts[0].Split('.');
        if (core.Length != 3) return null;
        var numbers = new ulong[3];
        for (int i = 0; i < core.Length; i++)
            if (!Numeric(core[i]) || (core[i].Length > 1 && core[i][0] == '0') ||
                !ulong.TryParse(core[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
                return null;
        var pre = parts.Length == 2 ? parts[1].Split('.') : Array.Empty<string>();
        if (pre.Any(s => !Identifier(s) || (Numeric(s) && s.Length > 1 && s[0] == '0'))) return null;
        return new(numbers, pre);
    }

    private static int Compare(SemVersion a, SemVersion b)
    {
        for (int i = 0; i < 3; i++)
        {
            int order = a.Core[i].CompareTo(b.Core[i]);
            if (order != 0) return order;
        }
        if (a.Pre.Length == 0 || b.Pre.Length == 0)
            return (a.Pre.Length == 0).CompareTo(b.Pre.Length == 0);
        for (int i = 0; i < Math.Min(a.Pre.Length, b.Pre.Length); i++)
        {
            var x = a.Pre[i]; var y = b.Pre[i];
            bool nx = Numeric(x), ny = Numeric(y);
            int order = nx && ny ? (x.Length != y.Length ? x.Length.CompareTo(y.Length) : string.CompareOrdinal(x, y))
                : nx != ny ? (nx ? -1 : 1) : string.CompareOrdinal(x, y);
            if (order != 0) return order;
        }
        return a.Pre.Length.CompareTo(b.Pre.Length);
    }

    internal static Relation Assess(string? installedId, string? installedVersion, string? candidateId, string? candidateVersion)
    {
        if (installedId is not { Length: > 0 and <= 80 } ||
            !installedId.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '+') ||
            !string.Equals(installedId, candidateId, StringComparison.Ordinal)) return Relation.Unknown;
        var current = Parse(installedVersion);
        var candidate = Parse(candidateVersion);
        if (current == null || candidate == null) return Relation.Unknown;
        int order = Compare(current, candidate);
        return order < 0 ? Relation.UpdateAvailable : order > 0 ? Relation.OlderCandidate : Relation.Same;
    }
}
