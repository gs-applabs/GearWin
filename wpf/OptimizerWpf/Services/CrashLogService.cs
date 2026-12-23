using System;
using System.IO;
using System.Linq;

namespace OptimizerWpf.Services
{
    // Έλεγχος ορθής λειτουργίας: ΜΟΝΟ το DispatcherUnhandledException (UI νήμα) ήταν καταχωρημένο. Εξαίρεση σε νήμα
    // παρασκηνίου (Task.Run, timer, thread pool) τερμάτιζε την εφαρμογή ΣΙΩΠΗΛΑ χωρίς κανένα ίχνος, κάτι που
    // έκανε αδύνατη τη διάγνωση "η εφαρμογή έκλεισε μόνη της". Τώρα καταγράφονται (με όριο μεγέθους) στο
    // %LocalAppData%\OptimizerWpf\crash.log. Η καταγραφή δεν αλλάζει τη συμπεριφορά (δεν "καταπίνει" crash).
    // A timer that throws the same exception every second must not fill the log, but a
    // different error arriving right after another must still be recorded.
    internal sealed class RepeatedErrorFilter
    {
        private const int Limit = 32;
        private static readonly TimeSpan Window = TimeSpan.FromSeconds(30);
        private readonly System.Collections.Generic.Dictionary<string, DateTime> _seen = new(StringComparer.Ordinal);

        internal bool ShouldLog(Exception error, DateTime nowUtc)
        {
            var key = error.GetType().FullName + "|" + error.Message + "|" + error.StackTrace;
            if (_seen.TryGetValue(key, out var last) && nowUtc - last < Window) return false;
            if (_seen.Count >= Limit) _seen.Clear();
            _seen[key] = nowUtc;
            return true;
        }
    }

    public static class CrashLogService
    {
        private static readonly string LogPath = Path.Combine(OncePerVersionStore.AppDataDir(), "crash.log");
        private static readonly object Lock = new();

        public static void Install()
        {
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                Write(e.IsTerminating ? "FATAL (background thread)" : "Unhandled (non-fatal)", e.ExceptionObject as Exception);
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) =>
                Write("Unobserved task exception", e.Exception);
        }

        public static void Write(string kind, Exception? ex)
        {
            try
            {
                lock (Lock)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                    if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 256 * 1024)
                    {
                        var all = File.ReadAllLines(LogPath);
                        File.WriteAllLines(LogPath, all.Skip(all.Length / 2));
                    }
                    File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {kind}: {ex}{Environment.NewLine}");
                }
            }
            catch { /* η καταγραφή δεν πρέπει ποτέ να προκαλέσει νέο σφάλμα */ }
        }
    }
}
