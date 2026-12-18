using System;
using System.Collections.Generic;
using System.Linq;

namespace OptimizerWpf.Services
{
    // One session-only history of owned active operations. Do not retain the
    // localized aggregate status string, idle completion or view delegates.
    public static class ActionLogService
    {
        private const int MaxEntries = 500;
        internal const int MaxMessageChars = 2048;
        internal static string BoundMessage(string message) => message.Length <= MaxMessageChars ? message : message[..(MaxMessageChars - 1)] + "…";
        private static readonly object Lock = new();
        private sealed record HistoryRow(DateTime Timestamp, StatusService.ActivityLabel[] Labels)
        {
            internal string Display => $"[{Timestamp:HH:mm:ss}] {RenderLabels(Labels)}";
        }
        private static readonly List<HistoryRow> _entries = new();
        private static StatusService.ActivityLabel[]? _lastLabels;
        private static int _refreshQueued;
        internal static string RenderLabels(IEnumerable<StatusService.ActivityLabel> labels) =>
            BoundMessage(string.Join("  •  ", labels.Select(x => x.Display).Distinct()));
        internal static bool SameLabels(IReadOnlyList<StatusService.ActivityLabel> a, IReadOnlyList<StatusService.ActivityLabel> b) =>
            a.Count == b.Count && a.Zip(b, (x, y) => x.Equivalent(y)).All(equal => equal);
        public static IReadOnlyList<string> Entries
        {
            get { lock (Lock) return _entries.Select(x => x.Display).ToArray(); }
        }

        internal static IReadOnlyList<string> RecentEntries(int count)
        {
            lock (Lock)
            {
                int length = Math.Clamp(count, 0, _entries.Count);
                var snapshot = new string[length];
                for (int i = 0; i < length; i++) snapshot[i] = _entries[_entries.Count - 1 - i].Display;
                return snapshot;
            }
        }

        internal static IReadOnlyList<string> RecentSnapshot(IReadOnlyList<string> entries, int count)
        {
            int length = Math.Clamp(count, 0, entries.Count);
            var snapshot = new string[length];
            for (int i = 0; i < length; i++) snapshot[i] = entries[entries.Count - 1 - i];
            return snapshot;
        }
        public static event Action? Changed;

        static ActionLogService()
        {
            StatusService.Changed += (_, _) =>
            {
                var labels = StatusService.CaptureActivityHistory();
                lock (Lock)
                {
                    if (labels.Length == 0) { _lastLabels = null; return; }
                    if (_lastLabels != null && SameLabels(_lastLabels, labels)) return;
                    _lastLabels = labels;
                    _entries.Add(new HistoryRow(DateTime.Now, labels));
                    if (_entries.Count > MaxEntries) _entries.RemoveRange(0, _entries.Count - MaxEntries);
                }
                QueueRefresh();
            };
            // Language change redraws existing immutable catalog entries; it
            // never appends a duplicate historical action.
            LanguageService.Changed += QueueRefresh;
        }

        private static void QueueRefresh()
        {
            if (Changed == null) return;
            var d = System.Windows.Application.Current?.Dispatcher;
            if (d == null) { Changed?.Invoke(); return; }
            if (d.HasShutdownStarted || d.HasShutdownFinished) return;
            if (System.Threading.Interlocked.Exchange(ref _refreshQueued, 1) != 0) return;
            d.BeginInvoke(new Action(() =>
            {
                System.Threading.Interlocked.Exchange(ref _refreshQueued, 0);
                Changed?.Invoke();
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        public static void EnsureStarted() { }
    }
}
