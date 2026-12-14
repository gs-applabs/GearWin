using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace GearWin.Migration
{
    // Timestamps travel with the copy. Permissions and ownership are deliberately not copied
    // (account identifiers do not carry to another installation). Alternate data streams are
    // not copied, so files that have them are counted and reported.
    internal static class TransferMetadata
    {
        internal static bool TryCopyTimes(FileSystemInfo source, string destination, bool directory)
        {
            try
            {
                source.Refresh();
                if (directory)
                {
                    if (OperatingSystem.IsWindows()) Directory.SetCreationTimeUtc(destination, source.CreationTimeUtc);
                    Directory.SetLastWriteTimeUtc(destination, source.LastWriteTimeUtc);
                    return Directory.GetLastWriteTimeUtc(destination) == source.LastWriteTimeUtc || !OperatingSystem.IsWindows();
                }
                if (OperatingSystem.IsWindows()) File.SetCreationTimeUtc(destination, source.CreationTimeUtc);
                File.SetLastWriteTimeUtc(destination, source.LastWriteTimeUtc);
                var difference = (File.GetLastWriteTimeUtc(destination) - source.LastWriteTimeUtc).Duration();
                // FAT-family volumes store write times in two-second steps.
                return difference <= TimeSpan.FromSeconds(2);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException)
            {
                return false;
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct StreamData
        {
            public long Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 296)] public string Name;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstStreamW(string fileName, int level, out StreamData data, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool FindNextStreamW(IntPtr handle, out StreamData data);

        [DllImport("kernel32.dll")]
        private static extern bool FindClose(IntPtr handle);

        internal static bool HasAlternateStreams(string path)
        {
            if (!OperatingSystem.IsWindows()) return false;
            var handle = FindFirstStreamW(path, 0, out var data, 0);
            if (handle == new IntPtr(-1)) return false;
            try
            {
                do
                {
                    if (!string.Equals(data.Name, "::$DATA", StringComparison.OrdinalIgnoreCase)) return true;
                }
                while (FindNextStreamW(handle, out data));
                return false;
            }
            finally { FindClose(handle); }
        }
    }
}
