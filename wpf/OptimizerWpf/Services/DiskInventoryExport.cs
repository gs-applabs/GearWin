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
        LocalJsonReport.Save(destination, payload, ct);
    }
}
