using System.Globalization;
using System.Text.RegularExpressions;

namespace GearWin.Migration;

public sealed record LinuxDiskRate(string Device, uint Major, uint Minor,
    double? ReadBytesPerSecond, double? WriteBytesPerSecond);
public sealed record LinuxDiskActivityObservation(bool SourceReadable, bool Incomplete,
    double? SampleMilliseconds, IReadOnlyList<LinuxDiskRate> Devices);

// Kernel diskstats counters: sectors are in 512-byte units. These are
// observations of block-layer traffic, not a disk benchmark or SMART verdict.
internal static class LinuxDiskActivity
{
    internal const int MaxRows = 2048;
    private static readonly Regex NamePattern = new(@"\A[A-Za-z0-9][A-Za-z0-9_.!+-]{0,127}\z", RegexOptions.CultureInvariant);
    internal sealed record Counter(uint Major, uint Minor, string Name, ulong Read, ulong Write);
    internal sealed record Snapshot(bool Readable, bool Incomplete, IReadOnlyList<Counter> Rows);

    internal static Snapshot Parse(string? text)
    {
        if (text == null) return new(false, true, Array.Empty<Counter>());
        var rows = new List<Counter>();
        var seen = new HashSet<(uint, uint)>();
        bool incomplete = false;
        int scanned = 0;
        foreach (var line in text.Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (++scanned > MaxRows) { incomplete = true; break; }
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 14 || !uint.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint major) ||
                !uint.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint minor) ||
                !NamePattern.IsMatch(fields[2]) ||
                !ulong.TryParse(fields[5], NumberStyles.None, CultureInfo.InvariantCulture, out ulong read) ||
                !ulong.TryParse(fields[9], NumberStyles.None, CultureInfo.InvariantCulture, out ulong write))
            { incomplete = true; continue; }
            if (!seen.Add((major, minor))) return new(false, true, Array.Empty<Counter>());
            rows.Add(new(major, minor, fields[2], read, write));
        }
        return new(true, incomplete, rows);
    }

    internal static LinuxDiskActivityObservation Compare(Snapshot before, Snapshot after, double elapsedMs,
        LinuxBlockObservation inventory)
    {
        if (!before.Readable || !after.Readable || !inventory.SourceReadable ||
            !double.IsFinite(elapsedMs) || elapsedMs < 450 || elapsedMs > 5000)
            return new(false, true, null, Array.Empty<LinuxDiskRate>());

        // Only report top-level names already observed through /sys/block.
        // Never add traffic across stacked devices or partitions.
        var known = inventory.Devices.Select(d => d.Name).ToHashSet(StringComparer.Ordinal);
        var prior = before.Rows.ToDictionary(r => (r.Major, r.Minor));
        var devices = new List<LinuxDiskRate>();
        bool incomplete = before.Incomplete || after.Incomplete || inventory.Incomplete;
        foreach (var row in after.Rows.Where(r => known.Contains(r.Name)).OrderBy(r => r.Name, StringComparer.Ordinal))
        {
            double? read = null, write = null;
            if (prior.TryGetValue((row.Major, row.Minor), out var old) && old.Name == row.Name)
            {
                if (row.Read >= old.Read) read = (double)(row.Read - old.Read) * 512000d / elapsedMs;
                if (row.Write >= old.Write) write = (double)(row.Write - old.Write) * 512000d / elapsedMs;
            }
            if (read == null || write == null) incomplete = true;
            devices.Add(new(row.Name, row.Major, row.Minor, read, write));
        }
        if (known.Except(devices.Select(d => d.Device), StringComparer.Ordinal).Any()) incomplete = true;
        return new(true, incomplete, elapsedMs, devices.AsReadOnly());
    }
}
