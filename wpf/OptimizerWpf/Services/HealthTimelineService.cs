using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    public enum TimelineKind { Bsod, Unexpected, AppCrash, Install, Driver }

    public sealed record TimelineEntry(DateTime Time, TimelineKind Kind, string Text)
    {
        public bool IsProblem => Kind is TimelineKind.Bsod or TimelineKind.Unexpected or TimelineKind.AppCrash;
        // Για προβλήματα: η πιο πρόσφατη εγκατάσταση/driver που προηγήθηκε μέσα στο παράθυρο συσχέτισης.
        public TimelineEntry? Suspect { get; init; }
    }

    public sealed record TimelineSnapshot(IReadOnlyList<TimelineEntry> Entries, bool SystemAvailable, bool ApplicationAvailable)
    {
        public bool LimitReached { get; init; }
        public bool Complete => SystemAvailable && ApplicationAvailable && !LimitReached;
    }
    public sealed record TimelineDay(DateTime Day, int Count, int Problems);

    // REQ-590-04 - χρονολόγιο υγείας: crashes/BSOD/απρόσμενοι τερματισμοί (Event Log) συσχετισμένα με πρόσφατες
    // εγκαταστάσεις εφαρμογών/drivers. Μόνο ανάγνωση τοπικών logs - τίποτα δεν στέλνεται και τίποτα δεν αλλάζει.
    public static class HealthTimelineService
    {
        public static readonly TimeSpan CorrelationWindow = TimeSpan.FromHours(48);

        // Καθαρή λογική (testable): συνδέει κάθε πρόβλημα με την πιο πρόσφατη εγκατάσταση που προηγήθηκε εντός του παραθύρου.
        public static List<TimelineEntry> Correlate(IEnumerable<TimelineEntry> events, TimeSpan? window = null)
        {
            var win = window ?? CorrelationWindow;
            var all = events.Where(e => e.Time != DateTime.MinValue).Select(e => e with { Suspect = null }).OrderByDescending(e => e.Time).ToList();
            var installs = all.Where(e => !e.IsProblem).ToList();
            var result = new List<TimelineEntry>(all.Count);
            foreach (var e in all)
            {
                if (e.IsProblem && e.Kind != TimelineKind.AppCrash)
                {
                    // Multiple distinct installations at the latest timestamp
                    // are ambiguous; never select one as a suspect by list order.
                    var latest = installs.Where(i => i.Time < e.Time && e.Time - i.Time <= win)
                        .GroupBy(i => i.Time).OrderByDescending(g => g.Key).FirstOrDefault();
                    var candidates = latest?.Distinct().Take(2).ToArray();
                    result.Add(candidates is { Length: 1 } ? e with { Suspect = candidates[0] } : e);
                }
                else result.Add(e);
            }
            return result;
        }

        public static IReadOnlyList<TimelineDay> SummarizeDays(IEnumerable<TimelineEntry> entries) =>
            entries.Where(e => e.Time != DateTime.MinValue).GroupBy(e => e.Time.Date).OrderBy(g => g.Key)
                .Select(g => new TimelineDay(g.Key, g.Count(), g.Count(e => e.IsProblem))).ToArray();

        internal static TimelineSnapshot BuildSnapshot(IEnumerable<TimelineEntry> entries, bool systemAvailable,
            bool applicationAvailable, bool sourceLimit, int max)
        {
            max = Math.Clamp(max, 1, 1000);
            var all = Correlate(entries);
            return new TimelineSnapshot(all.Take(max).ToArray(), systemAvailable, applicationAvailable)
            { LimitReached = sourceLimit || all.Count > max };
        }

        public static async Task<List<TimelineEntry>> ScanAsync(int days = 30, int max = 400,
            System.Threading.CancellationToken ct = default) =>
            (await ScanSnapshotAsync(days, max, ct).ConfigureAwait(false)).Entries.ToList();

        public static Task<TimelineSnapshot> ScanSnapshotAsync(int days = 30, int max = 400,
            System.Threading.CancellationToken ct = default) => Task.Run(() =>
        {
            days = Math.Clamp(days, 1, 90);
            max = Math.Clamp(max, 1, 1000);
            var system = new List<TimelineEntry>();
            var application = new List<TimelineEntry>();
            bool systemAvailable = Query("System", "(EventID=41 or EventID=6008 or EventID=1001 or EventID=20001)", days, system, max, ct, out bool systemLimited);
            bool applicationAvailable = Query("Application", "(EventID=1000 or EventID=11707)", days, application, max, ct, out bool applicationLimited);
            ct.ThrowIfCancellationRequested();
            return BuildSnapshot(system.Concat(application), systemAvailable, applicationAvailable, systemLimited || applicationLimited, max);
        }, ct);

        private static bool Query(string log, string idFilter, int days, List<TimelineEntry> into, int max,
            System.Threading.CancellationToken ct, out bool limited)
        {
            limited = false;
            try
            {
                var ms = (long)TimeSpan.FromDays(days).TotalMilliseconds;
                var xpath = $"*[System[{idFilter} and TimeCreated[timediff(@SystemTime) <= {ms}]]]";
                var q = new System.Diagnostics.Eventing.Reader.EventLogQuery(log, System.Diagnostics.Eventing.Reader.PathType.LogName, xpath) { ReverseDirection = true };
                using var reader = new System.Diagnostics.Eventing.Reader.EventLogReader(q);
                for (int examined = 0; examined < max * 4 && into.Count < max * 2; examined++)
                {
                    ct.ThrowIfCancellationRequested();
                    using var ev = reader.ReadEvent();
                    if (ev == null) return true;
                    var entry = Map(ev);
                    if (entry != null) into.Add(entry);
                }
                limited = true;
                return true;
            }
            catch (OperationCanceledException) { throw; }
            catch { return false; }
        }

        private static TimelineEntry? Map(System.Diagnostics.Eventing.Reader.EventRecord ev)
        {
            if (ev.TimeCreated is not DateTime time || time == DateTime.MinValue) return null;
            var provider = ev.ProviderName ?? "";
            string Desc()
            {
                try { var d = ev.FormatDescription() ?? ""; var nl = d.IndexOf('\n'); d = (nl > 0 ? d[..nl] : d).Trim(); return d.Length > 140 ? d[..140] + "…" : d; }
                catch { return ""; }
            }
            switch (ev.Id)
            {
                case 1001 when provider.Contains("WER-SystemErrorReporting", StringComparison.OrdinalIgnoreCase): return new(time, TimelineKind.Bsod, Desc());
                case 41 when provider.Contains("Kernel-Power", StringComparison.OrdinalIgnoreCase): return new(time, TimelineKind.Unexpected, "");
                case 6008 when provider.Equals("EventLog", StringComparison.OrdinalIgnoreCase): return new(time, TimelineKind.Unexpected, "");
                case 1000 when provider.Equals("Application Error", StringComparison.OrdinalIgnoreCase):
                    return new(time, TimelineKind.AppCrash, ev.Properties.Count > 0 ? ev.Properties[0].Value?.ToString() ?? "" : "");
                case 11707 when provider.Equals("MsiInstaller", StringComparison.OrdinalIgnoreCase): return new(time, TimelineKind.Install, Desc());
                case 20001 when provider.Contains("UserPnp", StringComparison.OrdinalIgnoreCase): return new(time, TimelineKind.Driver, Desc());
                default: return null;
            }
        }
    }
}
