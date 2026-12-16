using System;
using System.IO;
using System.Collections.Generic;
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

    internal sealed record KitEntry(string Name, long Bytes, string Sha256, bool MatchesInstalled);
    internal sealed record KitInspection(IReadOnlyList<KitEntry> Entries)
    {
        internal bool AllMatchInstalled => Entries.All(e => e.MatchesInstalled);
    }

    // Read-only inspection of a user-selected kit. Never extract or execute it.
    // The local installation is a comparison baseline, not a publisher signature.
    internal static KitInspection Inspect(string sourceFolder, string archive, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!string.Equals(Path.GetExtension(archive), ".zip", StringComparison.OrdinalIgnoreCase) ||
            !MaintenancePaths.IsOrdinaryLocalPath(archive, allowRemovable: true))
            throw new IOException("Choose an ordinary local recovery kit ZIP.");
        using var stream = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length <= 0 || stream.Length > 4 * MaxAssetBytes + 1024 * 1024)
            throw new InvalidDataException("Recovery kit archive exceeds its size limit.");
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        if (zip.Entries.Count != Assets.Length ||
            !zip.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal)
                .SequenceEqual(Assets.OrderBy(n => n, StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException("Unexpected, duplicate or missing recovery kit entries.");
        var rows = new System.Collections.Generic.List<KitEntry>();
        foreach (var name in Assets)
        {
            ct.ThrowIfCancellationRequested();
            var entry = zip.GetEntry(name)!;
            if (entry.Length <= 0 || entry.Length > MaxAssetBytes)
                throw new InvalidDataException("Invalid kit entry size.");
            using var content = entry.Open();
            var (bytes, hash) = ReadHash(content, ct);
            if (bytes != entry.Length) throw new InvalidDataException("Kit entry size mismatch.");
            var installed = Path.Combine(sourceFolder, name);
            bool matches = false;
            if (File.Exists(installed) && MaintenancePaths.IsOrdinaryLocalPath(installed))
            {
                using var baseline = new FileStream(installed, FileMode.Open, FileAccess.Read, FileShare.Read);
                var (baselineBytes, baselineHash) = ReadHash(baseline, ct);
                matches = baselineBytes == bytes && CryptographicOperations.FixedTimeEquals(hash, baselineHash);
            }
            rows.Add(new(name, bytes, Convert.ToHexString(hash), matches));
        }
        return new(rows.AsReadOnly());
    }

    private static (long Bytes, byte[] Hash) ReadHash(Stream input, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[32768];
        long bytes = 0;
        int n;
        while ((n = input.Read(buffer, 0, buffer.Length)) != 0)
        {
            ct.ThrowIfCancellationRequested();
            bytes += n;
            if (bytes > MaxAssetBytes) throw new InvalidDataException("Kit entry exceeds its read budget.");
            hash.AppendData(buffer, 0, n);
        }
        return (bytes, hash.GetHashAndReset());
    }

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
