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
    internal sealed record Document(int Schema, int RetentionDays, Session[] Sessions)
    {
        // Additive schema-1 field. Old archives without a floor remain readable.
        // Persist the admitted lower bound so a still-live ring buffer cannot
        // silently restore expired/cleared observations after extending retention.
        public DateTimeOffset? EarliestAllowedUtc { get; init; }
    }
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
            (data.EarliestAllowedUtc is { } floor && (floor == default || floor.Offset != TimeSpan.Zero)) ||
            data.Sessions.Any(s => s == null || s.Id == Guid.Empty || s.SavedUtc == default ||
                s.Metrics is not { Length: <= 4 * IncidentObservationHistory.MetricCapacity } ||
                s.Batches is not { Length: <= IncidentObservationHistory.ProcessCapacity } ||
                s.Metrics.Any(m => !ValidMetric(m) || m.At > s.SavedUtc || m.At < data.EarliestAllowedUtc) ||
                s.Metrics.GroupBy(m => m.Metric).Any(g => g.Count() > IncidentObservationHistory.MetricCapacity) ||
                s.Batches.Any(b => !ValidBatch(b) || b.At > s.SavedUtc || b.At < data.EarliestAllowedUtc)) ||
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
        bool InRange(DateTimeOffset t) => t <= now && now - t <= TimeSpan.FromDays(days) &&
            (data.EarliestAllowedUtc == null || t >= data.EarliestAllowedUtc.Value);
        var sessions = data.Sessions.Where(s => s.SavedUtc <= now).Select(s => s with
        {
            Metrics = s.Metrics.Where(m => InRange(m.At)).ToArray(),
            Batches = s.Batches.Where(b => InRange(b.At)).ToArray()
        }).Where(s => s.Metrics.Length > 0 || s.Batches.Length > 0)
          .OrderByDescending(s => s.SavedUtc).ThenBy(s => s.Id).Take(MaxSessions).ToArray();
        return data with { RetentionDays = days, Sessions = sessions };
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
        now = now.ToUniversalTime();
        bool hadArchive = File.Exists(path);
        var original = Read(path);
        DateTimeOffset floor = now.AddDays(-days);
        if (hadArchive)
        {
            var previousCutoff = now.AddDays(-original.RetentionDays);
            if (previousCutoff > floor) floor = previousCutoff;
        }
        if (original.EarliestAllowedUtc is { } previousFloor && previousFloor > floor) floor = previousFloor;
        // Apply the persisted lower bound to both stored rows and live rows.
        // Extending retention does not revive data from the in-memory ring.
        var data = Retain(original with { EarliestAllowedUtc = floor }, now, days);
        var old = data.Sessions.SingleOrDefault(s => s.Id == id);
        // Existing ring buffers determine the maximum per session. Distinct
        // samples preserve uncertainty if conflicting values share a timestamp.
        var metrics = (old?.Metrics ?? Array.Empty<MetricObservation>()).Concat(snapshot.Metrics)
            .Where(m => ValidMetric(m) && m.At <= now && m.At >= floor).Distinct()
            .GroupBy(m => m.Metric).SelectMany(g => g.OrderBy(m => m.At).TakeLast(IncidentObservationHistory.MetricCapacity))
            .OrderBy(m => m.At).ToArray();
        var batches = (old?.Batches ?? Array.Empty<ProcessObservationBatch>()).Concat(snapshot.ProcessBatches)
            .Where(b => ValidBatch(b) && b.At <= now && b.At >= floor)
            .GroupBy(b => b.At).Where(g => g.All(b => b.Processes.SequenceEqual(g.First().Processes)))
            .Select(g => g.First()).OrderBy(b => b.At).TakeLast(IncidentObservationHistory.ProcessCapacity).ToArray();
        var next = Retain(data with { Sessions = data.Sessions.Where(s => s.Id != id)
            .Append(new Session(id, now, metrics, batches)).ToArray() }, now, days);
        Validate(next);
        ct.ThrowIfCancellationRequested();
        DailyHistoryStorage.Write(path, next);
        return next;
    }

    internal static Document Clear(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var lease = DailyHistoryStorage.TryLease("IncidentReplayV1")
            ?? throw new IOException("Incident archive is busy.");
        return ClearUnderLease(PathName, DateTimeOffset.UtcNow, ct);
    }

    // Explicit user action only. Replace a valid archive atomically, retaining
    // policy and cutoff; do not remove other files or claim forensic erasure.
    internal static Document ClearUnderLease(string path, DateTimeOffset now, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var original = Read(path);
        now = now.ToUniversalTime();
        var floor = original.EarliestAllowedUtc is { } prior && prior > now ? prior : now;
        var cleared = new Document(1, original.RetentionDays, Array.Empty<Session>()) { EarliestAllowedUtc = floor };
        Validate(cleared);
        ct.ThrowIfCancellationRequested();
        DailyHistoryStorage.Write(path, cleared);
        return cleared;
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
