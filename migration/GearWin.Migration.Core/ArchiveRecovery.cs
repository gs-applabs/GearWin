using System.IO.Compression;
using System.Security.Cryptography;

namespace GearWin.Migration;

// Recovery into a new staging folder only. Never merges into live settings/saves.
// The ZIP is untrusted: reject traversal, aliases, links, duplicate paths and
// expansion beyond explicit limits. Readback proves extracted bytes, not origin.
public static class ArchiveRecovery
{
    private const int MaxEntries = 100000;
    private const long MaxBytes = 256L * 1024 * 1024 * 1024;
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        "COM¹", "COM²", "COM³", "LPT¹", "LPT²", "LPT³", "CONIN$", "CONOUT$"
    };

    internal static string[] SafeSegments(string name)
    {
        var segments = name.Split('/');
        if (segments.Length > 64 || name.Length > 1024 || segments.Any(s =>
            s.Length == 0 || s.Length > 255 || s is "." or ".." ||
            s.EndsWith(' ') || s.EndsWith('.') || Reserved.Contains(s.Split('.')[0].TrimEnd()) ||
            s.Any(c => char.IsControl(c) || c is '\\' or ':' or '<' or '>' or '"' or '|' or '?' or '*')))
            throw new InvalidDataException("Unsafe archive entry path.");
        return segments;
    }

    private static void CheckAncestors(string path)
    {
        for (DirectoryInfo? d = new(path); d != null; d = d.Parent)
            if ((d.Attributes & FileAttributes.ReparsePoint) != 0 ||
                (OperatingSystem.IsLinux() && !LinuxTransferFile.IsExpectedType(d.FullName, true)))
                throw new IOException("Redirected or unsupported directory.");
    }

    public static TransferCopyResult ExtractToNewFolder(string zipPath, string destination, CancellationToken ct = default)
    {
        string? output = null;
        long files = 0, bytes = 0;
        try
        {
            ct.ThrowIfCancellationRequested();
            if (!OperatingSystem.IsWindows() && !LinuxTransferFile.Supported)
                throw new IOException("Archive recovery requires Windows or Linux x64 with statx.");
            if (!Path.IsPathFullyQualified(zipPath) || !Path.IsPathFullyQualified(destination))
                throw new IOException("Select absolute paths.");
            zipPath = Path.GetFullPath(zipPath);
            destination = Path.GetFullPath(destination);
            CheckAncestors(destination);
            CheckAncestors(Path.GetDirectoryName(zipPath)!);
            if ((File.GetAttributes(zipPath) & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) != 0)
                throw new IOException("Archive is not an ordinary file.");
            using var input = OperatingSystem.IsLinux() ? LinuxTransferFile.OpenRegularRead(zipPath) :
                new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var archive = new ZipArchive(input, ZipArchiveMode.Read);
            if (archive.Entries.Count == 0 || archive.Entries.Count > MaxEntries) throw new InvalidDataException("Archive entry count outside limits.");
            var paths = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var explicitPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var canonicalPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var entries = new List<(ZipArchiveEntry Entry, string[] Parts, bool Directory)>();
            long declared = 0;
            foreach (var entry in archive.Entries)
            {
                ct.ThrowIfCancellationRequested();
                bool directory = entry.FullName.EndsWith('/');
                var parts = SafeSegments(directory ? entry.FullName[..^1] : entry.FullName);
                int type = (entry.ExternalAttributes >> 16) & 0xf000;
                if ((entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 ||
                    (type != 0 && type != (directory ? 0x4000 : 0x8000)) || (directory && entry.Length != 0))
                    throw new InvalidDataException("Archive contains non-regular entries.");
                string key = string.Join('/', parts);
                if (!explicitPaths.Add(key)) throw new InvalidDataException("Duplicate archive entry.");
                for (int i = 1; i <= parts.Length; i++)
                {
                    string prefix = string.Join("/", parts, 0, i);
                    bool isDir = i < parts.Length || directory;
                    if (canonicalPaths.TryGetValue(prefix, out string? spelling) && spelling != prefix)
                        throw new InvalidDataException("Archive contains case-aliased paths.");
                    canonicalPaths[prefix] = prefix;
                    if (paths.TryGetValue(prefix, out bool existing) && (existing != isDir || !isDir))
                        throw new InvalidDataException("Conflicting archive paths.");
                    paths[prefix] = isDir;
                }
                declared = checked(declared + entry.Length);
                if (declared > MaxBytes || paths.Count > MaxEntries) throw new InvalidDataException("Archive expansion exceeds safety limit.");
                entries.Add((entry, parts, directory));
            }
            var volume = DriveInfo.GetDrives().Where(d =>
            {
                string root = Path.TrimEndingDirectorySeparator(d.Name);
                var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                return destination.Equals(root, cmp) || destination.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar, cmp);
            }).OrderByDescending(d => d.Name.Length).FirstOrDefault();
            if (volume == null || declared > volume.AvailableFreeSpace) throw new IOException("Insufficient or unknown destination capacity.");
            string final = Path.Combine(destination, "GearWin-recovered-" + Guid.NewGuid().ToString("N"));
            string stage = final + ".incomplete";
            if (Directory.Exists(stage) || File.Exists(stage)) throw new IOException("Recovery staging path already exists.");
            Directory.CreateDirectory(stage);
            output = stage;
            var buffer = new byte[128 * 1024];
            foreach (var item in entries)
            {
                ct.ThrowIfCancellationRequested();
                string path = item.Parts.Aggregate(stage, Path.Combine);
                string parent = Path.GetDirectoryName(path)!;
                // Walk each component instead of letting CreateDirectory follow an existing link.
                string current = stage;
                for (int i = 0; i < item.Parts.Length - (item.Directory ? 0 : 1); i++)
                {
                    CheckAncestors(current);
                    current = Path.Combine(current, item.Parts[i]);
                    Directory.CreateDirectory(current);
                    CheckAncestors(current);
                }
                if (item.Directory) continue;
                CheckAncestors(parent);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long count = 0;
                using (var src = item.Entry.Open())
                using (var dst = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    int n;
                    while ((n = src.Read(buffer)) != 0)
                    {
                        ct.ThrowIfCancellationRequested();
                        count = checked(count + n);
                        if (count > item.Entry.Length || count > MaxBytes - bytes) throw new InvalidDataException("Entry expanded beyond declared size.");
                        dst.Write(buffer, 0, n);
                        hash.AppendData(buffer, 0, n);
                    }
                    dst.Flush(flushToDisk: true);
                }
                if (count != item.Entry.Length) throw new InvalidDataException("Entry size mismatch.");
                byte[] expected = hash.GetHashAndReset();
                CheckAncestors(parent);
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Recovered file redirected.");
                using (var verify = OperatingSystem.IsLinux() ? LinuxTransferFile.OpenRegularRead(path) :
                    new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    int n;
                    while ((n = verify.Read(buffer)) != 0) { ct.ThrowIfCancellationRequested(); hash.AppendData(buffer, 0, n); }
                }
                if (!CryptographicOperations.FixedTimeEquals(expected, hash.GetHashAndReset()))
                    throw new IOException("Recovered entry differs from archive bytes.");
                files++;
                bytes = checked(bytes + count);
            }
            ct.ThrowIfCancellationRequested();
            CheckAncestors(stage);
            Directory.Move(stage, final);
            return new(true, final, files, bytes, "Archive contents recovered and verified into a new folder. No live application settings were changed.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        { return new(false, output, files, bytes, "Canceled; any staging folder is incomplete."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or OverflowException or System.Security.SecurityException)
        { return new(false, output, files, bytes, "Recovery incomplete: " + ex.Message); }
    }
}
