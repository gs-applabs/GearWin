using System.Globalization;
using System.Text.RegularExpressions;

namespace GearWin.Migration;

public sealed record LinuxBlockDevice(string Name, long? CapacityBytes, bool? ReadOnly, bool? Removable, bool? Rotational);
public sealed record LinuxBlockObservation(bool SourceReadable, bool Incomplete, IReadOnlyList<LinuxBlockDevice> Devices);

// /sys/block contains top-level kernel block devices, including virtual devices.
// No mount, /dev access, SMART command, probing, serial number, or physical identity inference.
internal static class LinuxBlockInventory
{
    internal const int MaxDevices = 128;
    private static readonly Regex DeviceName = new(@"\A[A-Za-z0-9][A-Za-z0-9_.!+-]{0,127}\z", RegexOptions.CultureInvariant);

    internal static LinuxBlockObservation Read(CancellationToken ct)
    {
        const string root = "/sys/block";
        try
        {
            if (!Directory.Exists(root)) return new(false, true, Array.Empty<LinuxBlockDevice>());
            return Collect(Directory.EnumerateDirectories(root, "*", SearchOption.TopDirectoryOnly).Select(Path.GetFileName),
                (name, attribute) => LinuxHealthDiagnostics.ReadKernelText(Path.Combine(root, name, attribute), 4096), ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return new(false, true, Array.Empty<LinuxBlockDevice>()); }
    }

    internal static long? Capacity(string? text) =>
        long.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long sectors) &&
        sectors >= 0 && sectors <= long.MaxValue / 512 ? sectors * 512 : null;

    internal static bool? Flag(string? text) => text?.Trim() switch { "0" => false, "1" => true, _ => null };

    internal static LinuxBlockObservation Collect(IEnumerable<string?> names, Func<string, string, string?> read,
        CancellationToken ct = default)
    {
        var devices = new List<LinuxBlockDevice>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        bool incomplete = false;
        int scanned = 0;
        foreach (var name in names)
        {
            ct.ThrowIfCancellationRequested();
            if (++scanned > MaxDevices) { incomplete = true; break; }
            if (name == null || !DeviceName.IsMatch(name) || !seen.Add(name))
            { incomplete = true; continue; }
            long? capacity = Capacity(read(name, "size"));
            bool? ro = Flag(read(name, "ro"));
            bool? removable = Flag(read(name, "removable"));
            bool? rotational = Flag(read(name, "queue/rotational"));
            if (capacity == null || ro == null || removable == null || rotational == null) incomplete = true;
            devices.Add(new(name, capacity, ro, removable, rotational));
        }
        return new(true, incomplete, devices.OrderBy(d => d.Name, StringComparer.Ordinal).ToArray());
    }
}
