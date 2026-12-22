using System.Diagnostics;
using System.Globalization;

namespace GearWin.Migration;

public sealed record LinuxMemoryObservation(long? TotalBytes, long? AvailableBytes, long? SwapTotalBytes, long? SwapFreeBytes)
{
    public double? UsedPercent => TotalBytes is > 0 && AvailableBytes is long available
        ? 100d * (TotalBytes.Value - available) / TotalBytes.Value : null;
}

public sealed record LinuxLoadObservation(double OneMinute, double FiveMinutes, double FifteenMinutes);
public sealed record LinuxHealthSnapshot(int SchemaVersion, DateTimeOffset CapturedAtUtc, string Scope,
    double? CpuNonIdlePercent, double CpuSampleMilliseconds, LinuxMemoryObservation Memory,
    LinuxLoadObservation? LoadAverage, double? UptimeSeconds);

// Read-only Linux kernel evidence. This is a finite requested observation,
// not a scheduler, background monitor, health score or cgroup utilization.
public static class LinuxHealthDiagnostics
{
    internal const int SampleMilliseconds = 500;
    private const int MaxProcBytes = 512 * 1024;
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    public static async Task<LinuxHealthSnapshot> CaptureAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux())
            throw new ArgumentException("Linux kernel diagnostics are available only on Linux.");
        ct.ThrowIfCancellationRequested();
        var stopwatch = Stopwatch.StartNew();
        var before = ParseCpu(ReadProc("/proc/stat"));
        await Task.Delay(SampleMilliseconds, ct);
        var after = ParseCpu(ReadProc("/proc/stat"));
        double elapsed = stopwatch.Elapsed.TotalMilliseconds;
        ct.ThrowIfCancellationRequested();
        var memory = ParseMemory(ReadProc("/proc/meminfo"));
        var load = ParseLoad(ReadProc("/proc/loadavg"));
        var uptime = ParseUptime(ReadProc("/proc/uptime"));
        ct.ThrowIfCancellationRequested();
        return new(1, DateTimeOffset.UtcNow,
            "Observed Linux procfs kernel counters; may describe the host rather than the container/cgroup. CPU excludes idle and iowait, includes steal. No sensor, storage or health-score claim.",
            elapsed is >= 450 and <= 5000 ? CpuNonIdle(before, after) : null, elapsed, memory, load, uptime);
    }

    private static string? ReadProc(string path)
    {
        // procfs pseudo files can report a length of zero. Bound actual reads,
        // not reported size; this function is called only with fixed paths.
        try
        {
            using var stream = File.OpenRead(path);
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[4096];
            while (true)
            {
                int count = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, MaxProcBytes - buffer.Length + 1));
                if (count == 0) return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
                if (count > MaxProcBytes - buffer.Length) return null;
                buffer.Write(chunk, 0, count);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return null; }
    }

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
