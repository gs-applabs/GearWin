using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// Session-only shared inventory. Unknown is deliberately not "not installed".
internal static class RecommendedInventoryService
{
    private static readonly object Gate = new();
    private sealed record Observation(IReadOnlyDictionary<string, bool?> Rows, int Generation, long Epoch);
    private static Task<Observation>? _active;
    private static IReadOnlyDictionary<string, bool?>? _cached;
    private static long _cachedAt;
    private static long _cachedSoftwareEpoch;
    private static int _generation;

    internal static void Invalidate()
    {
        lock (Gate) { _generation++; _cached = null; }
    }

    internal static async Task<IReadOnlyDictionary<string, bool?>> GetAsync(bool refresh = false, System.Threading.CancellationToken ct = default)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            Task<Observation> request;
            lock (Gate)
            {
                if (_active is { IsCompleted: false }) request = _active;
                else if (!refresh && _cached != null && _cachedSoftwareEpoch == GearWinCore.SoftwareEpoch &&
                    SharedTelemetryService.IsFresh(Environment.TickCount64, _cachedAt, 120000))
                    return _cached;
                else request = _active = ReadAsync(_generation);
            }
            var observation = await request.WaitAsync(ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            lock (Gate)
            {
                if (observation.Generation == _generation && observation.Epoch == GearWinCore.SoftwareEpoch)
                    return observation.Rows;
            }
            refresh = false;
        }
    }

    private static async Task<Observation> ReadAsync(int generation)
    {
        // A view shown by a test must not start the developer's real winget inventory: it holds
        // the update lease for up to a minute and every maintenance test then has to wait.
        if (Environment.GetEnvironmentVariable("GEARWIN_TEST_HOST") == "1")
            return new Observation(BuildStates(BloatwareService.RecommendedApps, new HashSet<string>(), false, Array.Empty<string>()),
                generation, GearWinCore.SoftwareEpoch);
        using var lease = await GearWinCore.EnterAsync(CoreWork.UpdateScan).ConfigureAwait(false);
        var epoch = GearWinCore.SoftwareEpoch;
        var (output, exitCode, started) = await WingetService.ListInstalledWithinLeaseAsync().ConfigureAwait(false);
        var (ids, complete) = ParseInventory(output, started && exitCode == 0);
        // Registry titles corroborate presence, independently of icon resources.
        var titles = await Task.Run(() => SystemInstallProbe.ReadInstalledRecords()
            .Where(row => !row.SystemComponent).Select(row => row.Title).ToArray()).ConfigureAwait(false);
        var result = BuildStates(BloatwareService.RecommendedApps, ids, complete, titles);
        lock (Gate)
        {
            if (generation == _generation && epoch == GearWinCore.SoftwareEpoch)
            { _cached = result; _cachedAt = Environment.TickCount64; _cachedSoftwareEpoch = epoch; }
        }
        return new Observation(result, generation, epoch);
    }

    internal static IReadOnlyDictionary<string, bool?> BuildStates(IEnumerable<RecommendedApp> apps,
        HashSet<string> ids, bool complete, IReadOnlyList<string> titles) =>
        apps.ToDictionary(a => a.WingetId,
            a => ids.Contains(a.WingetId) || titles.Any(t => AppIconService.MatchesInstalledTitle(t, a.Title))
                ? (bool?)true : complete ? false : null, StringComparer.OrdinalIgnoreCase);

    internal static (HashSet<string> Ids, bool Complete) ParseInventory(string output, bool success)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!success) return (ids, false);
        var lines = Regex.Replace(output, @"\x1B\[[0-9;]*[a-zA-Z]", "").Split('\n')
            .Select(l => l.TrimEnd('\r')).ToArray();
        // Fail closed on localized or malformed tables rather than guessing column positions.
        var header = Array.FindIndex(lines, l => Regex.IsMatch(l, @"^\s*Name\s+Id\s+Version(?:\s|$)"));
        if (header < 0 || header + 1 >= lines.Length ||
            !Regex.IsMatch(lines[header + 1], @"^\s*-{3,}\s*$")) return (ids, false);
        var idStart = lines[header].IndexOf("Id", StringComparison.Ordinal);
        var versionStart = lines[header].IndexOf("Version", StringComparison.Ordinal);
        if (idStart < 0 || versionStart <= idStart) return (ids, false);
        bool complete = true;
        for (int i = header + 2; i < lines.Length; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (line.Length <= idStart) { complete = false; continue; }
            var id = line.Substring(idStart, Math.Min(versionStart - idStart, line.Length - idStart)).Trim();
            if (id.Length == 0 || id.Contains('…') || id.EndsWith("...", StringComparison.Ordinal))
            { complete = false; continue; }
            ids.Add(id);
        }
        return (ids, complete);
    }
}
