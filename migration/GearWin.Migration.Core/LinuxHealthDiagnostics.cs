using System.Diagnostics;
using System.Globalization;

namespace GearWin.Migration;

public sealed record LinuxMemoryObservation(long? TotalBytes, long? AvailableBytes, long? SwapTotalBytes, long? SwapFreeBytes)
{
    public double? UsedPercent => TotalBytes is > 0 && AvailableBytes is long available
        ? 100d * (TotalBytes.Value - available) / TotalBytes.Value : null;
}

public sealed record LinuxLoadObservation(double OneMinute, double FiveMinutes, double FifteenMinutes);
public sealed record LinuxThermalZone(string Zone, string? Type, double? Celsius);
public sealed record LinuxThermalInventory(bool SourceReadable, bool Incomplete, IReadOnlyList<LinuxThermalZone> Zones);
public sealed record LinuxHealthSnapshot(int SchemaVersion, DateTimeOffset CapturedAtUtc, string Scope,
    double? CpuNonIdlePercent, double CpuSampleMilliseconds, LinuxMemoryObservation Memory,
    LinuxLoadObservation? LoadAverage, double? UptimeSeconds, LinuxThermalInventory ThermalZones)
{
    public LinuxHwmonInventory HardwareMonitor { get; init; } =
        new(false, true, Array.Empty<LinuxHwmonChannel>());
    public LinuxBlockObservation BlockDevices { get; init; } =
        new(false, true, Array.Empty<LinuxBlockDevice>());
    public LinuxDiskActivityObservation DiskActivity { get; init; } =
        new(false, true, null, Array.Empty<LinuxDiskRate>());
    public LinuxSmartObservation? ImportedSmart { get; init; }
    public LinuxSmartReadResult? LiveSmart { get; init; }
    public LinuxNetworkObservation Network { get; init; } = new(false, true, []);
}

// Read-only Linux kernel evidence. This is a finite requested observation,
// not a scheduler, background monitor, health score or cgroup utilization.
public static class LinuxHealthDiagnostics
{
    internal const int SampleMilliseconds = 500;
    private const int MaxProcBytes = 512 * 1024;
    internal const int MaxThermalZones = 64;
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    public static async Task<LinuxHealthSnapshot> CaptureAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux())
            throw new ArgumentException("Linux kernel diagnostics are available only on Linux.");
        ct.ThrowIfCancellationRequested();
        var stopwatch = Stopwatch.StartNew();
        var before = ParseCpu(ReadProc("/proc/stat"));
        var diskBefore = LinuxDiskActivity.Parse(ReadKernelText("/proc/diskstats", 512 * 1024));
        long diskStart = Stopwatch.GetTimestamp();
        await Task.Delay(SampleMilliseconds, ct);
        var after = ParseCpu(ReadProc("/proc/stat"));
        double elapsed = stopwatch.Elapsed.TotalMilliseconds;
        var diskAfter = LinuxDiskActivity.Parse(ReadKernelText("/proc/diskstats", 512 * 1024));
        double diskElapsed = Stopwatch.GetElapsedTime(diskStart).TotalMilliseconds;
        ct.ThrowIfCancellationRequested();
        var memory = ParseMemory(ReadProc("/proc/meminfo"));
        var load = ParseLoad(ReadProc("/proc/loadavg"));
        var uptime = ParseUptime(ReadProc("/proc/uptime"));
        var thermals = ReadThermalZones(ct);
        var hwmon = LinuxHardwareMonitor.Read(ct);
        var block = LinuxBlockInventory.Read(ct);
        var network = LinuxNetworkInventory.Read(ct);
        ct.ThrowIfCancellationRequested();
        return new(1, DateTimeOffset.UtcNow,
            "Observed Linux procfs counters, sysfs thermal zones, hwmon channels and kernel block devices; may describe the host rather than the container/cgroup. CPU excludes idle and iowait, includes steal. Thermal zone types are kernel labels, not confirmed component identities; no filesystem free-space, physical disk health or health-score claim.",
            elapsed is >= 450 and <= 5000 ? CpuNonIdle(before, after) : null, elapsed, memory, load, uptime, thermals)
        { HardwareMonitor = hwmon, BlockDevices = block, DiskActivity = LinuxDiskActivity.Compare(diskBefore, diskAfter, diskElapsed, block), Network = network };
    }

    private static string? ReadProc(string path) => ReadKernelText(path, MaxProcBytes);

    internal static string? ReadKernelText(string path, int maxBytes)
    {
        // Kernel pseudo files can report a length of zero. Bound actual reads,
        // not reported size. Callers use fixed kernel directories/attributes.
        try
        {
            using var stream = File.OpenRead(path);
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[4096];
            while (true)
            {
                int count = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, maxBytes - buffer.Length + 1));
                if (count == 0) return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
                if (count > maxBytes - buffer.Length) return null;
                buffer.Write(chunk, 0, count);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return null; }
    }

    private static LinuxThermalInventory ReadThermalZones(CancellationToken ct)
    {
        const string root = "/sys/class/thermal";
        if (!Directory.Exists(root)) return new(false, true, Array.Empty<LinuxThermalZone>());
        try
        {
            return CollectThermalZones(Directory.EnumerateDirectories(root, "thermal_zone*", SearchOption.TopDirectoryOnly)
                .Select(p => Path.GetFileName(p)), (zone, attr) => ReadKernelText(Path.Combine(root, zone, attr), 4096), ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return new(false, true, Array.Empty<LinuxThermalZone>()); }
    }

    internal static LinuxThermalInventory CollectThermalZones(IEnumerable<string> names,
        Func<string, string, string?> read, CancellationToken ct = default)
    {
        var rows = new List<LinuxThermalZone>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        bool incomplete = false;
        int scanned = 0;
        foreach (var name in names)
        {
            ct.ThrowIfCancellationRequested();
            if (++scanned > MaxThermalZones) { incomplete = true; break; }
            if (!name.StartsWith("thermal_zone", StringComparison.Ordinal) ||
                !uint.TryParse(name.AsSpan("thermal_zone".Length), NumberStyles.None, Culture, out _) ||
                !seen.Add(name)) { incomplete = true; continue; }
            string? type = read(name, "type")?.Trim();
            if (string.IsNullOrEmpty(type) || type.Length > 128 ||
                type.Any(ch => !(char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-' or '.'))) type = null;
            double? value = ParseTemperature(read(name, "temp"));
            if (type == null || value == null) incomplete = true;
            rows.Add(new(name, type, value));
        }
        return new(true, incomplete, rows.OrderBy(r => r.Zone, StringComparer.Ordinal).ToArray());
    }

    internal static double? ParseTemperature(string? text) =>
        long.TryParse(text?.Trim(), NumberStyles.AllowLeadingSign, Culture, out long millidegrees) &&
        millidegrees is >= -273150 and <= 300000 ? millidegrees / 1000d : null;

    private static string[] Fields(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    internal static ulong[]? ParseCpu(string? text)
    {
        if (text == null) return null;
        var line = text.Split('\n').FirstOrDefault(l => l.StartsWith("cpu ", StringComparison.Ordinal) || l.StartsWith("cpu\t", StringComparison.Ordinal));
        if (line == null) return null;
        var fields = Fields(line);
        // user, nice, system, idle, iowait, irq, softirq, steal.
        // guest and guest_nice are already included in user/nice.
        if (fields.Length < 9 || fields[0] != "cpu") return null;
        var values = new ulong[8];
        for (int i = 0; i < values.Length; i++)
            if (!ulong.TryParse(fields[i + 1], NumberStyles.None, Culture, out values[i])) return null;
        return values;
    }

    internal static double? CpuNonIdle(ulong[]? before, ulong[]? after)
    {
        if (before is not { Length: 8 } || after is not { Length: 8 }) return null;
        decimal total = 0, idle = 0;
        for (int i = 0; i < 8; i++)
        {
            // iowait can decrease; never turn a reset into a utilization spike.
            if (after[i] < before[i]) return null;
            decimal delta = (decimal)after[i] - before[i];
            total += delta;
            if (i is 3 or 4) idle += delta;
        }
        return total > 0 ? (double)(100m * (total - idle) / total) : null;
    }

    internal static LinuxMemoryObservation ParseMemory(string? text)
    {
        string[] wanted = ["MemTotal", "MemAvailable", "SwapTotal", "SwapFree"];
        var values = new Dictionary<string, long?>(StringComparer.Ordinal);
        foreach (var line in (text ?? "").Split('\n'))
        {
            int colon = line.IndexOf(':');
            if (colon < 0) continue;
            string key = line[..colon];
            if (!wanted.Contains(key, StringComparer.Ordinal)) continue;
            if (values.ContainsKey(key)) { values[key] = null; continue; }
            var fields = Fields(line[(colon + 1)..]);
            values[key] = fields.Length == 2 && fields[1] == "kB" &&
                long.TryParse(fields[0], NumberStyles.None, Culture, out long kb) &&
                kb >= 0 && kb <= long.MaxValue / 1024 ? kb * 1024 : null;
        }
        long? total = values.GetValueOrDefault("MemTotal");
        if (total is <= 0) total = null;
        long? available = values.GetValueOrDefault("MemAvailable");
        if (!total.HasValue || available > total) available = null;
        long? swapTotal = values.GetValueOrDefault("SwapTotal");
        long? swapFree = values.GetValueOrDefault("SwapFree");
        if (!swapTotal.HasValue || swapFree > swapTotal) swapFree = null;
        return new(total, available, swapTotal, swapFree);
    }

    private static double? NonnegativeNumber(string text) =>
        double.TryParse(text, NumberStyles.AllowDecimalPoint, Culture, out double value) &&
        double.IsFinite(value) && value >= 0 ? value : null;

    internal static LinuxLoadObservation? ParseLoad(string? text)
    {
        var fields = Fields(text ?? "");
        if (fields.Length < 3 || NonnegativeNumber(fields[0]) is not double one ||
            NonnegativeNumber(fields[1]) is not double five || NonnegativeNumber(fields[2]) is not double fifteen)
            return null;
        return new(one, five, fifteen);
    }

    internal static double? ParseUptime(string? text)
    {
        var fields = Fields(text ?? "");
        return fields.Length == 2 ? NonnegativeNumber(fields[0]) : null;
    }
}
