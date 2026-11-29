using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GearWin.Migration;

// Common read boundary for transfer, archive recovery and integrity verification.
// Reject final-component reparse points, device handles and multiply linked files.
// This is not a substitute for descriptor-relative traversal of every ancestor.
internal static class TransferFileAccess
{
    internal static FileStream OpenRegularRead(string path)
    {
        if (OperatingSystem.IsLinux()) return LinuxTransferFile.OpenRegularRead(path);
        if (!OperatingSystem.IsWindows()) throw new IOException("Unsupported transfer file provider.");
        const uint GenericRead = 0x80000000, ShareRead = 1, OpenExisting = 3, OpenReparsePoint = 0x00200000;
        var handle = CreateFileW(path, GenericRead, ShareRead, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero);
        try
        {
            if (handle.IsInvalid)
                throw new IOException("Cannot safely open file.", new Win32Exception(Marshal.GetLastPInvokeError()));
            if (GetFileType(handle) != 1 || !GetFileInformationByHandle(handle, out var info) ||
                (info.Attributes & (uint)(FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) != 0 ||
                info.Links != 1)
                throw new IOException("Transfer refuses linked, redirected or non-regular files.");
            return new FileStream(handle, FileAccess.Read);
        }
        catch { handle.Dispose(); throw; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetFileType(SafeFileHandle file);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);
}
