using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GearWin.Migration;

public sealed record LinuxProcessRow(int Pid, string? Name, string? State, long? ResidentBytes, int? Threads);
public sealed record LinuxStartupRow(string FileName, string Scope, string? Name, bool? Hidden, bool HasDesktopConditions);
public sealed record LinuxModuleRow(string Name, long SizeBytes, long ReferenceCount);
public sealed record LinuxInventory<T>(bool SourceReadable, bool Incomplete, IReadOnlyList<T> Rows);
public sealed record LinuxServiceObservation(string? Manager, string Status, IReadOnlyList<string> Lines);
public sealed record LinuxSystemReviewDocument(int SchemaVersion, DateTimeOffset CapturedAtUtc,
    LinuxInventory<LinuxProcessRow> Processes, LinuxInventory<LinuxStartupRow> Startup,
    LinuxInventory<LinuxModuleRow> Modules, LinuxServiceObservation Services);

// Read-only native views. No command line, environment, process termination,
// autostart launch, service mutation, module loading or firmware update.
internal static class LinuxSystemInventory
{
    internal const int MaxProcesses = 512, MaxStartup = 512, MaxModules = 1024;
    private static string? Clean(string? value) => value is null ? null :
        new string(value.Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format).Take(240).ToArray());
    private static long? Nonnegative(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : null;

    internal static LinuxProcessRow? ParseProcess(int pid, string? source)
    {
        if (source is null) return null;
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in source.Split('\n'))
        {
            int colon = line.IndexOf(':');
            if (colon > 0) fields.TryAdd(line[..colon], line[(colon + 1)..].Trim());
        }
        if (Nonnegative(fields.GetValueOrDefault("Pid")) != pid) return null;
        var rss = (fields.GetValueOrDefault("VmRSS") ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        long? bytes = rss.Length == 2 && rss[1] == "kB" && Nonnegative(rss[0]) is long kb && kb <= long.MaxValue / 1024
            ? kb * 1024 : null;
        long? threads = Nonnegative(fields.GetValueOrDefault("Threads"));
        return new(pid, Clean(fields.GetValueOrDefault("Name")), Clean(fields.GetValueOrDefault("State")),
            bytes, threads is >= 0 and <= int.MaxValue ? (int)threads.Value : null);
    }

    internal static LinuxInventory<LinuxProcessRow> Processes(CancellationToken ct)
    {
        var rows = new List<LinuxProcessRow>();
        bool incomplete = false;
        int scanned = 0;
        try
        {
            foreach (var dir in Directory.EnumerateDirectories("/proc"))
            {
                ct.ThrowIfCancellationRequested();
                if (!int.TryParse(Path.GetFileName(dir), NumberStyles.None, CultureInfo.InvariantCulture, out int pid) || pid <= 0) continue;
                if (++scanned > MaxProcesses) { incomplete = true; break; }
                var item = ParseProcess(pid, LinuxHealthDiagnostics.ReadKernelText("/proc/" + pid.ToString(CultureInfo.InvariantCulture) + "/status", 64 * 1024));
                if (item is null) incomplete = true;
                else rows.Add(item);
            }
            return new(true, incomplete, rows.OrderBy(x => x.Pid).ToArray());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return new(false, true, rows.ToArray()); }
    }

    internal static LinuxStartupRow? ParseStartup(string file, string scope, string source)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        bool inEntry = false;
        foreach (var raw in source.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('['))
            {
                if (inEntry) break;
                inEntry = line == "[Desktop Entry]";
                continue;
            }
            int separator = line.IndexOf('=');
            if (inEntry && separator > 0) fields.TryAdd(line[..separator], line[(separator + 1)..].Trim());
        }
        if (!inEntry) return null;
        bool? hidden = fields.GetValueOrDefault("Hidden") switch
        { "true" => true, "false" or null => false, _ => null };
        if (fields.GetValueOrDefault("Type") != "Application" && hidden != true) return null;
        return new(Clean(file) ?? "", scope, Clean(fields.GetValueOrDefault("Name")), hidden,
            fields.ContainsKey("OnlyShowIn") || fields.ContainsKey("NotShowIn") || fields.ContainsKey("TryExec"));
    }

    internal static LinuxInventory<LinuxStartupRow> CollectStartup(IEnumerable<(string File, string Scope, string? Text)> sources, CancellationToken ct)
    {
        var rows = new List<LinuxStartupRow>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        bool incomplete = false;
        int count = 0;
        foreach (var item in sources)
        {
            ct.ThrowIfCancellationRequested();
            if (++count > MaxStartup) { incomplete = true; break; }
            // User overrides precede system records, even if unreadable or hidden.
            if (!seen.Add(item.File)) continue;
            if (item.Text is null || ParseStartup(item.File, item.Scope, item.Text) is not { } parsed)
                incomplete = true;
            else rows.Add(parsed);
        }
        return new(true, incomplete, rows.OrderBy(x => x.FileName, StringComparer.Ordinal).ToArray());
    }

    private static string? SafeEntry(string path)
    {
        try
        {
            using var stream = LinuxTransferFile.OpenRegularRead(path);
            if (stream.Length > 64 * 1024) return null;
            using var reader = new StreamReader(stream, Encoding.UTF8, true);
            char[] chars = new char[64 * 1024 + 1];
            int count = reader.ReadBlock(chars, 0, chars.Length);
            return count == chars.Length ? null : new string(chars, 0, count);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return null; }
    }

    internal static LinuxInventory<LinuxStartupRow> Startup(CancellationToken ct)
    {
        if (!LinuxTransferFile.Supported) return new(false, true, []);
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string? config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        string? user = Path.IsPathFullyQualified(config ?? "") ? config :
            Path.IsPathFullyQualified(home) ? Path.Combine(home, ".config") : null;
        string? configured = Environment.GetEnvironmentVariable("XDG_CONFIG_DIRS");
        var dirs = new List<(string Directory,string Scope)>();
        if (user is not null) dirs.Add((user, "User"));
        foreach (string dir in (string.IsNullOrEmpty(configured) ? "/etc/xdg" : configured).Split(':', StringSplitOptions.RemoveEmptyEntries).Take(32))
            if (Path.IsPathFullyQualified(dir)) dirs.Add((dir, "System"));
        bool incomplete = user is null;
        IEnumerable<(string File, string Scope, string? Text)> Entries()
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (dir,scope) in dirs)
            {
                ct.ThrowIfCancellationRequested();
                string root = Path.Combine(dir, "autostart");
                if (!visited.Add(root)) continue;
                string[] files;
                try
                {
                    if (!Directory.Exists(root)) continue;
                    files = Directory.EnumerateFiles(root,"*.desktop",SearchOption.TopDirectoryOnly).Take(MaxStartup + 1).ToArray();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                { incomplete = true; continue; }
                foreach (string path in files)
                {
                    ct.ThrowIfCancellationRequested();
                    yield return (Path.GetFileName(path),scope,SafeEntry(path));
                }
            }
        }
        var result = CollectStartup(Entries(),ct);
        return result with { Incomplete = result.Incomplete || incomplete };
    }

    internal static LinuxInventory<LinuxModuleRow> ParseModules(string? source)
    {
        if (source is null) return new(false,true,[]);
        var rows = new List<LinuxModuleRow>();
        bool incomplete = false;
        foreach (string line in source.Split('\n',StringSplitOptions.RemoveEmptyEntries))
        {
            if (rows.Count >= MaxModules) { incomplete = true; break; }
            var fields = line.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 3 || !Regex.IsMatch(fields[0], @"\A[A-Za-z0-9_]{1,128}\z") ||
                Nonnegative(fields[1]) is not long size || Nonnegative(fields[2]) is not long count)
            { incomplete = true; continue; }
            rows.Add(new(fields[0],size,count));
        }
        return new(true,incomplete,rows.OrderBy(x=>x.Name,StringComparer.Ordinal).ToArray());
    }

    internal static (string Executable,string[] Arguments)? ServiceQuery(string? manager) => manager switch
    {
        "systemd" => ("/usr/bin/systemctl", ["--no-pager","--no-legend","--plain","list-units","--type=service","--all"]),
        "openrc" => (new[]{"/sbin/rc-status","/usr/sbin/rc-status","/usr/bin/rc-status"}.FirstOrDefault(File.Exists) ?? "/sbin/rc-status",["--all"]),
        _ => null
    };

    internal static string? ActiveServiceManager()
    {
        if (Directory.Exists("/run/systemd/system") &&
            LinuxHealthDiagnostics.ReadKernelText("/proc/1/comm",128)?.Trim() == "systemd") return "systemd";
        if (File.Exists("/run/openrc/softlevel")) return "openrc";
        return null;
    }
}
