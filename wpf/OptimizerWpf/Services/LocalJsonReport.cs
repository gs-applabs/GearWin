using System;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace OptimizerWpf.Services;

// Shared local report publication. Same-directory staging and create-new
// final name; never truncate an existing report or publish incomplete JSON.
internal static class LocalJsonReport
{
    internal static void Save<T>(string destination, T payload, CancellationToken ct, long maxBytes = long.MaxValue)
    {
        ct.ThrowIfCancellationRequested();
        if (!Path.IsPathFullyQualified(destination) ||
            !string.Equals(Path.GetExtension(destination), ".json", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a local JSON output.");
        destination = Path.GetFullPath(destination);
        string parent = Path.GetDirectoryName(destination)!;
        if (!MaintenancePaths.IsOrdinaryLocalPath(parent, allowRemovable: true) ||
            MaintenancePaths.ClassifyLocalPath(destination, allowRemovable: true) != MaintenancePaths.PathStatus.Missing)
            throw new IOException("Output folder unavailable or destination already exists.");
        string temp = Path.Combine(parent, ".gearwin-report-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool owned = false;
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                owned = true;
                JsonSerializer.Serialize(output, payload, new JsonSerializerOptions { WriteIndented = true });
                if (output.Length > maxBytes) throw new InvalidDataException("Report exceeds size limit.");
                output.Flush(true);
            }
            ct.ThrowIfCancellationRequested();
            if (!MaintenancePaths.IsOrdinaryLocalPath(parent, allowRemovable: true) ||
                !MaintenancePaths.IsOrdinaryLocalPath(temp, allowRemovable: true) ||
                MaintenancePaths.ClassifyLocalPath(destination, allowRemovable: true) != MaintenancePaths.PathStatus.Missing)
                throw new IOException("Output changed.");
            File.Move(temp, destination, overwrite: false);
            owned = false;
        }
        finally
        {
            if (owned)
                try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
