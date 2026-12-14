using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace OptimizerWpf.Services;

// Shared conservative filesystem checks for existing maintenance tools. These checks are
// defense in depth, not a handle-based guarantee against concurrent reparse-point substitution.
internal static class MaintenancePaths
{
    internal static bool IsOrdinaryLocalPath(string path) => IsOrdinaryLocalPath(path, allowRemovable: false);

    internal enum PathStatus { Ordinary, Missing, Excluded, Unavailable }

    internal static bool IsOrdinaryLocalPath(string path, bool allowRemovable) =>
        ClassifyLocalPath(path, allowRemovable) == PathStatus.Ordinary;

    internal static PathStatus ClassifyLocalPath(string path, bool allowRemovable = false)
    {
        try
        {
            if (!Path.IsPathFullyQualified(path)) return PathStatus.Excluded;
            var full = Path.GetFullPath(path);
            if (!System.Text.RegularExpressions.Regex.IsMatch(full, @"^[A-Za-z]:\\")) return PathStatus.Excluded;
            var root = Path.GetPathRoot(full)!;
            var drive = new DriveInfo(root);
            if (drive.DriveType != DriveType.Fixed && !(allowRemovable && drive.DriveType == DriveType.Removable)) return PathStatus.Excluded;
            if (!drive.IsReady) return PathStatus.Unavailable;
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) return PathStatus.Excluded;
            var current = root;
            foreach (var part in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.Contains(':')) return PathStatus.Excluded; // no alternate data streams
                current = Path.Combine(current, part);
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return PathStatus.Excluded;
            }
            return PathStatus.Ordinary;
        }
        catch (FileNotFoundException) { return PathStatus.Missing; }
        catch (DirectoryNotFoundException) { return PathStatus.Missing; }
        catch { return PathStatus.Unavailable; }
    }

    internal static bool IsWithin(string root, string candidate)
    {
        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var prefix = Path.EndsInDirectorySeparator(fullRoot) ? fullRoot : fullRoot + Path.DirectorySeparatorChar;
        return Path.GetFullPath(candidate).StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    // Preserve user shortcuts and known suite/PowerToys data, including
    // old installer staging inside temp. Use path components, not substring
    // matches (e.g. "MyGearWinNotes" is not a protected product directory).
    private static readonly HashSet<string> ProtectedComponents = new(StringComparer.OrdinalIgnoreCase)
    {
        "GearWin", "OptimizerWpf", "Opsis", "Opsis Desktop Customization", "OpsisDesktopCustomization",
        "OpsisNewsCrawler", "Opsis Media Player Pro", "Waveframe", "Chronologio", "ENFIA Pro",
        "PowerToys", "Microsoft PowerToys", "Microsoft.PowerToys", "Microsoft.PowerToys_8wekyb3d8bbwe"
    };

    internal static bool IsProtectedMaintenancePath(string path)
    {
        try
        {
            var full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));
            return full.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries).Any(ProtectedComponents.Contains) ||
                Path.GetExtension(full).Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                Path.GetExtension(full).Equals(".url", StringComparison.OrdinalIgnoreCase) ||
                Path.GetExtension(full).Equals(".website", StringComparison.OrdinalIgnoreCase) ||
                Path.GetExtension(full).Equals(DuplicateFileService.ReviewExtension, StringComparison.OrdinalIgnoreCase);
        }
        catch { return true; }
    }

    // Identical traversal and age policy for estimates and execution. Estimates do
    // not open every file exclusively; in-use files can reduce actual removed bytes.
    internal static IEnumerable<string> Candidates(string root, DateTime cutoff, bool recursive, string pattern, Func<string, bool>? exclude, CancellationToken ct, Action? incomplete)
    {
        ct.ThrowIfCancellationRequested();
        if (IsProtectedMaintenancePath(root)) yield break;
        var rootStatus = ClassifyLocalPath(root);
        if (rootStatus != PathStatus.Ordinary)
        {
            if (rootStatus == PathStatus.Unavailable) incomplete?.Invoke();
            yield break;
        }
        if (!Directory.Exists(root)) { incomplete?.Invoke(); yield break; }
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = pending.Pop();
            if (IsProtectedMaintenancePath(dir)) continue;
            var dirStatus = ClassifyLocalPath(dir);
            if (dirStatus != PathStatus.Ordinary)
            {
                if (dirStatus is PathStatus.Missing or PathStatus.Unavailable) incomplete?.Invoke();
                continue;
            }
            string[] files, children;
            try { files = Directory.GetFiles(dir, pattern); } catch { incomplete?.Invoke(); files = Array.Empty<string>(); }
            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                bool eligible;
                try
                {
                    if (!IsWithin(root, file) || IsProtectedMaintenancePath(file)) continue;
                    var status = ClassifyLocalPath(file);
                    if (status is PathStatus.Missing or PathStatus.Unavailable) incomplete?.Invoke();
                    eligible = status == PathStatus.Ordinary && File.GetLastWriteTimeUtc(file) <= cutoff && (exclude == null || !exclude(file));
                }
                catch { incomplete?.Invoke(); eligible = false; }
                if (eligible) yield return file;
            }
            if (!recursive) continue;
            try { children = Directory.GetDirectories(dir); } catch { incomplete?.Invoke(); children = Array.Empty<string>(); }
            foreach (var child in children)
            {
                ct.ThrowIfCancellationRequested();
                if (!IsWithin(root, child) || IsProtectedMaintenancePath(child)) continue;
                var status = ClassifyLocalPath(child);
                if (status is PathStatus.Missing or PathStatus.Unavailable) incomplete?.Invoke();
                if (status == PathStatus.Ordinary) pending.Push(child);
            }
        }
    }

    internal static long MeasureFiles(string root, TimeSpan minAge, bool recursive = true, string pattern = "*",
        Func<string, bool>? exclude = null, DateTime? nowUtc = null, CancellationToken ct = default, Action? incomplete = null)
    {
        long size = 0;
        foreach (var file in Candidates(root, (nowUtc ?? DateTime.UtcNow) - minAge, recursive, pattern, exclude, ct, incomplete))
        {
            try { size += new FileInfo(file).Length; } catch { incomplete?.Invoke(); }
        }
        ct.ThrowIfCancellationRequested();
        return size;
    }

    internal static long CleanFiles(string root, TimeSpan minAge, bool recursive = true, string pattern = "*",
        Func<string, bool>? exclude = null, DateTime? nowUtc = null, Action? incomplete = null)
    {
        long removed = 0;
        var cutoff = (nowUtc ?? DateTime.UtcNow) - minAge;
        foreach (var file in Candidates(root, cutoff, recursive, pattern, exclude, CancellationToken.None, incomplete))
        {
            try
            {
                var full = Path.GetFullPath(file);
                long length;
                bool requested;
                using (var handle = FileShredderService.OpenDuplicateReviewHandle(full, true))
                {
                    if (handle.IsInvalid ||
                        !FileShredderService.GetFileInformationByHandle(handle, out var identity) ||
                        !FileShredderService.SafeIdentity(identity) ||
                        !FileShredderService.ResolvedPathEquals(handle, full))
                    { incomplete?.Invoke(); continue; }
                    var writeTime = DateTime.FromFileTimeUtc(((long)identity.WriteHigh << 32) | identity.WriteLow);
                    if (writeTime > cutoff || (exclude != null && exclude(full)))
                    { incomplete?.Invoke(); continue; }
                    length = checked((long)(((ulong)identity.SizeHigh << 32) | identity.SizeLow));
                    requested = FileShredderService.RemoveMaintenanceFile(handle, full, root, identity);
                }
                // Do not count delete-pending, replacement, inaccessible or unknown paths.
                if (requested && ClassifyLocalPath(full) == PathStatus.Missing) removed += length;
                else incomplete?.Invoke();
            }
            catch { incomplete?.Invoke(); /* inaccessible or active: leave intact */ }
        }
        return removed;
    }

    internal static string? VerifiedUserTemp()
    {
        try
        {
            var expected = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"));
            var actual = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
            return string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase) && IsOrdinaryLocalPath(actual)
                ? actual : null;
        }
        catch { return null; }
    }
}
