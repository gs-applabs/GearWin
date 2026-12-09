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

    private static Entry Describe(string root, string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        return new Entry(System.IO.Path.GetRelativePath(root, file).Replace('\\', '/'), stream.Length,
            Convert.ToHexString(SHA256.HashData(stream)));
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
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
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
