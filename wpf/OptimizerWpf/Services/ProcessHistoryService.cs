using System.Collections.Generic;
using System.Linq;

namespace OptimizerWpf.Services
{
    // ΝΕΟ - roadmap "Ιστορικό χρήσης πόρων" - απλό, στη μνήμη (ΟΧΙ persisted σε δίσκο - δεν χρειάζεται
    // να επιβιώνει σε επανεκκίνηση, μόνο "στον χρόνο μέσα σε αυτή τη συνεδρία" όπως ζητά το roadmap
    // item) ιστορικό μνήμης ανά όνομα διεργασίας, ενημερώνεται σε κάθε "Ανανέωση" της λίστας
    // Διεργασιών (SystemView) - static ώστε να επιβιώνει σε αλλαγές καρτέλας (κάθε SystemView instance
    // είναι καινούριο, βλ. ήδη καθιερωμένη σύμβαση "νέο view ανά επίσκεψη καρτέλας" αλλού στο project).
    public static class ProcessHistoryService
    {
        private const int MaxSamples = 20;
        internal const int MaxProcesses = 512;
        internal static int Budget(PerformanceTier tier) => tier switch
        {
            PerformanceTier.Low => 128,
            PerformanceTier.Balanced => 256,
            _ => MaxProcesses
        };
        private static readonly State Shared = new(() => Budget(PerformanceProfileService.Current.Tier));
        static ProcessHistoryService() => PerformanceProfileService.Changed += Shared.Trim;
        internal static int TrackedCount => Shared.TrackedCount;
        public static void RecordSample(string processName, double workingSetMb) => Shared.RecordSample(processName, workingSetMb);
        public static string GetSparkline(string processName) => Shared.GetSparkline(processName);

        internal sealed class State
        {
        private readonly System.Func<int> _budget;
        internal State(System.Func<int> budget) => _budget = budget;
        private readonly object Gate = new();
        private readonly LinkedList<string> Recency = new();
        private readonly Dictionary<string, (List<double> Samples, LinkedListNode<string> Node)> History = new(System.StringComparer.OrdinalIgnoreCase);
        internal int TrackedCount { get { lock (Gate) return History.Count; } }

        internal void RecordSample(string processName, double workingSetMb)
        {
            if (string.IsNullOrWhiteSpace(processName) || !double.IsFinite(workingSetMb) || workingSetMb < 0) return;
            lock (Gate)
            {
                if (!History.TryGetValue(processName, out var item))
                {
                    TrimTo(System.Math.Clamp(_budget(), 1, MaxProcesses) - 1);
                    item = (new List<double>(MaxSamples), Recency.AddLast(processName));
                    History.Add(processName, item);
                }
                else { Recency.Remove(item.Node); Recency.AddLast(item.Node); }
                if (item.Samples.Count >= MaxSamples) item.Samples.RemoveAt(0);
                item.Samples.Add(workingSetMb);
                TrimTo(System.Math.Clamp(_budget(), 1, MaxProcesses));
            }
        }

        internal void Trim()
        {
            lock (Gate) TrimTo(System.Math.Clamp(_budget(), 1, MaxProcesses));
        }

        private void TrimTo(int limit)
        {
            while (History.Count > limit && Recency.First is { } oldest)
            {
                History.Remove(oldest.Value);
                Recency.RemoveFirst();
            }
        }

        // Unicode block sparkline (▁▂▃▄▅▆▇█) - καμία εξάρτηση σε γραφική βιβλιοθήκη, διαβάζεται
        // απευθείας μέσα σε ένα απλό TextBlock δίπλα στο τρέχον MB της κάθε διεργασίας.
        private static readonly char[] Blocks = { '▁', '▂', '▃', '▄', '▅', '▆', '▇', '█' };

        internal string GetSparkline(string processName)
        {
            double[] list;
            lock (Gate)
            {
                if (!History.TryGetValue(processName, out var item) || item.Samples.Count < 2) return "";
                list = item.Samples.ToArray();
            }
            var min = list.Min(); var max = list.Max();
            if (max - min < 0.01) return new string(Blocks[3], list.Length);
            return new string(list.Select(v => Blocks[System.Math.Clamp((int)((v - min) / (max - min) * (Blocks.Length - 1)), 0, Blocks.Length - 1)]).ToArray());
        }
        }
    }
}
