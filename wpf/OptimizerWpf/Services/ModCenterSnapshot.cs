using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace OptimizerWpf.Services;

// Explicit portable session checkpoint, never a trusted approval or auto-run instruction.
// Query-bearing URLs may contain credentials and are not persisted.
internal static class ModCenterSnapshot
{
    internal const int MaxBytes = 512 * 1024;
    internal const int MaxHistory = 100;
    internal sealed record Snapshot(int Schema, ModDownloadQueue.Item[] Pending, string[] History);

    internal static Snapshot Validate(Snapshot snapshot)
    {
        if (snapshot == null || snapshot.Schema != 1 || snapshot.Pending == null ||
            snapshot.Pending.Length > ModDownloadQueue.MaxItems || snapshot.History == null ||
            snapshot.History.Length > MaxHistory ||
            snapshot.History.Any(s => s == null || s.Length > 512 || s.Any(char.IsControl)))
            throw new InvalidDataException("Invalid checkpoint.");
        var queue = new ModDownloadQueue();
        foreach (var item in snapshot.Pending)
        {
            var valid = ModDownloadQueue.Validate(item);
            var uri = ModDownloadPlan.ValidateUrl(valid.Package.Url,
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { valid.Host });
            if (uri.Query.Length != 0) throw new InvalidDataException("Query-bearing URLs cannot be saved.");
            queue.Enqueue(valid);
        }
        return new(1, queue.Pending.ToArray(), snapshot.History.ToArray());
    }

    internal static byte[] Serialize(Snapshot snapshot)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(Validate(snapshot));
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Checkpoint too large.");
        return bytes;
    }

    internal static Snapshot Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0 || bytes.Length > MaxBytes) throw new InvalidDataException("Checkpoint size invalid.");
        return Validate(JsonSerializer.Deserialize<Snapshot>(bytes) ?? throw new InvalidDataException("Empty checkpoint."));
    }

    internal static void SaveNew(string path, Snapshot snapshot)
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser())
            throw new UnauthorizedAccessException("Non-admin process required.");
        var bytes = Serialize(snapshot);
        if (!Path.IsPathFullyQualified(path) || !string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase) ||
            !MaintenancePaths.IsOrdinaryLocalPath(Path.GetDirectoryName(Path.GetFullPath(path))!) ||
            MaintenancePaths.ClassifyLocalPath(path) != MaintenancePaths.PathStatus.Missing)
            throw new IOException("Choose a new local JSON file.");
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        output.Write(bytes);
        output.Flush(flushToDisk: true);
    }

    internal static Snapshot Read(string path)
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser())
            throw new UnauthorizedAccessException("Non-admin process required.");
        if (!Path.IsPathFullyQualified(path) || !string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase) ||
            !MaintenancePaths.IsOrdinaryLocalPath(path))
            throw new IOException("Choose an ordinary local JSON file.");
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length <= 0 || input.Length > MaxBytes) throw new InvalidDataException("Checkpoint size invalid.");
        var bytes = new byte[checked((int)input.Length)];
        input.ReadExactly(bytes);
        return Parse(bytes);
    }
}
