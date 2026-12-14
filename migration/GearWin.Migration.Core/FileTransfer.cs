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
        internal static bool HasUnredirectedAncestors(string path)
        {
            for (DirectoryInfo? directory = new DirectoryInfo(path); directory != null; directory = directory.Parent)
                if ((File.GetAttributes(directory.FullName) & FileAttributes.ReparsePoint) != 0 ||
                    (OperatingSystem.IsLinux() && LinuxTransferFile.Supported && !LinuxTransferFile.IsExpectedType(directory.FullName, true))) return false;
            return true;
        }

        internal static bool Under(string a, string b)
        {
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            a = Path.TrimEndingDirectorySeparator(Path.GetFullPath(a));
            b = Path.TrimEndingDirectorySeparator(Path.GetFullPath(b));
            return a.Equals(b, comparison) || a.StartsWith(Path.EndsInDirectorySeparator(b) ? b : b + Path.DirectorySeparatorChar, comparison);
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

        private static DriveInfo DestinationVolume(string target)
        {
            var volume = DriveInfo.GetDrives().Where(d => Under(target, d.Name))
                .OrderByDescending(d => d.Name.Length).FirstOrDefault();
            if (volume is null || !volume.IsReady) throw new IOException("Unknown or unavailable destination volume.");
            return volume;
        }

        internal static long AvailableBytes(string target) => DestinationVolume(target).AvailableFreeSpace;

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
                if (!Directory.Exists(source) || !Directory.Exists(target))
                    return Fail("The selected folders must exist.");
                if (Under(source, target) || Under(target, source))
                    return Fail("Source and destination must not overlap.");
                if (!HasUnredirectedAncestors(source) || !HasUnredirectedAncestors(target))
                    return Fail("Linked folder roots or ancestors are not permitted.");

                var format = DestinationVolume(target).DriveFormat;
                var stack = new Stack<string>();
                var relativeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
                        if (!IsPortableName(Path.GetFileName(path)) || !relativeNames.Add(Path.GetRelativePath(source, path)))
                            return new(false, files, bytes, skipped, "Source names are not portable or collide on a case-insensitive destination.");
                        bool isDirectory = (attributes & FileAttributes.Directory) != 0;
                        if ((attributes & FileAttributes.Device) != 0 ||
                            (OperatingSystem.IsLinux() && (!LinuxTransferFile.Supported || !LinuxTransferFile.IsExpectedType(path, isDirectory))))
                            return new(false, files, bytes, skipped, "Special or unsupported filesystem entry; scan cannot verify it.");
                        if (isDirectory) stack.Push(path);
                        else
                        {
                            var length = new FileInfo(path).Length;
                            if (!FitsDestinationFileSystem(length, format) || (attributes & (FileAttributes.Encrypted | FileAttributes.Offline)) != 0)
                                return new(false, files, bytes, skipped, "File exceeds destination limits or requires manual encrypted/offline transfer.");
                            files = checked(files + 1);
                            bytes = checked(bytes + length);
                        }
                    }
                }
                ct.ThrowIfCancellationRequested();
                // Recheck target ancestors after the potentially long source enumeration.
                if (!Directory.Exists(target) || !HasUnredirectedAncestors(target))
                    return new(false, files, bytes, skipped, "Destination folder changed or redirected during scan.");
                var destination = DestinationVolume(target);
                if (!string.Equals(format, destination.DriveFormat, StringComparison.OrdinalIgnoreCase))
                    return new(false, files, bytes, skipped, "Destination filesystem changed during scan.");
                var free = destination.AvailableFreeSpace;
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

        // Copy regular files on Windows and supported Linux x64. No overwrite,
        // no move, no ACL or stream migration. Timestamps are preserved.
        // On any failure retain the partial folder, explicitly marked as incomplete.
        public static TransferCopyResult CopyToNewFolder(string sourcePath, string targetPath,
            int maxEntries = 100000, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (!OperatingSystem.IsWindows() && !LinuxTransferFile.Supported)
                return new(false, null, 0, 0, "File copy requires Windows or Linux x64 with statx.");
            var preflight = Inspect(sourcePath, targetPath, maxEntries, ct);
            if (!preflight.Ready) return new(false, null, 0, 0, preflight.Message);
            string source = Path.GetFullPath(sourcePath);
            string target = Path.GetFullPath(targetPath);
            string? output = null;
            long files = 0, bytes = 0;
            long untimed = 0, withStreams = 0;
            var folders = new List<(string From, string To)>();
            int entries = 0;
            try
            {
                ct.ThrowIfCancellationRequested();
                if (!HasUnredirectedAncestors(source) || !HasUnredirectedAncestors(target))
                    throw new IOException("Folder was redirected.");
                string finalName = Path.Combine(target, "GearWin-transfer-" + Guid.NewGuid().ToString("N"));
                var candidate = finalName + ".incomplete";
                if (Directory.Exists(candidate) || File.Exists(candidate)) throw new IOException("Output folder already exists.");
                Directory.CreateDirectory(candidate);
                output = candidate;
                var format = DestinationVolume(target).DriveFormat;
                var relativeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
                        if ((attrs & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0 ||
                            (OperatingSystem.IsLinux() && !LinuxTransferFile.IsExpectedType(path, (attrs & FileAttributes.Directory) != 0)))
                            throw new IOException("Linked or device entry encountered.");
                        if (!IsPortableName(Path.GetFileName(path)) || !relativeNames.Add(Path.GetRelativePath(source, path)))
                            throw new IOException("Source name is not portable or collides on the destination.");
                        var dest = Path.Combine(folder.To, Path.GetFileName(path));
                        if (!HasUnredirectedAncestors(folder.To)) throw new IOException("Destination redirected.");
                        if ((attrs & FileAttributes.Directory) != 0)
                        {
                            if (Directory.Exists(dest) || File.Exists(dest)) throw new IOException("Unexpected existing output entry.");
                            Directory.CreateDirectory(dest);
                            pending.Push((path, dest));
                            folders.Add((path, dest));
                            continue;
                        }
                        var before = new FileInfo(path);
                        long size = before.Length;
                        if (!FitsDestinationFileSystem(size, format) || (attrs & (FileAttributes.Encrypted | FileAttributes.Offline)) != 0)
                            throw new IOException("File exceeds destination limits or requires manual encrypted/offline transfer.");
                        DateTime modified = before.LastWriteTimeUtc;
                        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
                        long copied = 0;
                        using (var input = TransferFileAccess.OpenRegularRead(path))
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
                            writer.Flush(flushToDisk: true);
                        }
                        before.Refresh();
                        if (copied != size || before.Length != size || before.LastWriteTimeUtc != modified)
                            throw new IOException("Source changed during copy.");
                        var expected = hash.GetHashAndReset();
                        if (!HasUnredirectedAncestors(folder.To) || (File.GetAttributes(dest) & FileAttributes.ReparsePoint) != 0)
                            throw new IOException("Output redirected.");
                        using (var verify = TransferFileAccess.OpenRegularRead(dest))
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
                        if (!TransferMetadata.TryCopyTimes(before, dest, directory: false)) untimed++;
                        if (TransferMetadata.HasAlternateStreams(path)) withStreams++;
                        files = checked(files + 1);
                        bytes = checked(bytes + copied);
                    }
                }
                ct.ThrowIfCancellationRequested();
                if (files != preflight.FileCount || bytes != preflight.ByteCount)
                    throw new IOException("Source changed since preflight.");
                if (!HasUnredirectedAncestors(output) || !HasUnredirectedAncestors(target))
                    throw new IOException("Destination redirected before finalization.");
                // Deepest folders first: writing a child changes its parent's time.
                folders.Insert(0, (source, output));
                for (int i = folders.Count - 1; i >= 0; i--)
                    if (!TransferMetadata.TryCopyTimes(new DirectoryInfo(folders[i].From), folders[i].To, directory: true)) untimed++;
                Directory.Move(output, finalName);
                output = finalName;
                var notes = "File contents copied and verified. Timestamps preserved" + (untimed == 0 ? "." : $" except for {untimed} entries.") +
                    " Permissions, ownership, alternate streams, application settings and boot state are not migrated." +
                    (withStreams == 0 ? "" : $" {withStreams} files have alternate data streams that were not copied.");
                return new(true, output, files, bytes, notes);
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
