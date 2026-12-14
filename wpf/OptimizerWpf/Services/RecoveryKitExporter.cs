using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace OptimizerWpf.Services;

// Export the existing kit; never execute or modify the recovery scripts.
internal static class RecoveryKitExporter
{
    private static readonly string[] Assets = { "gearwin_clone.py", "partclone_adapter.py", "disk_layout.py", "README.md" };
    private const long MaxAssetBytes = 8 * 1024 * 1024;

    internal static void Export(string sourceFolder, string destination, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        destination = Path.GetFullPath(destination);
        if (!string.Equals(Path.GetExtension(destination), ".zip", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a .zip destination.");
        var sources = Assets.Select(name => Path.Combine(sourceFolder, name)).ToArray();
        foreach (var source in sources)
        {
            ct.ThrowIfCancellationRequested();
            var info = new FileInfo(source);
            if (!info.Exists || info.Length == 0 || info.Length > MaxAssetBytes ||
                (info.Attributes & FileAttributes.ReparsePoint) != 0 || !MaintenancePaths.IsOrdinaryLocalPath(source))
                throw new IOException("Required recovery asset is missing or invalid: " + info.Name);
        }
        var parent = Path.GetDirectoryName(destination) ?? throw new IOException("Invalid ZIP destination.");
        if (!MaintenancePaths.IsOrdinaryLocalPath(parent, allowRemovable: true) ||
            (File.Exists(destination) && !MaintenancePaths.IsOrdinaryLocalPath(destination, allowRemovable: true)))
            throw new IOException("Recovery kit destination is not an ordinary local folder/file.");
        var stage = Path.Combine(parent, ".gearwin-kit-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool ownedStage = false;
        try
        {
            using (var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                ownedStage = true;
                var hashes = new System.Collections.Generic.Dictionary<string, byte[]>(StringComparer.Ordinal);
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
                {
                    var buffer = new byte[32768];
                    for (int i = 0; i < Assets.Length; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        using var input = new FileStream(sources[i], FileMode.Open, FileAccess.Read, FileShare.Read);
                        if (!MaintenancePaths.IsOrdinaryLocalPath(sources[i]) || input.Length <= 0 || input.Length > MaxAssetBytes)
                            throw new IOException("Recovery asset changed: " + Assets[i]);
                        using var entry = zip.CreateEntry(Assets[i], CompressionLevel.Optimal).Open();
                        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                        long total = 0;
                        int count;
                        while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                        {
                            ct.ThrowIfCancellationRequested();
                            total += count;
                            if (total > MaxAssetBytes) throw new IOException("Recovery asset exceeds its limit.");
                            entry.Write(buffer, 0, count);
                            hash.AppendData(buffer, 0, count);
                        }
                        if (total != input.Length || total == 0) throw new IOException("Recovery asset changed during export.");
                        hashes.Add(Assets[i], hash.GetHashAndReset());
                    }
                }
                stream.Flush(flushToDisk: true);
                stream.Position = 0;
                using var verify = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
                if (verify.Entries.Count != Assets.Length ||
                    Assets.Any(name => verify.GetEntry(name) is not { Length: > 0 }))
                    throw new IOException("Recovery kit ZIP validation failed.");
                foreach (var entry in verify.Entries)
                {
                    ct.ThrowIfCancellationRequested();
                    using var content = entry.Open();
                    if (!hashes.TryGetValue(entry.FullName, out var expected) ||
                        !CryptographicOperations.FixedTimeEquals(expected, SHA256.HashData(content)))
                        throw new IOException("Recovery kit asset readback differs: " + entry.FullName);
                }
            }
            if (!MaintenancePaths.IsOrdinaryLocalPath(parent, allowRemovable: true) ||
                !MaintenancePaths.IsOrdinaryLocalPath(stage, allowRemovable: true) ||
                (File.Exists(destination) && !MaintenancePaths.IsOrdinaryLocalPath(destination, allowRemovable: true)))
                throw new IOException("Recovery kit destination changed during export.");
            // Publication is the commit boundary; no cancellation or false failure after it.
            ct.ThrowIfCancellationRequested();
            File.Move(stage, destination, overwrite: true);
            ownedStage = false;
        }
        finally
        {
            if (ownedStage) try { File.Delete(stage); } catch { }
        }
    }
}
