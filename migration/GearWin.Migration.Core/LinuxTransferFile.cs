using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GearWin.Migration;

// Linux x64 only: stable statx ABI; open with O_NOFOLLOW and O_NONBLOCK
// before inspecting the opened descriptor so a FIFO cannot block the copy.
// No native layouts guessed for older stat/fstat variants.
internal static class LinuxTransferFile
{
    internal static bool Supported => OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64;
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Statx
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(16)] public uint Links;
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(128)] public uint RdevMajor;
        [FieldOffset(132)] public uint RdevMinor;
    }

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int Stat(int fd, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, out Statx value);
    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    private const int AtFdcwd = -100, AtSymlinkNofollow = 0x100, AtNoAutomount = 0x800, AtEmptyPath = 0x1000;
    private const int TypeMask = 0xf000, Regular = 0x8000, Directory = 0x4000;
    private const int ONoFollow = 0x20000, ONonBlock = 0x800, OCloExec = 0x80000;

    internal static bool IsExpectedType(string path, bool directory)
    {
        if (!Supported) return false;
        try
        {
            return Stat(AtFdcwd, path, AtSymlinkNofollow | AtNoAutomount, 5, out var value) == 0 &&
                (value.Mask & 5) == 5 && (value.Mode & TypeMask) == (directory ? Directory : Regular) &&
                (directory || value.Links == 1);
        }
        catch (EntryPointNotFoundException) { return false; }
    }

    // Same statx ABI already used for copy safety. Do not follow a /dev symlink.
    internal static (uint Major, uint Minor)? BlockIdentity(string path)
    {
        if (!Supported) return null;
        try
        {
            return Stat(AtFdcwd, path, AtSymlinkNofollow | AtNoAutomount, 1, out var value) == 0 &&
                (value.Mask & 1) != 0 && (value.Mode & TypeMask) == 0x6000
                ? (value.RdevMajor, value.RdevMinor) : null;
        }
        catch (EntryPointNotFoundException) { return null; }
    }

    internal static FileStream OpenRegularRead(string path)
    {
        if (!Supported) throw new IOException("Linux regular-file support is unavailable.");
        int fd = Open(path, ONoFollow | ONonBlock | OCloExec);
        if (fd < 0) throw new IOException("Cannot safely open input: " + new Win32Exception(Marshal.GetLastPInvokeError()).Message);
        // File descriptors may legally be 0; SafeFileHandle treats 0 as invalid.
        // On this unusual process configuration fail closed, and release fd.
        if (fd == 0) { Close(fd); throw new IOException("Unexpected file descriptor."); }
        var handle = new SafeFileHandle((IntPtr)fd, ownsHandle: true);
        try
        {
            if (Stat(fd, "", AtEmptyPath, 5, out var value) != 0 || (value.Mask & 5) != 5 ||
                (value.Mode & TypeMask) != Regular || value.Links != 1)
                throw new IOException("Opened entry is not a single-link regular file.");
            return new FileStream(handle, FileAccess.Read);
        }
        catch { handle.Dispose(); throw; }
    }

    [DllImport("libc", EntryPoint = "close")]
    private static extern int Close(int fd);
}
