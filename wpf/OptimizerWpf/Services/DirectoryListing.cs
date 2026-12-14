using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace OptimizerWpf.Services;

// One directory read returns both sizes and the file identity, so space on disk and hard
// links can be measured without opening every file.
internal static class DirectoryListing
{
    internal readonly record struct Entry(string Name, FileAttributes Attributes, long Logical, long Allocated, ulong FileId)
    {
        internal bool IsDirectory => (Attributes & FileAttributes.Directory) != 0;
        internal bool IsLink => (Attributes & FileAttributes.ReparsePoint) != 0;
    }

    private const uint ListDirectory = 0x0001;
    private const uint BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
    private const int IdBothDirectoryInfo = 10;
    private const int NoMoreFiles = 18, InvalidFunction = 1, InvalidParameter = 87, NotSupported = 50;
    private const int NameOffset = 104;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int type, byte[] buffer, int size);

    // False means the folder could not be read completely.
    internal static bool TryList(string directory, List<Entry> entries, System.Threading.CancellationToken ct = default)
    {
        entries.Clear();
        var path = Path.GetFullPath(directory);
        if (!path.StartsWith(@"\\", StringComparison.Ordinal)) path = @"\\?\" + path;
        using var handle = CreateFileW(path, ListDirectory, 7, IntPtr.Zero, 3, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid) return false;
        var buffer = new byte[64 * 1024];
        bool first = true;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (!GetFileInformationByHandleEx(handle, IdBothDirectoryInfo, buffer, buffer.Length))
            {
                int error = Marshal.GetLastWin32Error();
                if (error == NoMoreFiles) return true;
                return first && error is InvalidFunction or InvalidParameter or NotSupported && TryListLogical(directory, entries);
            }
            first = false;
            Parse(buffer, entries);
        }
    }

    // FILE_ID_BOTH_DIR_INFO records, chained by their first field.
    internal static void Parse(byte[] buffer, List<Entry> entries)
    {
        int offset = 0;
        while (offset >= 0 && offset <= buffer.Length - NameOffset)
        {
            var record = buffer.AsSpan(offset);
            int next = BitConverter.ToInt32(record);
            long logical = BitConverter.ToInt64(record[40..]);
            long allocated = BitConverter.ToInt64(record[48..]);
            var attributes = (FileAttributes)BitConverter.ToInt32(record[56..]);
            int nameBytes = BitConverter.ToInt32(record[60..]);
            if (nameBytes < 0 || nameBytes > record.Length - NameOffset) return;
            var name = new string(MemoryMarshal.Cast<byte, char>(record.Slice(NameOffset, nameBytes)));
            if (name is not ("." or "..") && name.Length > 0)
                entries.Add(new Entry(name, attributes, Math.Max(0, logical), Math.Max(0, allocated), BitConverter.ToUInt64(record[96..])));
            if (next <= 0) return;
            offset += next;
        }
    }

    // File systems without identity information: logical size, no hard-link detection.
    private static bool TryListLogical(string directory, List<Entry> entries)
    {
        try
        {
            foreach (var item in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                long length = item is FileInfo file ? file.Length : 0;
                entries.Add(new Entry(item.Name, item.Attributes, length, length, 0));
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
