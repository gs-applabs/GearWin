using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Threading;

namespace OptimizerWpf.Services
{
    // Metadata-only inspection. Never writes to a disk, copies a file or follows junctions.
    public sealed record TransferCheck(bool Ready, long FileCount, long ByteCount, int SkippedLinks, string Message);

    public sealed record TransferCopyResult(bool Complete, long Files, long Bytes, string Message);

    public static class TransferPreflight
    {
        internal static System.Threading.Tasks.Task<TransferCheck> InspectAsync(string sourcePath, string targetPath, CancellationToken ct = default) =>
            GearWinCore.RunAsync(CoreWork.TransferScan, () => System.Threading.Tasks.Task.Run(() => Inspect(sourcePath, targetPath, ct: ct), ct), ct: ct);

        private static bool HasUnredirectedAncestors(string path)
        {
            for (DirectoryInfo? directory = new DirectoryInfo(path); directory != null; directory = directory.Parent)
                if ((File.GetAttributes(directory.FullName) & FileAttributes.ReparsePoint) != 0) return false;
            return true;
        }

        // Missing paths are expected; access failures must remain failures, not
        // be treated as absence (File.Exists suppresses access errors).
        private static FileAttributes? ExistingAttributes(string path)
        {
            try { return File.GetAttributes(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        // Conservative portable component policy: reject Windows device aliases,
        // alternate-stream syntax and names that normalize differently on Windows.
        internal static bool IsPortableName(string name)
        {
            if (string.IsNullOrEmpty(name) || name is "." or ".." || name.EndsWith(' ') || name.EndsWith('.') ||
                name.Length > 255) return false;
            foreach (char ch in name)
                if (char.IsControl(ch) || "<>:\"/\\|?*".Contains(ch)) return false;
            string stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") return false;
            if (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                stem.StartsWith("LPT", StringComparison.Ordinal)) && "123456789¹²³".Contains(stem[3])) return false;
            return true;
        }

        internal static bool FitsDestinationFileSystem(long bytes, string format) =>
            bytes >= 0 && (!string.Equals(format, "FAT32", StringComparison.OrdinalIgnoreCase) || bytes <= uint.MaxValue);

        private sealed record Entry(string Relative, bool Directory, long Length, DateTime ModifiedUtc);

        public static TransferCheck Inspect(string sourcePath, string targetPath, int maxEntries = 100000, CancellationToken ct = default)
            => InspectCore(sourcePath, targetPath, maxEntries, ct, null);

        private static TransferCheck InspectCore(string sourcePath, string targetPath, int maxEntries, CancellationToken ct, List<Entry>? plan)
        {
            ct.ThrowIfCancellationRequested();
            static TransferCheck Fail(string reason) => new(false, 0, 0, 0, reason);
            if (maxEntries < 1 || string.IsNullOrWhiteSpace(sourcePath) || string.IsNullOrWhiteSpace(targetPath))
                return Fail("Select source and destination folders.");
            try
            {
                if (!Path.IsPathFullyQualified(sourcePath) || !Path.IsPathFullyQualified(targetPath))
                    return Fail("Select absolute folder paths.");
                string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourcePath));
                string target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetPath));
                bool Under(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase) ||
                    MaintenancePaths.IsWithin(a, b);
                if (!Directory.Exists(source) || !Directory.Exists(target))
                    return Fail("The selected folders must exist.");
                if (Under(source, target) || Under(target, source))
                    return Fail("Source and destination must not overlap.");
                if (!HasUnredirectedAncestors(source) || !HasUnredirectedAncestors(target))
                    return Fail("Linked folder roots or ancestors are not permitted.");

                var drive = new DriveInfo(Path.GetPathRoot(target) ?? throw new IOException("Unknown destination volume."));
                string format = drive.DriveFormat;
                var stack = new Stack<string>();
                stack.Push(source);
                var relativeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long files = 0, bytes = 0;
                int entries = 0, skipped = 0;
                while (stack.Count > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    string directory = stack.Pop();
                    if (!HasUnredirectedAncestors(directory)) return new(false, files, bytes, skipped, "Folder changed or redirected during scan.");
                    foreach (string path in Directory.EnumerateFileSystemEntries(directory))
                    {
                        ct.ThrowIfCancellationRequested();
                        if (++entries > maxEntries)
                            return new(false, files, bytes, skipped, "Scan limit reached. Inspect the folder manually.");
                        var attributes = File.GetAttributes(path);
                        if ((attributes & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                        if (!IsPortableName(Path.GetFileName(path)))
                            return new(false, files, bytes, skipped, "Source name is not portable across destination filesystems.");
                        string relative = Path.GetRelativePath(source, path);
                        if (!relativeNames.Add(relative))
                            return new(false, files, bytes, skipped, "Source names collide on a case-insensitive destination.");
                        string proposed = Path.Combine(target, relative);
                        bool isDirectory = (attributes & FileAttributes.Directory) != 0;
                        if (ExistingAttributes(proposed) is FileAttributes existing)
                        {
                            if ((existing & FileAttributes.ReparsePoint) != 0)
                                return new(false, files, bytes, skipped, "Destination contains a linked entry in the transfer path.");
                            if (!isDirectory || (existing & FileAttributes.Directory) == 0)
                                return new(false, files, bytes, skipped, "Destination already contains a conflicting entry. No overwrite is permitted by preflight.");
                        }
                        if (isDirectory)
                        {
                            plan?.Add(new(relative, true, 0, default));
                            stack.Push(path);
                        }
                        else
                        {
                            var info = new FileInfo(path);
                            if (!FitsDestinationFileSystem(info.Length, format))
                                return new(false, files, bytes, skipped, "A source file exceeds the destination filesystem size limit.");
                            if ((attributes & (FileAttributes.Encrypted | FileAttributes.Offline)) != 0)
                                return new(false, files, bytes, skipped, "Encrypted or offline source files require manual transfer.");
                            files = checked(files + 1);
                            bytes = checked(bytes + info.Length);
                            plan?.Add(new(relative, false, info.Length, info.LastWriteTimeUtc));
                        }
                    }
                }
                ct.ThrowIfCancellationRequested();
                // Recheck target ancestors after the potentially long source enumeration.
                if (!Directory.Exists(target) || !HasUnredirectedAncestors(target))
                    return new(false, files, bytes, skipped, "Destination folder changed or redirected during scan.");
                string? root = Path.GetPathRoot(target);
                if (root is null) return Fail("Unknown destination volume.");
                var free = drive.AvailableFreeSpace;
                ct.ThrowIfCancellationRequested();
                if (bytes > free)
                    return new(false, files, bytes, skipped, "Insufficient available destination space.");
                if (skipped != 0)
                    return new(false, files, bytes, skipped, "Linked files/directories were skipped. Review before copying.");
                return new(true, files, bytes, skipped,
                    "Metadata, destination conflicts and free space checked only. No files were copied or written. Destination write permission, source file readability and post-copy integrity have not been verified.");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or OverflowException)
            {
                return Fail("Check was incomplete: " + e.Message);
            }
        }

        // Explicit local copy. Same bounded traversal as the preview, no overwrite,
        // no source deletion. Verified files survive cancellation/partial failure.
        internal static Task<TransferCopyResult> CopyAsync(string sourcePath, string targetPath, CancellationToken ct = default) =>
            GearWinCore.RunAsync(CoreWork.Backup, () => Task.Run(() => Copy(sourcePath, targetPath, ct), ct), ct: ct);

        internal static TransferCopyResult Copy(string sourcePath, string targetPath, CancellationToken ct = default)
        {
            long files = 0, bytes = 0;
            try
            {
                ct.ThrowIfCancellationRequested();
                if (!MaintenancePaths.IsOrdinaryLocalPath(sourcePath, true) ||
                    !MaintenancePaths.IsOrdinaryLocalPath(targetPath, true))
                    return new(false, 0, 0, "Copy requires ordinary local or removable folders.");
                string source = Path.GetFullPath(sourcePath), target = Path.GetFullPath(targetPath);
                var plan = new List<Entry>();
                var check = InspectCore(source, target, 100000, ct, plan);
                if (!check.Ready) return new(false, 0, 0, check.Message);
                var buffer = new byte[128 * 1024];
                foreach (var entry in plan)
                {
                    ct.ThrowIfCancellationRequested();
                    string from = Path.Combine(source, entry.Relative), to = Path.Combine(target, entry.Relative);
                    if (!MaintenancePaths.IsWithin(source, from) || !MaintenancePaths.IsWithin(target, to) ||
                        !MaintenancePaths.IsOrdinaryLocalPath(from, true) ||
                        !MaintenancePaths.IsOrdinaryLocalPath(Path.GetDirectoryName(to)!, true))
                        throw new IOException("Transfer path changed or became unsafe.");
                    if (entry.Directory)
                    {
                        if (ExistingAttributes(to) is FileAttributes attributes &&
                            ((attributes & FileAttributes.Directory) == 0 || (attributes & FileAttributes.ReparsePoint) != 0))
                            throw new IOException("Destination directory conflicts with an existing entry.");
                        Directory.CreateDirectory(to);
                        if (!MaintenancePaths.IsOrdinaryLocalPath(to, true)) throw new IOException("Destination directory redirected.");
                        continue;
                    }
                    if (ExistingAttributes(to) != null) throw new IOException("Destination file already exists.");
                    string stage = Path.Combine(Path.GetDirectoryName(to)!, ".gearwin-" + Guid.NewGuid().ToString("N") + ".partial");
                    bool staged = false;
                    try
                    {
                        using var input = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read);
                        if (input.Length != entry.Length || File.GetLastWriteTimeUtc(from) != entry.ModifiedUtc)
                            throw new IOException("Source file changed after preflight.");
                        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                        long copied = 0;
                        using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            staged = true;
                            int read;
                            while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
                            {
                                ct.ThrowIfCancellationRequested();
                                copied = checked(copied + read);
                                if (copied > entry.Length) throw new IOException("Source length changed.");
                                hash.AppendData(buffer, 0, read);
                                output.Write(buffer, 0, read);
                            }
                            output.Flush(flushToDisk: true);
                        }
                        if (copied != entry.Length || input.Length != entry.Length ||
                            File.GetLastWriteTimeUtc(from) != entry.ModifiedUtc)
                            throw new IOException("Source file changed during copy.");
                        byte[] expected = hash.GetHashAndReset();
                        if (!MaintenancePaths.IsOrdinaryLocalPath(stage, true)) throw new IOException("Staging path redirected.");
                        using (var verify = new FileStream(stage, FileMode.Open, FileAccess.Read, FileShare.Read))
                        using (var actual = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                        {
                            int read;
                            while ((read = verify.Read(buffer, 0, buffer.Length)) != 0)
                            {
                                ct.ThrowIfCancellationRequested();
                                actual.AppendData(buffer, 0, read);
                            }
                            if (verify.Length != copied || !CryptographicOperations.FixedTimeEquals(expected, actual.GetHashAndReset()))
                                throw new IOException("Copied file integrity could not be verified.");
                        }
                        ct.ThrowIfCancellationRequested();
                        if (!MaintenancePaths.IsOrdinaryLocalPath(stage, true) ||
                            !MaintenancePaths.IsOrdinaryLocalPath(Path.GetDirectoryName(to)!, true))
                            throw new IOException("Destination path changed.");
                        File.SetLastWriteTimeUtc(stage, entry.ModifiedUtc);
                        File.Move(stage, to, overwrite: false);
                        staged = false;
                        files++;
                        bytes = checked(bytes + copied);
                    }
                    finally
                    {
                        if (staged)
                        {
                            try { if (MaintenancePaths.IsOrdinaryLocalPath(stage, true)) File.Delete(stage); }
                            catch (IOException) { }
                            catch (UnauthorizedAccessException) { }
                        }
                    }
                }
                return new(true, files, bytes, "Copied and SHA-256 verified file contents. Permissions, alternate streams and application settings were not migrated.");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new(false, files, bytes, "Canceled. Previously verified files remain; review the destination before retrying.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or OverflowException or CryptographicException)
            {
                return new(false, files, bytes, "Transfer incomplete. Previously verified files remain; inspect the destination. " + ex.Message);
            }
        }
    }
}
