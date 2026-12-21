using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace OptimizerWpf.Services;

// Explicit local save only. Never sample hardware, enumerate processes or
// subscribe to timers. Keep sessions separate, including disk drive scopes.
internal static class IncidentReplayArchive
{
    internal const int MaxSessions = 8;
    private static readonly Guid SessionId = Guid.NewGuid();
    private static readonly string PathName = Path.Combine(OncePerVersionStore.AppDataDir(), "IncidentReplay-v1.json");
    internal sealed record Session(Guid Id, DateTimeOffset SavedUtc, MetricObservation[] Metrics, ProcessObservationBatch[] Batches);
    internal sealed record Document(int Schema, int RetentionDays, Session[] Sessions);
    internal sealed record Readback(Document? Data, bool Available);

    internal static bool ValidRetention(int days) => days is 1 or 7 or 30;
    private static Document Empty() => new(1, 7, Array.Empty<Session>());

    private static bool ValidMetric(MetricObservation? m) => m != null && m.At != default && Enum.IsDefined(m.Metric) &&
        (m.Percent == null || m.Percent is >= 0 and <= 100) &&
        (m.Metric == IncidentMetric.DiskCapacity ? m.Scope is { Length: > 0 and <= 64 } : m.Scope == null);

    private static bool ValidBatch(ProcessObservationBatch? b) => b != null && b.At != default &&
        b.Processes is { Count: <= IncidentObservationHistory.TopProcesses } &&
        b.Processes.All(p => p != null && p.Pid >= 0 && p.Name is { Length: > 0 and <= 128 } &&
            double.IsFinite(p.WorkingSetMb) && p.WorkingSetMb >= 0);

    private static void Validate(Document data)
    {
        if (data.Schema != 1 || !ValidRetention(data.RetentionDays) || data.Sessions is not { Length: <= MaxSessions } ||
            data.Sessions.Any(s => s == null || s.Id == Guid.Empty || s.SavedUtc == default ||
                s.Metrics is not { Length: <= 4 * IncidentObservationHistory.MetricCapacity } ||
                s.Batches is not { Length: <= IncidentObservationHistory.ProcessCapacity } ||
                s.Metrics.Any(m => !ValidMetric(m) || m.At > s.SavedUtc) ||
                s.Metrics.GroupBy(m => m.Metric).Any(g => g.Count() > IncidentObservationHistory.MetricCapacity) ||
                s.Batches.Any(b => !ValidBatch(b) || b.At > s.SavedUtc)) ||
            data.Sessions.Select(s => s.Id).Distinct().Count() != data.Sessions.Length)
            throw new InvalidDataException("Invalid incident archive; original retained.");
    }

    private static Document Read(string path)
    {
        var data = DailyHistoryStorage.Read(path, Empty);
        Validate(data);
        return data;
    }

    // Filter on read without rewriting files. A subsequent explicit save
    // prunes expired observations physically. Future/clock-skew rows are excluded.
    internal static Document Retain(Document data, DateTimeOffset now, int days)
    {
        if (!ValidRetention(days)) throw new ArgumentOutOfRangeException(nameof(days));
        bool InRange(DateTimeOffset t) => t <= now && now - t <= TimeSpan.FromDays(days);
        var sessions = data.Sessions.Where(s => s.SavedUtc <= now).Select(s => s with
        {
            Metrics = s.Metrics.Where(m => InRange(m.At)).ToArray(),
            Batches = s.Batches.Where(b => InRange(b.At)).ToArray()
        }).Where(s => s.Metrics.Length > 0 || s.Batches.Length > 0)
          .OrderByDescending(s => s.SavedUtc).ThenBy(s => s.Id).Take(MaxSessions).ToArray();
        return new(1, days, sessions);
    }

    internal static Readback Load(DateTimeOffset now)
    {
        try
        {
            var data = Read(PathName);
            return new(Retain(data, now, data.RetentionDays), true);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("Incident archive unavailable: " + ex.GetType().Name);
            return new(null, false);
        }
    }

    internal static Document Save(IncidentObservationHistory.Snapshot snapshot, int days, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var lease = DailyHistoryStorage.TryLease("IncidentReplayV1")
            ?? throw new IOException("Incident archive is busy.");
        return SaveUnderLease(PathName, SessionId, snapshot, days, DateTimeOffset.UtcNow, ct);
    }

    internal static Document SaveUnderLease(string path, Guid id, IncidentObservationHistory.Snapshot snapshot,
        int days, DateTimeOffset now, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (id == Guid.Empty || !ValidRetention(days)) throw new ArgumentException("Invalid archive selection.");
        var original = Read(path);
        // Increasing the window cannot revive rows already expired under
        // the previously saved policy, even if they had not been pruned on disk.
        var data = Retain(Retain(original, now, original.RetentionDays), now, days);
        var old = data.Sessions.SingleOrDefault(s => s.Id == id);
        // Existing ring buffers determine the maximum per session. Distinct
        // samples preserve uncertainty if conflicting values share a timestamp.
        var metrics = (old?.Metrics ?? Array.Empty<MetricObservation>()).Concat(snapshot.Metrics)
            .Where(m => ValidMetric(m) && m.At <= now && now - m.At <= TimeSpan.FromDays(days)).Distinct()
            .GroupBy(m => m.Metric).SelectMany(g => g.OrderBy(m => m.At).TakeLast(IncidentObservationHistory.MetricCapacity))
            .OrderBy(m => m.At).ToArray();
        var batches = (old?.Batches ?? Array.Empty<ProcessObservationBatch>()).Concat(snapshot.ProcessBatches)
            .Where(b => ValidBatch(b) && b.At <= now && now - b.At <= TimeSpan.FromDays(days))
            .GroupBy(b => b.At).Where(g => g.All(b => b.Processes.SequenceEqual(g.First().Processes)))
            .Select(g => g.First()).OrderBy(b => b.At).TakeLast(IncidentObservationHistory.ProcessCapacity).ToArray();
        var next = Retain(new(1, days, data.Sessions.Where(s => s.Id != id)
            .Append(new Session(id, now.ToUniversalTime(), metrics, batches)).ToArray()), now, days);
        Validate(next);
        ct.ThrowIfCancellationRequested();
        DailyHistoryStorage.Write(path, next);
        return next;
    }

    internal static (IncidentEvidence Evidence, bool Archived) Replay(IncidentObservationHistory.Snapshot live,
        Document? data, DateTimeOffset eventAt)
    {
        var current = live.Before(eventAt);
        if (current.Metrics.Count != 0 || current.Processes != null || data == null) return (current, false);
        // Choose one session with the closest retained sample. Do not mix
        // metrics or process batches across sessions or infer device continuity.
        var candidates = data.Sessions.Select(s => new IncidentObservationHistory.Snapshot(s.Metrics, s.Batches).Before(eventAt))
            .Where(e => e.Metrics.Count != 0 || e.Processes != null)
            .Select(e => (Evidence: e, Latest: e.Metrics.Select(m => m.At)
                .Append(e.Processes?.At ?? DateTimeOffset.MinValue).Max()))
            .OrderByDescending(e => e.Latest).ToArray();
        if (candidates.Length == 0 || candidates.Length > 1 && candidates[0].Latest == candidates[1].Latest)
            return (current, false);
        return (candidates[0].Evidence, true);
    }
}
