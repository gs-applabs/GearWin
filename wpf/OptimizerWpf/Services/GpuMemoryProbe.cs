using System;
using Microsoft.Win32;

namespace OptimizerWpf.Services;

// Win32_VideoController.AdapterRAM is 32-bit and cannot express 4 GiB or more. The display
// driver publishes the real size under the class key owned by that exact device instance.
internal static class GpuMemoryProbe
{
    private const string DisplayClass = "{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const long MaxPlausibleBytes = 1L << 40;
    // AdapterRAM values at or above this are a saturated or wrapped 32-bit field.
    private const uint SaturatedAdapterRam = 0xFFF00000;

    internal static double? ResolveGb(long? driverBytes, uint? adapterRam)
    {
        long bytes = driverBytes is > 0 and <= MaxPlausibleBytes ? driverBytes.Value
            : adapterRam is > 0 and < SaturatedAdapterRam ? adapterRam.Value : 0;
        return bytes > 0 ? Math.Round(bytes / 1073741824.0, 1) : null;
    }

    // The value is a QWORD on current drivers and eight little-endian bytes on some older ones.
    internal static long? ParseDriverBytes(object? value) => value switch
    {
        long number => number,
        byte[] { Length: 8 } raw => BitConverter.ToInt64(raw),
        _ => null
    };

    // "{class}\0001" names one driver instance; anything else is refused.
    internal static string? ClassSubKey(string? driver)
    {
        var parts = driver?.Split('\\');
        return parts is [var cls, var index] && cls.Equals(DisplayClass, StringComparison.OrdinalIgnoreCase) &&
            index.Length == 4 && int.TryParse(index, System.Globalization.NumberStyles.None, null, out _)
            ? $@"SYSTEM\CurrentControlSet\Control\Class\{DisplayClass}\{index}" : null;
    }

    internal static long? ReadDriverBytes(string? pnpDeviceId)
    {
        if (string.IsNullOrWhiteSpace(pnpDeviceId) || pnpDeviceId.Contains("..", StringComparison.Ordinal)) return null;
        try
        {
            using var device = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + pnpDeviceId);
            var path = ClassSubKey(device?.GetValue("Driver") as string);
            if (path == null) return null;
            using var key = Registry.LocalMachine.OpenSubKey(path);
            return ParseDriverBytes(key?.GetValue("HardwareInformation.qwMemorySize"));
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return null;
        }
    }
}
