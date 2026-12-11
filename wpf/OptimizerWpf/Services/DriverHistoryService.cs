using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace OptimizerWpf.Services
{
    public sealed record DriverHistoryEntry(DateTime Time, string Title, string Source, string Result);

    // 6.9.0 - ιστορικό εγκαταστάσεων οδηγών από την εφαρμογή (τελευταίες 100): πότε, ποιος οδηγός, από ποια πηγή, αποτέλεσμα.
    public static class DriverHistoryService
    {
        public const int MaxEntries = 100;
        private static readonly object Gate = new();

        private static string DefaultPath() => Path.Combine(OncePerVersionStore.AppDataDir(), "driver-history.json");

        public static List<DriverHistoryEntry> Load(string? path = null) =>
            TryLoad(out var rows, path) ? rows : new();

        internal static bool TryLoad(out List<DriverHistoryEntry> rows, string? path = null)
        {
            try
            {
                rows = ReadValidated(path ?? DefaultPath());
                return true;
            }
            catch { rows = new(); return false; }
        }

        public static void Record(string title, string source, string result, string? path = null, DateTime? now = null)
        {
            lock (Gate)
            {
                try
                {
                    path ??= DefaultPath();
                    using var lease = DailyHistoryStorage.TryLease("DriverAndUpdate");
                    if (lease == null) return;
                    var list = ReadValidated(path);
                    list.Add(new DriverHistoryEntry(now ?? DateTime.Now, Clip(title), Clip(source), Clip(result)));
                    if (list.Count > MaxEntries) list = list.Skip(list.Count - MaxEntries).ToList();
                    DailyHistoryStorage.Write(path, list);
                }
                catch { /* το ιστορικό δεν πρέπει ποτέ να εμποδίζει την εγκατάσταση */ }
            }
        }

        private static List<DriverHistoryEntry> ReadValidated(string path)
        {
            var rows = DailyHistoryStorage.Read(path, () => new List<DriverHistoryEntry>());
            if (rows.Count > MaxEntries || rows.Any(r => r == null || r.Title == null || r.Source == null || r.Result == null ||
                r.Title.Length > 200 || r.Source.Length > 200 || r.Result.Length > 200))
                throw new InvalidDataException("Invalid update history; original retained.");
            return rows;
        }

        private static string Clip(string s) => new string(s.Take(200).Select(c => char.IsControl(c) ? ' ' : c).ToArray());
    }
}
