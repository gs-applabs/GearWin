using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

namespace OptimizerWpf.Services;

internal enum ViveMutationOutcome { Applied, Refused, RolledBack, RecoveryRequired }

internal sealed record ViveMutationJournal(int Build, string Plan, ViveFeatureState Target, int Attempted = 0, int CheckpointVersion = 0, string? BuildFingerprint = null)
{
    internal bool IsValid()
    {
        if (Build <= 0 || Plan == null || Plan.Length > 8192 ||
            Target is not (ViveFeatureState.Enabled or ViveFeatureState.Disabled)) return false;
        if (BuildFingerprint != null && !ViveMutationTransaction.ValidFingerprint(BuildFingerprint, Build)) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var lines = Plan.Split('\n');
        if (lines.Length is < 1 or > 128 || Attempted < 0 || Attempted > lines.Length || CheckpointVersion is < 0 or > 1) return false;
        foreach (var line in lines)
        {
            var parts = line.Split(':');
            if (parts.Length != 3 || parts[0] is not ("runtime" or "boot") ||
                !ViveToolService.ValidId(parts[1]) || ViveCandidateCatalog.IsUncertified(parts[1]) ||
                parts[2] is not ("Enabled" or "Disabled" or "NotFound") ||
                !seen.Add(parts[0] + ":" + parts[1])) return false;
        }
        return true;
    }
}

internal static class ViveMutationTransaction
{
    private sealed record Step(string Store, string Id, ViveFeatureState Original);
    private const string Banner = "ViVeTool v0.3.4 - Windows feature configuration tool";

    // ID-specific queries return only the highest priority. Only a complete
    // v0.3.4 user-store enumeration proves absence; reject unfamiliar output.
    internal static IReadOnlyDictionary<string, ViveFeatureState>? ParseUserStore(string? output)
    {
        if (string.IsNullOrWhiteSpace(output)) return null;
        var lines = output.Split('\n').Select(l => l.Trim()).Where(l => l.Length != 0).ToArray();
        if (lines.Length == 0 || lines[0] != Banner) return null;
        var result = new Dictionary<string, ViveFeatureState>(StringComparer.Ordinal);
        int i = 1;
        while (i < lines.Length)
        {
            var header = Regex.Match(lines[i++], @"^\[([0-9]+)\](?:\s+\(.+\))?$");
            if (!header.Success || !uint.TryParse(header.Groups[1].Value, out var numericId) ||
                numericId == 0 || header.Groups[1].Value != numericId.ToString(System.Globalization.CultureInfo.InvariantCulture) || i + 2 >= lines.Length) return null;
            var id = header.Groups[1].Value;
            if (!Regex.IsMatch(lines[i++], @"^Priority\s*:\s*User \(8\)$")) return null;
            var state = lines[i++] switch
            {
                var s when Regex.IsMatch(s, @"^State\s*:\s*Enabled \(2\)$") => ViveFeatureState.Enabled,
                var s when Regex.IsMatch(s, @"^State\s*:\s*Disabled \(1\)$") => ViveFeatureState.Disabled,
                _ => ViveFeatureState.Unknown
            };
            var type = lines[i++];
            if (!Regex.IsMatch(type, @"^Type\s*:\s*(Override \(0\)|Experiment \(1\))$")) return null;
            if (!Regex.IsMatch(type, @"^Type\s*:\s*Override \(0\)$")) state = ViveFeatureState.Unknown;
            while (i < lines.Length && !lines[i].StartsWith("[", StringComparison.Ordinal))
            {
                if (!Regex.IsMatch(lines[i++], @"^(HasSubscriptions|Variant|PayloadKind|Payload)\s*:")) return null;
                state = ViveFeatureState.Unknown;
            }
            if (!result.TryAdd(id, state)) return null;
        }
        return result;
    }

    internal static bool ValidFingerprint(string? fingerprint, int build)
    {
        if (build <= 0 || fingerprint == null || fingerprint.Length > 200) return false;
        var match = Regex.Match(fingerprint, @"\A" + build.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            @":([0-9]{1,10}):[A-Za-z0-9._-]{1,160}\z", RegexOptions.CultureInvariant);
        // UBR is a non-negative Windows DWORD read through the signed Int32
        // registry API. Reject aliases and impossible build fingerprints.
        return match.Success && int.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var ubr) && ubr >= 0 &&
            match.Groups[1].Value == ubr.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    internal static bool MatchesBuild(ViveMutationJournal journal, int build, string? fingerprint) =>
        journal.Build == build && (journal.Attempted == 0 && journal.CheckpointVersion == 1 ||
            journal.BuildFingerprint != null && ValidFingerprint(fingerprint, build) &&
            string.Equals(journal.BuildFingerprint, fingerprint, StringComparison.Ordinal));

    private static ViveFeatureState Read(IReadOnlyDictionary<string, ViveFeatureState>? snapshot, string id) =>
        snapshot == null ? ViveFeatureState.Unknown :
        snapshot.TryGetValue(id, out var state) ? state : ViveFeatureState.NotFound;

    private static bool Simple(ViveFeatureState s) =>
        s is ViveFeatureState.Enabled or ViveFeatureState.Disabled or ViveFeatureState.NotFound;

    internal static async Task<ViveMutationOutcome> RecoverAsync(ViveMutationJournal journal, int currentBuild,
        Func<string, Task<IReadOnlyDictionary<string, ViveFeatureState>?>> query,
        Func<string, string, ViveFeatureState, Task<bool>> write, Action clear, Func<string?>? readFingerprint = null)
    {
        bool Current() => readFingerprint == null
            ? journal.BuildFingerprint == null && journal.Build == currentBuild
            : MatchesBuild(journal, currentBuild, readFingerprint());
        if (!journal.IsValid() || !Current() || (journal.Attempted == 0 && journal.CheckpointVersion != 1))
            return ViveMutationOutcome.RecoveryRequired;
        var steps = journal.Plan.Split('\n').Take(journal.Attempted).Select(line =>
        {
            var p = line.Split(':');
            return new Step(p[0], p[1], Enum.Parse<ViveFeatureState>(p[2]));
        }).ToArray();
        try
        {
            // Validate every admitted member before any recovery write. An
            // incompatible value leaves the entire recovery record untouched.
            foreach (var group in steps.GroupBy(s => s.Store))
            {
                if (!Current()) return ViveMutationOutcome.RecoveryRequired;
                var snapshot = await query(group.Key).ConfigureAwait(false);
                if (!Current() || group.Any(s => { var v = Read(snapshot, s.Id); return v != s.Original && v != journal.Target; }))
                    return ViveMutationOutcome.RecoveryRequired;
            }
            foreach (var step in steps.Reverse())
            {
                if (!Current()) return ViveMutationOutcome.RecoveryRequired;
                var current = Read(await query(step.Store).ConfigureAwait(false), step.Id);
                if (current == step.Original) continue;
                if (current != journal.Target || !Current()) return ViveMutationOutcome.RecoveryRequired;
                await write(step.Store, step.Id, step.Original).ConfigureAwait(false);
                if (Read(await query(step.Store).ConfigureAwait(false), step.Id) != step.Original)
                    return ViveMutationOutcome.RecoveryRequired;
            }
            foreach (var group in steps.GroupBy(s => s.Store))
            {
                var snapshot = await query(group.Key).ConfigureAwait(false);
                if (group.Any(s => Read(snapshot, s.Id) != s.Original))
                    return ViveMutationOutcome.RecoveryRequired;
            }
            if (!Current()) return ViveMutationOutcome.RecoveryRequired;
            clear();
            return ViveMutationOutcome.RolledBack;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("ViVeTool recovery retained: " + ex.GetType().Name);
            return ViveMutationOutcome.RecoveryRequired;
        }
    }

    internal static async Task<ViveMutationOutcome> ExecuteAsync(string[] ids, bool enable,
        Func<string, Task<IReadOnlyDictionary<string, ViveFeatureState>?>> query,
        Func<string, string, ViveFeatureState, Task<bool>> write,
        Action<ViveMutationJournal> save, Action clear, Action<ViveMutationJournal>? checkpoint = null, Func<string?>? readFingerprint = null,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, ViveFeatureState>>? reviewedStores = null)
    {
        if (!ViveFeatureDependencies.Allows(ids, enable))
            return ViveMutationOutcome.Refused;
        int build = Environment.OSVersion.Version.Build;
        string? fingerprint = readFingerprint?.Invoke();
        bool Current() => readFingerprint == null || ValidFingerprint(fingerprint, build) &&
            string.Equals(fingerprint, readFingerprint(), StringComparison.Ordinal);
        if (!Current() || (readFingerprint != null && checkpoint == null)) return ViveMutationOutcome.Refused;
        var target = enable ? ViveFeatureState.Enabled : ViveFeatureState.Disabled;
        var steps = new List<Step>();
        var expected = new Dictionary<(string Store, string Id), ViveFeatureState>();
        foreach (var store in new[] { "runtime", "boot" })
        {
            if (!Current()) return ViveMutationOutcome.Refused;
            var snapshot = await query(store).ConfigureAwait(false);
            if (!Current()) return ViveMutationOutcome.Refused;
            foreach (var id in ids)
            {
                var original = Read(snapshot, id);
                if (!Simple(original) || (reviewedStores != null &&
                    (!reviewedStores.TryGetValue(store, out var reviewed) || Read(reviewed, id) != original)))
                    return ViveMutationOutcome.Refused;
                expected.Add((store, id), original);
                if (original != target) steps.Add(new(store, id, original));
            }
        }
        if (!Current()) return ViveMutationOutcome.Refused;
        // Even a no-op must verify both stores again before claiming success.
        async Task<bool> MatchesExpectedAsync(string store)
        {
            if (!Current()) return false;
            var snapshot = await query(store).ConfigureAwait(false);
            return Current() && ids.All(id => Read(snapshot, id) == expected[(store, id)]);
        }
        if (steps.Count == 0)
            return await MatchesExpectedAsync("runtime").ConfigureAwait(false) &&
                await MatchesExpectedAsync("boot").ConfigureAwait(false) && Current()
                ? ViveMutationOutcome.Applied : ViveMutationOutcome.Refused;
        var journal = new ViveMutationJournal(build,
            string.Join("\n", steps.Select(s => $"{s.Store}:{s.Id}:{s.Original}")), target, CheckpointVersion: 1, BuildFingerprint: fingerprint);
        // A save can fail after a durable rename but before readback.
        // Never start writes when journal persistence is uncertain.
        try { save(journal); }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("ViVeTool journal save uncertain: " + ex.GetType().Name);
            return ViveMutationOutcome.RecoveryRequired;
        }
        var attempted = new List<Step>();
        try
        {
            foreach (var step in steps)
            {
                if (!await MatchesExpectedAsync(step.Store).ConfigureAwait(false))
                    throw new InvalidOperationException("External group configuration or Windows build change.");
                // Persist the admitted prefix BEFORE invoking the external writer.
                // A crash cannot make an unattempted member eligible for recovery.
                // Save may have durably replaced the record before throwing.
                // Preserve it for recovery instead of clearing an uncertain prefix.
                try { checkpoint?.Invoke(journal with { Attempted = attempted.Count + 1 }); }
                catch (Exception ex)
                {
                    System.Diagnostics.Trace.TraceWarning("ViVeTool checkpoint uncertain: " + ex.GetType().Name);
                    return ViveMutationOutcome.RecoveryRequired;
                }
                if (!Current()) return ViveMutationOutcome.RecoveryRequired;
                // The checkpoint can take time. Re-read the exact member before
                // calling the writer; an external value must not be overwritten
                // or treated as our own attempted mutation during rollback.
                bool afterCheckpoint;
                try { afterCheckpoint = await MatchesExpectedAsync(step.Store).ConfigureAwait(false); }
                catch { return ViveMutationOutcome.RecoveryRequired; }
                if (!Current()) return ViveMutationOutcome.RecoveryRequired;
                if (!afterCheckpoint)
                {
                    // We know this step was not written. Durably remove it from
                    // the admitted prefix before rolling back earlier members.
                    try { checkpoint?.Invoke(journal with { Attempted = attempted.Count }); }
                    catch { return ViveMutationOutcome.RecoveryRequired; }
                    throw new InvalidOperationException("External configuration changed after checkpoint.");
                }
                attempted.Add(step);
                if (!Current()) return ViveMutationOutcome.RecoveryRequired;
                if (!await write(step.Store, step.Id, target).ConfigureAwait(false))
                    throw new InvalidOperationException("Mutation not verified.");
                expected[(step.Store, step.Id)] = target;
                if (!await MatchesExpectedAsync(step.Store).ConfigureAwait(false))
                    throw new InvalidOperationException("Group mutation readback not verified.");
            }
            foreach (var store in new[] { "runtime", "boot" })
            {
                if (!await MatchesExpectedAsync(store).ConfigureAwait(false))
                    throw new InvalidOperationException("Final group readback differs.");
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("ViVeTool transaction failed: " + ex.GetType().Name);
            if (!Current()) return ViveMutationOutcome.RecoveryRequired;
            bool restored = true;
            foreach (var step in attempted.AsEnumerable().Reverse())
            {
                try
                {
                    if (!Current()) return ViveMutationOutcome.RecoveryRequired;
                    var current = Read(await query(step.Store).ConfigureAwait(false), step.Id);
                    if (current == step.Original) continue;
                    if (current != target) { restored = false; continue; }
                    if (!Current()) return ViveMutationOutcome.RecoveryRequired;
                    await write(step.Store, step.Id, step.Original).ConfigureAwait(false);
                    if (Read(await query(step.Store).ConfigureAwait(false), step.Id) != step.Original) restored = false;
                }
                catch (Exception failure)
                {
                    System.Diagnostics.Trace.TraceWarning("ViVeTool rollback not verified: " + failure.GetType().Name);
                    restored = false;
                }
            }
            // Read all attempted members again before discarding recovery evidence.
            foreach (var group in attempted.GroupBy(s => s.Store))
            {
                try
                {
                    var snapshot = await query(group.Key).ConfigureAwait(false);
                    if (group.Any(step => Read(snapshot, step.Id) != step.Original)) restored = false;
                }
                catch { restored = false; }
            }
            if (!restored || !Current()) return ViveMutationOutcome.RecoveryRequired;
            if (!TryClear(clear)) return ViveMutationOutcome.RecoveryRequired;
            return attempted.Count == 0 ? ViveMutationOutcome.Refused : ViveMutationOutcome.RolledBack;
        }
        if (!Current()) return ViveMutationOutcome.RecoveryRequired;
        return TryClear(clear) ? ViveMutationOutcome.Applied : ViveMutationOutcome.RecoveryRequired;
    }

    private static bool TryClear(Action clear)
    {
        try { clear(); return true; }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("ViVeTool journal cleanup uncertain: " + ex.GetType().Name);
            return false;
        }
    }
}
