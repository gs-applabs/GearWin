using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Threading;

namespace GearWin.Migration
{
    // Metadata-only inspection. Never writes to a disk, copies a file or follows junctions.
    public sealed record TransferCheck(bool Ready, long FileCount, long ByteCount, int SkippedLinks, string Message);

    public sealed record TransferCopyResult(bool Complete, string? OutputDirectory, long CopiedFiles, long CopiedBytes, string Message);

    public static class FileTransfer
    {
        private static bool HasUnredirectedAncestors(string path)
        {
            for (DirectoryInfo? directory = new DirectoryInfo(path); directory != null; directory = directory.Parent)
                if ((File.GetAttributes(directory.FullName) & FileAttributes.ReparsePoint) != 0) return false;
            return true;
        }

        public static TransferCheck Inspect(string sourcePath, string targetPath, int maxEntries = 100000, CancellationToken ct = default)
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
                bool Under(string a, string b)
                {
                    var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                    return a.Equals(b, comparison) || a.StartsWith(Path.EndsInDirectorySeparator(b) ? b : b + Path.DirectorySeparatorChar, comparison);
                }
                if (!Directory.Exists(source) || !Directory.Exists(target))
                    return Fail("The selected folders must exist.");
                if (Under(source, target) || Under(target, source))
                    return Fail("Source and destination must not overlap.");
                if (!HasUnredirectedAncestors(source) || !HasUnredirectedAncestors(target))
                    return Fail("Linked folder roots or ancestors are not permitted.");

                var stack = new Stack<string>();
                stack.Push(source);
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
                        if ((attributes & FileAttributes.Directory) != 0) stack.Push(path);
                        else
                        {
                            files = checked(files + 1);
                            bytes = checked(bytes + new FileInfo(path).Length);
                        }
                    }
                }
                ct.ThrowIfCancellationRequested();
                // Recheck target ancestors after the potentially long source enumeration.
                if (!Directory.Exists(target) || !HasUnredirectedAncestors(target))
                    return new(false, files, bytes, skipped, "Destination folder changed or redirected during scan.");
                string? root = Path.GetPathRoot(target);
                if (root is null) return Fail("Unknown destination volume.");
                var free = new DriveInfo(root).AvailableFreeSpace;
                ct.ThrowIfCancellationRequested();
                if (bytes > free)
                    return new(false, files, bytes, skipped, "Insufficient available destination space.");
                if (skipped != 0)
                    return new(false, files, bytes, skipped, "Linked files/directories were skipped. Review before copying.");
                return new(true, files, bytes, skipped,
                    "Metadata and free space checked only. No files were copied or written. Destination write permission, source file readability and post-copy integrity have not been verified.");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or OverflowException)
            {
                return Fail("Check was incomplete: " + e.Message);
            }
        }

        // Actual copy is restricted to Windows regular files until Linux special-file
        // detection is implemented. No overwrite, no move, no ACL or stream migration.
        // On any failure retain the partial folder, explicitly marked as incomplete.
        public static TransferCopyResult CopyToNewFolder(string sourcePath, string targetPath,
            int maxEntries = 100000, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (!OperatingSystem.IsWindows())
                return new(false, null, 0, 0, "File copy is currently supported on Windows only; preflight is cross-platform.");
            var preflight = Inspect(sourcePath, targetPath, maxEntries, ct);
            if (!preflight.Ready) return new(false, null, 0, 0, preflight.Message);
            string source = Path.GetFullPath(sourcePath);
            string target = Path.GetFullPath(targetPath);
            string? output = null;
            long files = 0, bytes = 0;
            int entries = 0;
            try
            {
                ct.ThrowIfCancellationRequested();
                if (!HasUnredirectedAncestors(source) || !HasUnredirectedAncestors(target))
                    throw new IOException("Folder was redirected.");
                var candidate = Path.Combine(target, "GearWin-transfer-" + Guid.NewGuid().ToString("N"));
                if (Directory.Exists(candidate) || File.Exists(candidate)) throw new IOException("Output folder already exists.");
                Directory.CreateDirectory(candidate);
                output = candidate;
                var pending = new Stack<(string From, string To)>();
                pending.Push((source, output));
                var buffer = new byte[128 * 1024];
                while (pending.TryPop(out var folder))
                {
                    ct.ThrowIfCancellationRequested();
                    if (!HasUnredirectedAncestors(folder.From) || !HasUnredirectedAncestors(folder.To))
                        throw new IOException("Folder changed or redirected.");
                    foreach (var path in Directory.EnumerateFileSystemEntries(folder.From))
                    {
                        ct.ThrowIfCancellationRequested();
                        if (++entries > maxEntries) throw new IOException("Entry limit reached during copy.");
                        var attrs = File.GetAttributes(path);
                        if ((attrs & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0)
                            throw new IOException("Linked or device entry encountered.");
                        var dest = Path.Combine(folder.To, Path.GetFileName(path));
                        if (!HasUnredirectedAncestors(folder.To)) throw new IOException("Destination redirected.");
                        if ((attrs & FileAttributes.Directory) != 0)
                        {
                            if (Directory.Exists(dest) || File.Exists(dest)) throw new IOException("Unexpected existing output entry.");
                            Directory.CreateDirectory(dest);
                            pending.Push((path, dest));
                            continue;
                        }
                        var before = new FileInfo(path);
                        long size = before.Length;
                        DateTime modified = before.LastWriteTimeUtc;
                        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
                        long copied = 0;
                        using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                        using (var writer = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            int count;
                            while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                            {
                                ct.ThrowIfCancellationRequested();
                                copied = checked(copied + count);
                                if (copied > size) throw new IOException("Source grew during copy.");
                                writer.Write(buffer, 0, count);
                                hash.AppendData(buffer, 0, count);
                            }
                        }
                        before.Refresh();
                        if (copied != size || before.Length != size || before.LastWriteTimeUtc != modified)
                            throw new IOException("Source changed during copy.");
                        var expected = hash.GetHashAndReset();
                        if (!HasUnredirectedAncestors(folder.To) || (File.GetAttributes(dest) & FileAttributes.ReparsePoint) != 0)
                            throw new IOException("Output redirected.");
                        using (var verify = new FileStream(dest, FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            int count;
                            while ((count = verify.Read(buffer, 0, buffer.Length)) != 0)
                            {
                                ct.ThrowIfCancellationRequested();
                                hash.AppendData(buffer, 0, count);
                            }
                        }
                        if (!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expected, hash.GetHashAndReset()))
                            throw new IOException("Output hash differs from copied data.");
                        files = checked(files + 1);
                        bytes = checked(bytes + copied);
                    }
                }
                ct.ThrowIfCancellationRequested();
                if (files != preflight.FileCount || bytes != preflight.ByteCount)
                    throw new IOException("Source changed since preflight.");
                return new(true, output, files, bytes, "File contents copied and verified. ACLs, timestamps, alternate streams, application settings and boot state are not migrated.");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new(false, output, files, bytes, "Canceled; any output folder is incomplete.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or OverflowException)
            {
                return new(false, output, files, bytes, "Incomplete copy: " + ex.Message);
            }
        }
    }
}
