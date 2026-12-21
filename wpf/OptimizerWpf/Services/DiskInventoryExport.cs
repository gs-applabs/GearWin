using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace OptimizerWpf.Services;

// Local read-only snapshot export; never overwrite another report or expose a
// partially serialized file under the selected final name.
internal static class DiskInventoryExport
{
    internal static void Save(string destination, IReadOnlyList<string> roots, IReadOnlyList<string> excludedRoots,
        DiskDrilldownSnapshot snapshot, DateTimeOffset capturedAt, CancellationToken ct)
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
        var payload = new
        {
            schema = 1,
            capturedAtUtc = capturedAt.ToUniversalTime(),
            exportedAtUtc = DateTimeOffset.UtcNow,
            scope = "Observed size on disk (logical-length fallback where allocation data is unavailable); skipped/unavailable paths and capped result lists are not a complete disk inventory",
            skippedFolders = snapshot.SkippedFolders,
            fileListCapped = snapshot.FileCount > snapshot.Files.Count,
            folderListCapped = snapshot.FolderCount > snapshot.Folders.Count,
            roots, excludedRoots, snapshot
        };
        string temp = Path.Combine(parent, ".gearwin-disk-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool owned = false;
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                owned = true;
                JsonSerializer.Serialize(output, payload, new JsonSerializerOptions { WriteIndented = true });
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
