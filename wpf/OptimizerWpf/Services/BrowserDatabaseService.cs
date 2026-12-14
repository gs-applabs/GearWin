using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

internal sealed record BrowserDatabase(string Browser, string ProcessName, string Path, long Bytes);

internal enum CompactState { Compacted, InUse, Unsupported }

internal sealed record CompactResult(CompactState State, long BytesSaved);

// Rewrites a browser's own SQLite databases without their free pages (VACUUM). No row is
// deleted. It runs only with the browser closed, on files that pass an integrity check, and
// uses the SQLite that ships with Windows.
internal static class BrowserDatabaseService
{
    private const long MaxBytes = 512L * 1024 * 1024;
    private const int MaxDatabases = 400;

    private static readonly string[] ChromiumFiles =
        { "History", "Cookies", @"Network\Cookies", "Web Data", "Favicons", "Top Sites", "Shortcuts" };
    private static readonly string[] FirefoxFiles =
        { "places.sqlite", "cookies.sqlite", "favicons.sqlite", "formhistory.sqlite", "permissions.sqlite" };

    internal static IReadOnlyList<BrowserDatabase> Find(string localAppData, string appData)
    {
        var browsers = new (string Name, string Process, string Root, bool Firefox)[]
        {
            ("Google Chrome", "chrome", Path.Combine(localAppData, "Google", "Chrome", "User Data"), false),
            ("Microsoft Edge", "msedge", Path.Combine(localAppData, "Microsoft", "Edge", "User Data"), false),
            ("Brave", "brave", Path.Combine(localAppData, "BraveSoftware", "Brave-Browser", "User Data"), false),
            ("Vivaldi", "vivaldi", Path.Combine(localAppData, "Vivaldi", "User Data"), false),
            ("Mozilla Firefox", "firefox", Path.Combine(appData, "Mozilla", "Firefox", "Profiles"), true),
        };
        var result = new List<BrowserDatabase>();
        foreach (var browser in browsers)
        {
            if (!MaintenancePaths.IsOrdinaryLocalPath(browser.Root) || !Directory.Exists(browser.Root)) continue;
            string[] profiles;
            try { profiles = Directory.GetDirectories(browser.Root); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            foreach (var profile in profiles)
            {
                var name = Path.GetFileName(profile);
                if (!browser.Firefox && name != "Default" && !name.StartsWith("Profile ", StringComparison.Ordinal)) continue;
                foreach (var file in browser.Firefox ? FirefoxFiles : ChromiumFiles)
                {
                    var path = Path.Combine(profile, file);
                    // Listing never opens a file: a database held by its browser or refused to
                    // this process is still listed, and compacting reports what happened.
                    if (result.Count < MaxDatabases && Size(path) is { } bytes)
                        result.Add(new(browser.Name, browser.Process, path, bytes));
                }
            }
        }
        return result;
    }

    private static long? Size(string path)
    {
        try
        {
            if (!File.Exists(path) || !MaintenancePaths.IsOrdinaryLocalPath(path)) return null;
            long length = new FileInfo(path).Length;
            return length is < 100 or > MaxBytes ? null : length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static long? IsCandidate(string path)
    {
        try
        {
            if (Size(path) is not { } length) return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> header = stackalloc byte[16];
            stream.ReadExactly(header);
            return header.SequenceEqual("SQLite format 3\0"u8) ? length : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static bool IsRunning(string processName)
    {
        var processes = Process.GetProcessesByName(processName);
        foreach (var process in processes) process.Dispose();
        return processes.Length > 0;
    }

    internal static CompactResult Compact(BrowserDatabase database, Func<string, bool> running)
    {
        if (running(database.ProcessName)) return new(CompactState.InUse, 0);
        if (IsCandidate(database.Path) is not { } before) return new(CompactState.Unsupported, 0);
        var state = Vacuum(database.Path);
        long saved = state == CompactState.Compacted ? Math.Max(0, before - new FileInfo(database.Path).Length) : 0;
        return new(state, saved);
    }

    private static CompactState Vacuum(string path)
    {
        // READWRITE (never create) and NOFOLLOW (refuse a link swapped in after the checks).
        int code = sqlite3_open_v2(Utf8(path), out var db, 0x00000002 | 0x01000000, IntPtr.Zero);
        try
        {
            if (code != 0) return Classify(code);
            // The file is writable by any program of the user: its schema is not trusted.
            foreach (var sql in new[] { "PRAGMA trusted_schema=OFF", "PRAGMA temp_store=MEMORY", "PRAGMA locking_mode=EXCLUSIVE" })
                if ((code = Execute(db, sql, out _)) != 0) return Classify(code);
            if ((code = Execute(db, "PRAGMA quick_check(1)", out var check)) != 0) return Classify(code);
            if (check != "ok") return CompactState.Unsupported;
            if ((code = Execute(db, "VACUUM", out _)) != 0) return Classify(code);
            code = Execute(db, "PRAGMA wal_checkpoint(TRUNCATE)", out _);
            return code == 0 ? CompactState.Compacted : Classify(code);
        }
        finally { if (db != IntPtr.Zero) _ = sqlite3_close_v2(db); }
    }

    // SQLITE_BUSY and SQLITE_LOCKED mean another program holds the database.
    private static CompactState Classify(int code) => (code & 0xff) is 5 or 6 ? CompactState.InUse : CompactState.Unsupported;

    // Runs one statement to completion and returns the first column of its first row.
    internal static int Execute(IntPtr db, string sql, out string? first)
    {
        first = null;
        int code = sqlite3_prepare_v2(db, Utf8(sql), -1, out var statement, IntPtr.Zero);
        if (code != 0) return code;
        bool any = false;
        while ((code = sqlite3_step(statement)) == 100)
        {
            if (any) continue;
            any = true;
            first = Marshal.PtrToStringUTF8(sqlite3_column_text(statement, 0));
        }
        int final = sqlite3_finalize(statement);
        return code == 101 ? final : code;
    }

    internal static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + "\0");

    internal static Task<IReadOnlyList<BrowserDatabase>> ScanAsync(CancellationToken ct = default) =>
        GearWinCore.RunAsync(CoreWork.CleanupScan, () => Task.Run(() => Find(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)), ct), ct: ct);

    internal static async Task<(int Compacted, int InUse, int Unsupported, long Saved)> CompactAllAsync(
        IReadOnlyList<BrowserDatabase> databases)
    {
        var results = new List<CompactResult>();
        await QuickCleanService.RunExclusiveAsync(() =>
        {
            foreach (var database in databases) results.Add(Compact(database, IsRunning));
            return results.Sum(r => r.BytesSaved);
        });
        return (results.Count(r => r.State == CompactState.Compacted), results.Count(r => r.State == CompactState.InUse),
            results.Count(r => r.State == CompactState.Unsupported), results.Sum(r => r.BytesSaved));
    }

    [DllImport("winsqlite3.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);

    [DllImport("winsqlite3.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static extern int sqlite3_close_v2(IntPtr db);

    [DllImport("winsqlite3.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int bytes, out IntPtr statement, IntPtr tail);

    [DllImport("winsqlite3.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int sqlite3_step(IntPtr statement);

    [DllImport("winsqlite3.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr sqlite3_column_text(IntPtr statement, int column);

    [DllImport("winsqlite3.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int sqlite3_finalize(IntPtr statement);
}
