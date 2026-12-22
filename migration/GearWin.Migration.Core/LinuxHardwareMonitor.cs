using System.Globalization;
using System.Text.RegularExpressions;

namespace GearWin.Migration;

public sealed record LinuxHwmonChannel(string Device, string? DriverLabel, string Channel, string? Label,
    long? RawValue, double? Value, string? Unit);
public sealed record LinuxHwmonInventory(bool SourceReadable, bool Incomplete, IReadOnlyList<LinuxHwmonChannel> Channels);

// No sensor controls, probing, threshold policy or component identity inference.
// Unknown temperature driver units are deliberately kept raw.
internal static class LinuxHardwareMonitor
{
    internal const int MaxDevices = 32, MaxFilesPerDevice = 256, MaxChannels = 128;
    private static readonly Regex DeviceName = new(@"\Ahwmon[0-9]{1,6}\z", RegexOptions.CultureInvariant);
    private static readonly Regex InputName = new(@"\A(temp|fan)[1-9][0-9]{0,3}_input\z", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> ConfirmedCelsius = new(StringComparer.Ordinal)
        { "coretemp", "k10temp", "amdgpu" };

    internal static LinuxHwmonInventory Read(CancellationToken ct)
    {
        const string root = "/sys/class/hwmon";
        try
        {
            if (!Directory.Exists(root)) return new(false, true, Array.Empty<LinuxHwmonChannel>());
            return Collect(Directory.EnumerateDirectories(root, "hwmon*", SearchOption.TopDirectoryOnly).Select(Path.GetFileName),
                device => Directory.EnumerateFiles(Path.Combine(root, device), "*_input", SearchOption.TopDirectoryOnly).Select(Path.GetFileName),
                (device, attr) => LinuxHealthDiagnostics.ReadKernelText(Path.Combine(root, device, attr), 4096), ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return new(false, true, Array.Empty<LinuxHwmonChannel>()); }
    }

    private static string? Label(string? text)
    {
        text = text?.Trim();
        return string.IsNullOrEmpty(text) || text.Length > 128 ||
            text.Any(ch => char.IsControl(ch) || char.GetUnicodeCategory(ch) == UnicodeCategory.Format) ? null : text;
    }

    internal static LinuxHwmonInventory Collect(IEnumerable<string?> devices, Func<string, IEnumerable<string?>> files,
        Func<string, string, string?> read, CancellationToken ct = default)
    {
        var rows = new List<LinuxHwmonChannel>();
        var seenDevices = new HashSet<string>(StringComparer.Ordinal);
        bool incomplete = false;
        int deviceCount = 0;
        foreach (var device in devices)
        {
            ct.ThrowIfCancellationRequested();
            if (++deviceCount > MaxDevices) { incomplete = true; break; }
            if (device == null || !DeviceName.IsMatch(device) || !seenDevices.Add(device))
            { incomplete = true; continue; }
            try
            {
                string? driver = Label(read(device, "name"));
                var seenInputs = new HashSet<string>(StringComparer.Ordinal);
                int fileCount = 0;
                foreach (var file in files(device))
                {
                    ct.ThrowIfCancellationRequested();
                    if (++fileCount > MaxFilesPerDevice || rows.Count >= MaxChannels) { incomplete = true; break; }
                    if (file == null || !InputName.IsMatch(file)) continue;
                    if (!seenInputs.Add(file)) { incomplete = true; continue; }
                    string channel = file[..^6];
                    string? label = Label(read(device, channel + "_label"));
                    long? raw = long.TryParse(read(device, file)?.Trim(), NumberStyles.AllowLeadingSign,
                        CultureInfo.InvariantCulture, out long number) ? number : null;
                    double? value = null;
                    string? unit = null;
                    if (channel.StartsWith("fan", StringComparison.Ordinal))
                    {
                        unit = "RPM";
                        if (raw is >= 0 and <= 1000000) value = raw.Value;
                    }
                    else if (driver != null && ConfirmedCelsius.Contains(driver))
                    {
                        unit = "°C";
                        if (raw is >= -273150 and <= 300000) value = raw.Value / 1000d;
                    }
                    if (raw == null || (unit != null && value == null) || driver == null) incomplete = true;
                    rows.Add(new(device, driver, channel, label, raw, value, unit));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { incomplete = true; }
            if (rows.Count >= MaxChannels) { incomplete = true; break; }
        }
        return new(true, incomplete, rows.OrderBy(r => r.Device, StringComparer.Ordinal)
            .ThenBy(r => r.Channel, StringComparer.Ordinal).ToArray());
    }
}
