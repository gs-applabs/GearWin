using System;
using System.IO;
using System.Runtime.InteropServices;

namespace OptimizerWpf.Services;

// "Send to Recycle Bin" must never turn into a silent permanent delete. Windows removes
// files for good when a volume has no bin or the file does not fit; that case now warns.
internal static class RecycleBinSender
{
    private const uint Delete = 0x0003;
    internal const ushort AllowUndo = 0x0040;
    internal const ushort NoConfirmation = 0x0010;
    // Overrides NoConfirmation when the item would be destroyed instead of recycled.
    internal const ushort WantNukeWarning = 0x4000;
    internal const ushort Flags = AllowUndo | NoConfirmation | WantNukeWarning;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileOperation
    {
        public IntPtr Window;
        public uint Function;
        public string From;
        public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
        public IntPtr Mappings;
        public string? Title;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref FileOperation operation);

    // Only an ordinary file on a fixed local volume can be offered to the Recycle Bin.
    internal static bool IsEligible(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || path.IndexOfAny(new[] { '*', '?', '\0' }) >= 0)
            return false;
        try
        {
            var full = Path.GetFullPath(path);
            if (full.StartsWith(@"\\", StringComparison.Ordinal) || !File.Exists(full)) return false;
            return new DriveInfo(Path.GetPathRoot(full)!).DriveType == DriveType.Fixed &&
                MaintenancePaths.IsOrdinaryLocalPath(full);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    internal static bool Send(string path)
    {
        if (!IsEligible(path)) return false;
        var operation = new FileOperation { Function = Delete, From = Path.GetFullPath(path) + "\0\0", Flags = Flags };
        return SHFileOperationW(ref operation) == 0 && !operation.Aborted && !File.Exists(path);
    }
}
