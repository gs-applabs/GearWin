using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

namespace OptimizerWpf.Services;

// Read-only ZIP metadata preview, not a trust verdict or permission to extract.
// Game-specific layouts must be reviewed separately. No scripts or files executed.
internal static class ModPackagePreflight
{
    internal const int MaxEntries = 5000;
    internal const long MaxArchiveBytes = 256L * 1024 * 1024;
    internal const long MaxFileBytes = 512L * 1024 * 1024;
    internal const long MaxTotalBytes = 2L * 1024 * 1024 * 1024;
    internal enum TargetState { New, ExistingFile, Blocked }
    internal sealed record Row(string RelativePath, long Bytes, TargetState State);
    internal sealed record Result(IReadOnlyList<Row> Files, long Bytes)
    {
        internal int Conflicts => Files.Count(x => x.State == TargetState.ExistingFile);
        internal int Blocked => Files.Count(x => x.State == TargetState.Blocked);
    }

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        "CONIN$", "CONOUT$", "COM¹", "COM²", "COM³", "LPT¹", "LPT²", "LPT³"
    };

    internal static string? RelativePath(string name, bool directory)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 512 || name.Contains('\\')) return null;
        if (directory) name = name.TrimEnd('/');
        var parts = name.Split('/');
        if (parts.Length > 32) return null;
        foreach (var part in parts)
        {
            if (part.Length == 0 || part.Length > 120 || part is "." or ".." ||
                part.EndsWith('.') || part.EndsWith(' ') ||
                part.Any(ch => char.IsControl(ch) || "<>:\"|?*".Contains(ch)) ||
                Reserved.Contains(part.Split('.')[0].TrimEnd(' '))) return null;
        }
        return string.Join("/", parts);
    }

    internal static Result Inspect(Stream input, Func<string, TargetState> classify, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!input.CanSeek || input.Length <= 0 || input.Length > MaxArchiveBytes)
            throw new InvalidDataException("Archive size outside preview limits.");
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count > MaxEntries) throw new InvalidDataException("Too many archive entries.");
        var files = new List<Row>();
        var explicitPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var filePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directoryPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            bool directory = entry.FullName.EndsWith('/');
            var relative = RelativePath(entry.FullName, directory)
                ?? throw new InvalidDataException("Unsafe archive path.");
            var unixType = (entry.ExternalAttributes >> 16) & 0xF000;
            if (unixType != 0 && unixType != (directory ? 0x4000 : 0x8000) ||
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Unsupported archive entry type.");
            if (!explicitPaths.Add(relative)) throw new InvalidDataException("Duplicate archive path.");
            var parts = relative.Split('/');
            for (int i = 1; i < parts.Length; i++)
            {
                var parent = string.Join("/", parts.Take(i));
                if (filePaths.Contains(parent)) throw new InvalidDataException("File/directory collision.");
                directoryPaths.Add(parent);
            }
            if (directory)
            {
                if (entry.Length != 0 || filePaths.Contains(relative)) throw new InvalidDataException("Invalid directory entry.");
                directoryPaths.Add(relative);
                continue;
            }
            if (directoryPaths.Contains(relative)) throw new InvalidDataException("File/directory collision.");
            filePaths.Add(relative);
            if (entry.Length < 0 || entry.Length > MaxFileBytes || entry.Length > MaxTotalBytes - total)
                throw new InvalidDataException("Expanded size exceeds preview limits.");
            total += entry.Length;
            files.Add(new(relative, entry.Length, classify(relative)));
        }
        ct.ThrowIfCancellationRequested();
        if (files.Count == 0) throw new InvalidDataException("No files to preview.");
        return new(files.AsReadOnly(), total);
    }

    internal static Result InspectPackage(GameEntry game, string archivePath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (GameLibraryService.FavoriteKey(game) == null ||
            !MaintenancePaths.IsOrdinaryLocalPath(game.InstallDir) || !Directory.Exists(game.InstallDir))
            throw new InvalidDataException("Game directory unavailable.");
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(game.InstallDir));
        if (string.Equals(root, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(root)!), StringComparison.OrdinalIgnoreCase) ||
            MaintenancePaths.IsProtectedMaintenancePath(root))
            throw new InvalidDataException("Game directory excluded.");
        if (!string.Equals(Path.GetExtension(archivePath), ".zip", StringComparison.OrdinalIgnoreCase) ||
            !MaintenancePaths.IsOrdinaryLocalPath(archivePath))
            throw new InvalidDataException("Select an ordinary local ZIP file.");
        using var stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Inspect(stream, relative =>
        {
            var target = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!MaintenancePaths.IsWithin(root, target) || MaintenancePaths.IsProtectedMaintenancePath(target))
                return TargetState.Blocked;
            // Check every existing ancestor; missing descendants are not permission to create them.
            var parts = relative.Split('/');
            var current = root;
            for (int i = 0; i < parts.Length; i++)
            {
                current = Path.Combine(current, parts[i]);
                var state = MaintenancePaths.ClassifyLocalPath(current);
                if (state == MaintenancePaths.PathStatus.Missing) return TargetState.New;
                if (state != MaintenancePaths.PathStatus.Ordinary) return TargetState.Blocked;
                if (i < parts.Length - 1 && !Directory.Exists(current)) return TargetState.Blocked;
            }
            return File.Exists(target) ? TargetState.ExistingFile : TargetState.Blocked;
        }, ct);
    }
}
