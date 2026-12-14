using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace OptimizerWpf.Services;

internal sealed record SaveReturnItem(string Source, string Root, string Target);
internal sealed record SaveReturnPlan(IReadOnlyList<SaveReturnItem> Missing, int Different, int Same);

// Second step of a save recovery: from the folder the archive was extracted into, copy back only
// the files that are missing from the live save folders. Nothing is ever replaced or deleted; a
// file that differs stays as it is, and the archived version stays in the extracted folder.
internal static class GameSaveReturn
{
    private const int MaxFiles = 100000;

    internal static SaveReturnPlan Plan(string extracted, IEnumerable<string> roots)
    {
        var missing = new List<SaveReturnItem>();
        int different = 0, same = 0, seen = 0;
        foreach (var root in roots.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            // The archive stores each save folder under its own folder name.
            var source = Path.Combine(extracted, Path.GetFileName(Path.TrimEndingDirectorySeparator(root)));
            if (!Directory.Exists(source)) continue;
            var pending = new Stack<string>();
            pending.Push(source);
            while (pending.TryPop(out var directory))
                foreach (var item in Directory.EnumerateFileSystemEntries(directory))
                {
                    if (++seen > MaxFiles || !MaintenancePaths.IsOrdinaryLocalPath(item, allowRemovable: true))
                        throw new IOException("Invalid or oversized recovery folder.");
                    if ((File.GetAttributes(item) & FileAttributes.Directory) != 0) { pending.Push(item); continue; }
                    var target = Path.Combine(root, Path.GetRelativePath(source, item));
                    if (!File.Exists(target) && !Directory.Exists(target)) missing.Add(new(item, root, target));
                    else if (File.Exists(target) && SameBytes(item, target)) same++;
                    else different++;
                }
        }
        return new(missing, different, same);
    }

    internal static (int Copied, int Failed) CopyMissing(SaveReturnPlan plan)
    {
        int copied = 0, failed = 0;
        foreach (var item in plan.Missing)
        {
            try
            {
                if (!MaintenancePaths.IsWithin(item.Root, item.Target)) { failed++; continue; }
                EnsureOrdinaryParents(item.Root, Path.GetDirectoryName(item.Target)!);
                File.Copy(item.Source, item.Target, overwrite: false);
                copied++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed++; }
        }
        return (copied, failed);
    }

    // Creates one level at a time, so an existing link is never followed into another place.
    private static void EnsureOrdinaryParents(string root, string directory)
    {
        var chain = new Stack<string>();
        for (var current = directory; current != null; current = Path.GetDirectoryName(current))
        {
            chain.Push(current);
            if (string.Equals(current, Path.TrimEndingDirectorySeparator(root), StringComparison.OrdinalIgnoreCase)) break;
        }
        foreach (var level in chain)
        {
            if (!Directory.Exists(level))
            {
                var parent = Path.GetDirectoryName(level);
                if (parent == null || !MaintenancePaths.IsOrdinaryLocalPath(parent)) throw new IOException("Redirected save folder.");
                Directory.CreateDirectory(level);
            }
            if (!MaintenancePaths.IsOrdinaryLocalPath(level)) throw new IOException("Redirected save folder.");
        }
    }

    private static bool SameBytes(string first, string second)
    {
        try
        {
            using var a = new FileStream(first, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var b = new FileStream(second, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return a.Length == b.Length && SHA256.HashData(a).AsSpan().SequenceEqual(SHA256.HashData(b));
        }
        // A file that cannot be read is treated as different: it is left alone either way.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
