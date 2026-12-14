using System;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    // ΝΕΟ - roadmap "Ασφαλής καταστροφέας αρχείων (file shredder)" - μόνιμη διαγραφή με επικάλυψη
    // αντί για απλό File.Delete, στάνταρ χαρακτηριστικό στο Glary Utilities/CCleaner Pro.
    // ΣΗΜΕΙΩΣΗ ΕΙΛΙΚΡΙΝΕΙΑΣ: σε δίσκους SSD/NVMe η επικάλυψη ΔΕΝ είναι εγγυημένη λόγω wear-leveling
    // (ο controller μπορεί να γράψει τα νέα δεδομένα σε διαφορετικό φυσικό block, αφήνοντας τα παλιά
    // δεδομένα ανέπαφα μέχρι το TRIM/garbage collection) - γνωστός, τεκμηριωμένος περιορισμός κάθε
    // λογισμικού shredder σε SSD, ΟΧΙ κάτι που μπορούμε να αποφύγουμε. Το UI το αναφέρει ρητά.
    public static class FileShredderService
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct FileIdentity
        {
            public uint Attributes, CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh;
            public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileIdentity info);

        internal static bool IsSingleLinkRegularFile(SafeFileHandle handle) =>
            GetFileInformationByHandle(handle, out var info) && info.Links == 1 &&
            (info.Attributes & (uint)(FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Offline)) == 0;

        private const uint ReadAttributes = 0x80, GenericWrite = 0x40000000, DeleteAccess = 0x10000;
        private const uint OpenExisting = 3, OpenReparsePoint = 0x00200000;
        private const int FileDispositionInfo = 4;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
        private static extern SafeFileHandle CreateFile(string path, uint access, uint share,
            IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetFinalPathNameByHandleW")]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle handle,
            System.Text.StringBuilder path, uint capacity, uint flags);

        // FILE_DISPOSITION_INFO is a single native BOOLEAN, not Win32 BOOL.
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle handle,
            int infoClass, ref byte deleteFile, uint size);

        internal static bool SafeIdentity(FileIdentity info) =>
            info.Links == 1 && (info.Attributes & (uint)(FileAttributes.Directory | FileAttributes.ReparsePoint |
                FileAttributes.ReadOnly | FileAttributes.System | FileAttributes.Offline)) == 0;

        internal static bool SameIdentity(FileIdentity a, FileIdentity b) =>
            a.VolumeSerial == b.VolumeSerial && a.IndexHigh == b.IndexHigh && a.IndexLow == b.IndexLow &&
            a.CreationHigh == b.CreationHigh && a.CreationLow == b.CreationLow;

        internal static bool SameSnapshot(FileIdentity a, FileIdentity b) =>
            SameIdentity(a, b) && a.SizeHigh == b.SizeHigh && a.SizeLow == b.SizeLow &&
            a.WriteHigh == b.WriteHigh && a.WriteLow == b.WriteLow;

        internal static bool MatchesResolvedPath(SafeFileHandle handle, string expected) =>
            ResolvedPathEquals(handle, expected) && IsAllowedTarget(expected);

        internal static bool ResolvedPathEquals(SafeFileHandle handle, string expected)
        {
            var buffer = new System.Text.StringBuilder(32768);
            uint count = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);
            if (count == 0 || count >= buffer.Capacity) return false;
            var actual = buffer.ToString();
            if (!actual.StartsWith(@"\\?\", StringComparison.Ordinal)) return false;
            actual = actual[4..];
            return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        }

        // Read/rename rights without write-content rights. The rename target
        // is the same open file, not a later File.Move(path) lookup.
        internal static SafeFileHandle OpenDuplicateReviewHandle(string path, bool rename) =>
            CreateFile(path, 0x80000000u | ReadAttributes | (rename ? DeleteAccess : 0u),
                rename ? 0u : 1u, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero);

        [StructLayout(LayoutKind.Sequential)]
        private struct RenameLayout
        {
            public uint Flags;
            public IntPtr RootDirectory;
            public uint NameBytes;
            public ushort FirstChar;
        }

        [DllImport("kernel32.dll", EntryPoint = "SetFileInformationByHandle", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetFileRenameInformation(SafeFileHandle handle, int infoClass,
            IntPtr buffer, uint size);

        internal static bool RenameDuplicateForReview(SafeFileHandle handle, string original, string destination)
        {
            if (!DuplicateFileService.IsReviewDestination(original, destination) ||
                !MatchesResolvedPath(handle, original)) return false;
            // FILE_RENAME_INFO, ReplaceIfExists=FALSE; absolute sibling path.
            // No fallback to a path-based copy/delete or overwrite.
            var bytes = System.Text.Encoding.Unicode.GetBytes(destination);
            int offset = (int)Marshal.OffsetOf<RenameLayout>(nameof(RenameLayout.FirstChar));
            int size = Math.Max(Marshal.SizeOf<RenameLayout>(), checked(offset + bytes.Length + 2));
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.Copy(new byte[size], 0, buffer, size);
                Marshal.WriteInt32(buffer, (int)Marshal.OffsetOf<RenameLayout>(nameof(RenameLayout.NameBytes)), bytes.Length);
                Marshal.Copy(bytes, 0, IntPtr.Add(buffer, offset), bytes.Length);
                return SetFileRenameInformation(handle, 3, buffer, (uint)size);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        // Same-handle disposal for an explicitly reviewed optional cleanup item.
        // Never reopen a path for deletion; never overwrite file contents.
        internal static bool RemoveReviewedFile(SafeFileHandle handle, string path, FileIdentity expected)
        {
            if (!GetFileInformationByHandle(handle, out var current) ||
                !SafeIdentity(current) || !SameSnapshot(expected, current) ||
                !MatchesResolvedPath(handle, path)) return false;
            byte remove = 1;
            return SetFileInformationByHandle(handle, FileDispositionInfo, ref remove, 1);
        }

        // Cache cleanup has its own allowlisted roots (including Windows Temp).
        // Reuse the native disposition primitive without applying the shredder's
        // broader exclusion of all Windows/ProgramData files.
        internal static bool RemoveMaintenanceFile(SafeFileHandle handle, string path, string root, FileIdentity expected)
        {
            if (!MaintenancePaths.IsWithin(root, path) ||
                MaintenancePaths.IsProtectedMaintenancePath(path) ||
                !MaintenancePaths.IsOrdinaryLocalPath(path) ||
                !GetFileInformationByHandle(handle, out var current) ||
                !SafeIdentity(current) || !SameSnapshot(expected, current) ||
                !ResolvedPathEquals(handle, path)) return false;
            byte remove = 1;
            return SetFileInformationByHandle(handle, FileDispositionInfo, ref remove, 1);
        }

        private static bool TrySnapshot(string path, out FileIdentity identity)
        {
            identity = default;
            try
            {
                using var handle = CreateFile(path, ReadAttributes, 7, IntPtr.Zero,
                    OpenExisting, OpenReparsePoint, IntPtr.Zero);
                return !handle.IsInvalid && GetFileInformationByHandle(handle, out identity) &&
                    SafeIdentity(identity) && MatchesResolvedPath(handle, path);
            }
            catch { return false; }
        }

        internal static bool IsAllowedTarget(string path)
        {
            try
            {
                return MaintenancePaths.IsOrdinaryLocalPath(path) && File.Exists(path) &&
                    !MaintenancePaths.IsProtectedMaintenancePath(path) && !IsInSystemFolder(path);
            }
            catch { return false; }
        }

        // The review extension is protected from every cleaner. Only the explicit reclaim step
        // may act on it, and only where the original file itself was an allowed target.
        internal static bool IsAllowedReviewedCopy(string original, string reviewed)
        {
            try
            {
                return DuplicateFileService.IsReviewDestination(original, reviewed) &&
                    MaintenancePaths.IsOrdinaryLocalPath(reviewed) && File.Exists(reviewed) &&
                    !MaintenancePaths.IsProtectedMaintenancePath(original) && !IsInSystemFolder(reviewed);
            }
            catch { return false; }
        }

        private static bool IsInSystemFolder(string path)
        {
            var full = Path.GetFullPath(path);
            foreach (var special in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.System,
                Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData })
            {
                var root = Environment.GetFolderPath(special);
                if (!string.IsNullOrEmpty(root) && MaintenancePaths.IsWithin(root, full)) return true;
            }
            return false;
        }

        // A single overwrite limits avoidable writes. This is not a guarantee of erasure on SSDs.
        internal enum ShredOutcome { Rejected, Removed, ContentsPossiblyChanged, RemovalUnconfirmed }

        public static async Task<bool> ShredFileAsync(string path, int passes = 1) =>
            await ShredDetailedAsync(path, passes).ConfigureAwait(false) == ShredOutcome.Removed;

        // The two callbacks exist for fault and race injection; the application passes neither.
        internal static Task<ShredOutcome> ShredDetailedAsync(string path, int passes = 1,
            Action? beforeOpen = null, Action<long>? afterWrite = null)
        {
            // Bind the request to a snapshot before admission. Do not overwrite
            // a replacement or modified file that appeared while queued.
            if (passes < 1 || passes > 3 || !IsAllowedTarget(path)) return Task.FromResult(ShredOutcome.Rejected);
            string full = Path.GetFullPath(path);
            if (!TrySnapshot(full, out var expected)) return Task.FromResult(ShredOutcome.Rejected);
            return GearWinCore.RunAsync(CoreWork.FileProtection, () => Task.Run(() =>
            {
                bool writeAttempted = false;
                try
                {
                    beforeOpen?.Invoke();
                    if (!IsAllowedTarget(full)) return ShredOutcome.Rejected;
                    // Request delete access before modifying anything. Refuse a
                    // final-component link and keep exclusive ownership until
                    // marking this SAME open file for deletion.
                    using (var handle = CreateFile(full, GenericWrite | ReadAttributes | DeleteAccess, 0,
                        IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero))
                    {
                        if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var identity) ||
                            !SafeIdentity(identity) || !SameSnapshot(expected, identity) ||
                            !MatchesResolvedPath(handle, full)) return ShredOutcome.Rejected;
                        using var stream = new FileStream(handle, FileAccess.Write, 81920, false);
                        var length = stream.Length;
                        var buffer = new byte[81920];
                        for (var pass = 0; pass < passes; pass++)
                        {
                            stream.Seek(0, SeekOrigin.Begin);
                            long remaining = length;
                            while (remaining > 0)
                            {
                                int chunk = (int)Math.Min(buffer.Length, remaining);
                                RandomNumberGenerator.Fill(buffer.AsSpan(0, chunk));
                                writeAttempted = true; // even a throwing write may change bytes
                                stream.Write(buffer, 0, chunk);
                                remaining -= chunk;
                                afterWrite?.Invoke(length - remaining);
                            }
                            stream.Flush(flushToDisk: true);
                        }
                        if (!GetFileInformationByHandle(handle, out var current) ||
                            !SafeIdentity(current) || !SameIdentity(expected, current)) return writeAttempted ? ShredOutcome.ContentsPossiblyChanged : ShredOutcome.Rejected;
                        byte remove = 1;
                        if (!SetFileInformationByHandle(handle, FileDispositionInfo, ref remove, 1)) return writeAttempted ? ShredOutcome.ContentsPossiblyChanged : ShredOutcome.Rejected;
                    }
                    // If another file now occupies the original name, never
                    // delete it by path. Report the ambiguous outcome instead.
                    return MaintenancePaths.ClassifyLocalPath(full) == MaintenancePaths.PathStatus.Missing ? ShredOutcome.Removed : ShredOutcome.RemovalUnconfirmed;
                }
                catch { return writeAttempted ? ShredOutcome.ContentsPossiblyChanged : ShredOutcome.Rejected; }
            }));
        }
    }
}
