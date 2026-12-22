using System.Text.Json;

namespace GearWin.Migration;

public sealed record LinuxSmartObservation(int ExitStatus, string? Protocol, bool? ReportedPassed,
    long? TemperatureCelsius, long? PowerOnHours, long? CriticalWarning, long? PercentageUsed,
    long? AvailableSparePercent, ulong? MediaErrors)
{
    public bool AcquisitionIncomplete => (ExitStatus & 7) != 0;
    public bool FailureOrThresholdReported => (ExitStatus & 24) != 0;
    public bool HistoricalWarningReported => (ExitStatus & 224) != 0;
}

// Explicit imported smartctl JSON, not a live device query. Ignore model,
// serial, WWN, device paths, command arguments and free-text vendor fields.
public static class LinuxSmartEvidence
{
    public const int MaxCharacters = 1024 * 1024;
    public static string ReadBounded(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var result = new System.Text.StringBuilder();
        char[] chunk = new char[4096];
        int n;
        while ((n = reader.Read(chunk, 0, Math.Min(chunk.Length, MaxCharacters - result.Length + 1))) != 0)
        {
            if (n > MaxCharacters - result.Length) throw new IOException("SMART report exceeds input limit.");
            result.Append(chunk, 0, n);
        }
        return result.ToString();
    }

    public static async Task<string> ReadBoundedAsync(TextReader reader, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var result = new System.Text.StringBuilder();
        char[] chunk = new char[4096];
        int n;
        while ((n = await reader.ReadAsync(chunk.AsMemory(0, Math.Min(chunk.Length, MaxCharacters - result.Length + 1)), ct)) != 0)
        {
            ct.ThrowIfCancellationRequested();
            if (n > MaxCharacters - result.Length) throw new IOException("SMART report exceeds input limit.");
            result.Append(chunk, 0, n);
        }
        ct.ThrowIfCancellationRequested();
        return result.ToString();
    }

    public static LinuxSmartObservation Parse(string json) => ParseCore(json, null);

    internal static LinuxSmartObservation ParseSelectedDevice(string json, string expectedPath) => ParseCore(json, expectedPath);

    private static LinuxSmartObservation ParseCore(string json, string? expectedPath)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > MaxCharacters) throw new ArgumentException("SMART report exceeds input limit.");
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !UniqueKeys(root))
            throw new ArgumentException("SMART report must be an unambiguous JSON object.");
        var version = Get(root, "json_format_version");
        if (version.ValueKind != JsonValueKind.Array || version.GetArrayLength() < 1 ||
            version[0].ValueKind != JsonValueKind.Number || !version[0].TryGetInt32(out int major) || major != 1)
            throw new ArgumentException("Unsupported smartctl JSON format.");
        var status = Number(Get(root, "smartctl"), "exit_status", 0, 255)
            ?? throw new ArgumentException("Missing or invalid smartctl exit status.");
        var device = Get(root, "device");
        if (expectedPath != null)
        {
            var reportedName = Get(device, "name");
            if (reportedName.ValueKind != JsonValueKind.String || reportedName.GetString() != expectedPath)
                throw new ArgumentException("Selected device identity was not confirmed by smartctl.");
        }
        var protocol = Get(device, "protocol");
        string? kind = protocol.ValueKind == JsonValueKind.String ? protocol.GetString() switch
        { "ATA" => "ATA", "SCSI" => "SCSI", "NVMe" => "NVMe", _ => null } : null;
        var passed = Get(Get(root, "smart_status"), "passed");
        bool? reported = passed.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null };
        var nvme = kind == "NVMe" ? Get(root, "nvme_smart_health_information_log") : default;
        long? temperature = Number(Get(root, "temperature"), "current", -273, 300)
            ?? Number(nvme, "temperature", -273, 300);
        long? hours = Number(Get(root, "power_on_time"), "hours", 0, long.MaxValue)
            ?? Number(nvme, "power_on_hours", 0, long.MaxValue);
        return new((int)status, kind, reported, temperature, hours,
            Number(nvme, "critical_warning", 0, 255), Number(nvme, "percentage_used", 0, 255),
            Number(nvme, "available_spare", 0, 100), Unsigned(nvme, "media_errors"));
    }

    private static JsonElement Get(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var item) ? item : default;
    private static long? Number(JsonElement parent, string name, long minimum, long maximum)
    {
        var item = Get(parent, name);
        return item.ValueKind == JsonValueKind.Number && item.TryGetInt64(out long value) &&
            value >= minimum && value <= maximum ? value : null;
    }
    private static ulong? Unsigned(JsonElement parent, string name)
    {
        var item = Get(parent, name);
        return item.ValueKind == JsonValueKind.Number && item.TryGetUInt64(out ulong value) ? value : null;
    }
    private static bool UniqueKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var prop in element.EnumerateObject())
                if (!names.Add(prop.Name) || !UniqueKeys(prop.Value)) return false;
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var child in element.EnumerateArray()) if (!UniqueKeys(child)) return false;
        return true;
    }
}
