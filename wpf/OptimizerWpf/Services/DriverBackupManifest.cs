using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace OptimizerWpf.Services;

// What a driver export contained when it was made. A restore refuses a folder whose files
// changed, or that was exported on another processor architecture.
internal static class DriverBackupManifest
{
    internal const string FileName = "gearwin-drivers.json";
    private const int MaxFiles = 100000;
    private const int MaxManifestBytes = 16 * 1024 * 1024;

    internal sealed record Entry(string Path, long Length, string Sha256);
    internal sealed record Document(int Schema, string Architecture, string Windows, List<Entry> Files);
    internal enum Check { Absent, Valid, Altered, WrongArchitecture }

    private static string Architecture => System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString();

    private static IEnumerable<string> Files(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        int seen = 0;
        while (pending.TryPop(out var directory))
            foreach (var item in Directory.EnumerateFileSystemEntries(directory))
            {
                if (++seen > MaxFiles || !MaintenancePaths.IsOrdinaryLocalPath(item, allowRemovable: true))
                    throw new IOException("Invalid or oversized driver folder.");
                if ((File.GetAttributes(item) & FileAttributes.Directory) != 0) pending.Push(item);
                else if (!System.IO.Path.GetRelativePath(root, item).Equals(FileName, StringComparison.OrdinalIgnoreCase)) yield return item;
            }
    }

    // Read only the actual, non-reparse, single-link file behind the selected path.
    // The existing native handle boundary prevents path substitution from redirecting
    // an elevated import into unrelated files.
    private static FileStream OpenSnapshotFile(string path)
    {
        if (!MaintenancePaths.IsOrdinaryLocalPath(path, allowRemovable: true))
            throw new IOException("Untrusted driver source path.");
        var handle = FileShredderService.OpenDuplicateReviewHandle(path, rename: false);
        try
        {
            if (handle.IsInvalid || !FileShredderService.IsSingleLinkRegularFile(handle) ||
                !FileShredderService.ResolvedPathEquals(handle, Path.GetFullPath(path)))
                throw new IOException("Untrusted driver source file.");
            return new FileStream(handle, FileAccess.Read);
        }
        catch { handle.Dispose(); throw; }
    }

    internal static string? ManifestDigest(string root)
    {
        var path = Path.Combine(root, FileName);
        if (MaintenancePaths.ClassifyLocalPath(path, allowRemovable: true) == MaintenancePaths.PathStatus.Missing)
            return null;
        using var stream = OpenSnapshotFile(path);
        if (stream.Length <= 0 || stream.Length > MaxManifestBytes) throw new IOException("Invalid driver manifest length.");
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    internal static void CopyToProtectedStage(string source, string stage, Check expected, string? digest)
    {
        if (!SecureStorage.IsDirectoryAdminOnlyWritable(stage) ||
            Directory.EnumerateFileSystemEntries(stage).Any() ||
            expected is Check.Altered or Check.WrongArchitecture ||
            (expected == Check.Valid) != (digest != null))
            throw new IOException("Untrusted driver staging directory.");
        const long maxBytes = 32L * 1024 * 1024 * 1024;
        long total = 0;
        var files = Files(source).ToList();
        if (files.Count == 0) throw new IOException("Empty driver source.");
        if (expected == Check.Valid) files.Add(Path.Combine(source, FileName));
        foreach (var file in files)
        {
            var destination = Path.GetFullPath(Path.Combine(stage, Path.GetRelativePath(source, file)));
            if (!MaintenancePaths.IsWithin(stage, destination))
                throw new IOException("Invalid driver staging target.");
            var parent = Path.GetDirectoryName(destination)!;
            Directory.CreateDirectory(parent); // inherit the admin-only staging ACL
            if (!SecureStorage.IsDirectoryAdminOnlyWritable(parent)) throw new IOException("Unsafe staged directory.");
            using (var input = OpenSnapshotFile(file))
            {
                if (input.Length > maxBytes - total) throw new IOException("Driver staging exceeds size limit.");
                total += input.Length;
                using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                input.CopyTo(output);
                output.Flush(flushToDisk: true);
            }
            if (!SecureStorage.IsProtectedFile(destination)) throw new IOException("Untrusted staged driver file.");
        }
        if (ManifestDigest(source) != digest || ManifestDigest(stage) != digest || Verify(stage) != expected)
            throw new IOException("Driver source changed or staging integrity failed.");
        // Legacy imports have no original integrity evidence; record only the
        // new staged snapshot, not an assertion of original authenticity.
        if (expected == Check.Absent) Write(stage);
        if (Verify(stage) != Check.Valid) throw new IOException("Staged driver verification failed.");
    }

    private static Entry Describe(string root, string file)
    {
        using var stream = OpenSnapshotFile(file);
        return new Entry(System.IO.Path.GetRelativePath(root, file).Replace('\\', '/'), stream.Length,
            Convert.ToHexString(SHA256.HashData(stream)));
    }

    // Legacy folders have no original integrity evidence. Bind a consent to the
    // observed content, excluding the manifest created during protected staging.
    // This fingerprint does not establish provenance or driver trust.
    internal static string ContentDigest(string root)
    {
        const long maxBytes = 32L * 1024 * 1024 * 1024;
        long total = 0;
        var entries = new List<Entry>();
        foreach (var file in Files(root))
        {
            using var stream = OpenSnapshotFile(file);
            if (stream.Length > maxBytes - total) throw new IOException("Driver review exceeds size limit.");
            total += stream.Length;
            entries.Add(new Entry(Path.GetRelativePath(root, file).Replace('\\', '/'), stream.Length,
                Convert.ToHexString(SHA256.HashData(stream))));
        }
        if (entries.Count == 0) throw new IOException("Empty driver source.");
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            entries.OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Path, StringComparer.Ordinal).ToArray())));
    }

    internal static void Write(string root)
    {
        var entries = Files(root).Select(file => Describe(root, file)).OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase).ToList();
        if (entries.Count == 0) throw new IOException("Empty driver export.");
        var document = new Document(1, Architecture, Environment.OSVersion.Version.ToString(), entries);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document);
        if (bytes.Length > MaxManifestBytes) throw new IOException("Driver manifest exceeds limit.");
        var target = Path.Combine(root, FileName);
        var stage = Path.Combine(root, ".gearwin-manifest-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool owned = false;
        try
        {
            using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                owned = true;
                output.Write(bytes);
                output.Flush(flushToDisk: true);
            }
            File.Move(stage, target, overwrite: false);
            owned = false;
        }
        finally
        {
            if (owned)
                try { File.Delete(stage); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    // Absent means an export made by an earlier version; it keeps the previous behaviour.
    internal static Check Verify(string root)
    {
        try
        {
            if (!MaintenancePaths.IsOrdinaryLocalPath(root, allowRemovable: true)) return Check.Altered;
            var path = Path.Combine(root, FileName);
            // File.Exists suppresses access errors. Only confirmed absence permits legacy handling.
            var status = MaintenancePaths.ClassifyLocalPath(path, allowRemovable: true);
            if (status == MaintenancePaths.PathStatus.Missing) return Check.Absent;
            if (status != MaintenancePaths.PathStatus.Ordinary) return Check.Altered;
            using var stream = OpenSnapshotFile(path);
            if (stream.Length <= 0 || stream.Length > MaxManifestBytes) return Check.Altered;
            var document = JsonSerializer.Deserialize<Document>(stream);
            if (document is not { Schema: 1, Files.Count: > 0 } ||
                document.Files.Count > MaxFiles || string.IsNullOrWhiteSpace(document.Architecture) ||
                string.IsNullOrWhiteSpace(document.Windows)) return Check.Altered;
            if (!document.Architecture.Equals(Architecture, StringComparison.OrdinalIgnoreCase)) return Check.WrongArchitecture;
            if (document.Files.Any(entry => entry == null || string.IsNullOrWhiteSpace(entry.Path) ||
                entry.Length < 0 || entry.Sha256 == null || entry.Sha256.Length != 64 ||
                !entry.Sha256.All(Uri.IsHexDigit))) return Check.Altered;
            var expected = document.Files.ToDictionary(e => e.Path, StringComparer.OrdinalIgnoreCase);
            int matched = 0;
            foreach (var file in Files(root))
            {
                var actual = Describe(root, file);
                if (!expected.TryGetValue(actual.Path, out var entry) || entry.Length != actual.Length ||
                    !entry.Sha256.Equals(actual.Sha256, StringComparison.OrdinalIgnoreCase)) return Check.Altered;
                matched++;
            }
            return matched == expected.Count ? Check.Valid : Check.Altered;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return Check.Altered;
        }
    }
}
