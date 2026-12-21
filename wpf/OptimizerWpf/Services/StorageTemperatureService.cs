using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Management;
using Microsoft.Win32.SafeHandles;

namespace OptimizerWpf.Services;

// Read-only Windows storage queries. Never guess a physical disk from a model name.
// Fail closed for spanned/virtual volumes, unsupported drivers and malformed responses.
internal static class StorageTemperatureService
{
    internal const int CriticalTemperatureC = 60;
    private const uint VolumeDiskExtents = 0x00560000;
    private const uint StorageQueryProperty = 0x002D1400;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share,
        IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle handle, uint code,
        byte[]? input, int inputSize, [Out] byte[] output, int outputSize,
        out int returned, IntPtr overlapped);

    private static SafeFileHandle Open(string name) =>
        CreateFile(name, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);

    internal static uint? ResolveDiskNumber(string drive)
    {
        try
        {
            var letter = drive.TrimEnd('\\');
            if (letter.Length != 2 || !char.IsAsciiLetter(letter[0]) || letter[1] != ':') return null;
            using var volume = Open(@"\\.\" + letter);
            if (volume.IsInvalid) return null;
            var extents = new byte[32];
            if (!DeviceIoControl(volume, VolumeDiskExtents, null, 0, extents, extents.Length, out int used, IntPtr.Zero)
                || used < 0 || used > extents.Length) return null;
            return ParseDiskNumber(extents.AsSpan(0, used));
        }
        catch { return null; }
    }

    private static byte[]? QueryProperty(SafeFileHandle disk, uint property)
    {
        var query = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(query, property);
        var buffer = new byte[4096];
        return DeviceIoControl(disk, StorageQueryProperty, query, query.Length, buffer, buffer.Length,
            out int used, IntPtr.Zero) && used >= 0 && used <= buffer.Length ? buffer[..used] : null;
    }

    // What the device itself reports. A disk number is reused after unplugging; this is not.
    internal sealed record DiskIdentity(int Bus, string Vendor, string Product, string Revision, string Serial);

    internal static DiskIdentity? ParseIdentity(ReadOnlySpan<byte> data)
    {
        if (ParseBusType(data) is not int bus) return null;
        string? Text(ReadOnlySpan<byte> all, int at)
        {
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(all[at..]);
            if (offset == 0) return "";
            if (offset < 36 || offset >= all.Length) return null;
            var rest = all[(int)offset..];
            int end = rest.IndexOf((byte)0);
            return end < 0 ? null : System.Text.Encoding.ASCII.GetString(rest[..end]).Trim();
        }
        var vendor = Text(data, 12);
        var product = Text(data, 16);
        var revision = Text(data, 20);
        var serial = Text(data, 24);
        if (vendor == null || product == null || revision == null || serial == null ||
            (product.Length == 0 && serial.Length == 0)) return null;
        return new(bus, vendor, product, revision, serial);
    }

    internal static DiskIdentity? ReadDiskIdentity(uint number)
    {
        try
        {
            using var disk = Open(@"\\.\PhysicalDrive" + number);
            if (disk.IsInvalid) return null;
            var descriptor = QueryProperty(disk, 0);
            return descriptor == null ? null : ParseIdentity(descriptor);
        }
        catch { return null; }
    }

    // A reading belongs to the drive letter only if, afterwards, the letter still resolves to the
    // same number, the same device answers there and no arrival, removal or resume was seen.
    internal static bool SameObservation(uint number, uint? numberAfter, DiskIdentity? before, DiskIdentity? after,
        long generationBefore, long generationAfter) =>
        numberAfter == number && before != null && before == after && generationBefore == generationAfter;

    internal static bool StillSameDisk(string drive, uint number, DiskIdentity? identity, long generation) =>
        SameObservation(number, ResolveDiskNumber(drive), identity, ReadDiskIdentity(number),
            generation, HomeDiskMetadataService.TopologyGeneration);

    internal static (int Bus, bool? SeekPenalty)? ReadDeviceTraits(uint number)
    {
        try
        {
            using var disk = Open(@"\\.\PhysicalDrive" + number);
            if (disk.IsInvalid) return null;
            var descriptor = QueryProperty(disk, 0); // StorageDeviceProperty
            int? bus = descriptor == null ? null : ParseBusType(descriptor);
            if (!bus.HasValue) return null;
            var seek = QueryProperty(disk, 7); // StorageDeviceSeekPenaltyProperty
            return (bus.Value, seek == null ? null : ParseSeekPenalty(seek));
        }
        catch { return null; }
    }

    private static bool ValidHeader(ReadOnlySpan<byte> data, int minimum)
    {
        if (data.Length < minimum) return false;
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        return version >= minimum && version <= size && size >= minimum && size <= data.Length;
    }

    internal static int? ParseBusType(ReadOnlySpan<byte> data)
    {
        if (!ValidHeader(data, 36)) return null;
        uint value = BinaryPrimitives.ReadUInt32LittleEndian(data[28..]);
        return value <= 255 ? (int)value : null;
    }

    internal static bool? ParseSeekPenalty(ReadOnlySpan<byte> data)
    {
        if (!ValidHeader(data, 9) || data[8] > 1) return null;
        return data[8] == 1;
    }

    internal static int? Read(string drive)
    {
        try
        {
            long generation = HomeDiskMetadataService.TopologyGeneration;
            var diskNumber = ResolveDiskNumber(drive);
            if (!diskNumber.HasValue) return null;
            uint number = diskNumber.Value;
            using var disk = Open(@"\\.\PhysicalDrive" + number);
            if (disk.IsInvalid) return null;
            // Keep the same handle for identity and temperature; do not query
            // seek penalty on every temperature sample.
            var descriptor = QueryProperty(disk, 0);
            int? bus = descriptor == null ? null : ParseBusType(descriptor);
            if (bus == null || !DriveTypeService.IsDirectStorageBus(bus.Value)) return null;
            var identity = ParseIdentity(descriptor);
            var temperature = QueryProperty(disk, 52);
            var reading = temperature == null ? null : ParseDescriptor(temperature);
            if (reading.HasValue) return StillSameDisk(drive, number, identity, generation) ? reading : null;
            if (ResolveDiskNumber(drive) != number) return null;
            var native = bus == 17 ? ReadNvmeHealth(disk)?.Temperature : null;
            var fallback = native ?? SensorService.GetDiskTemperatureByNumber(number) ?? ReadReliabilityCounter(number);
            // The fallbacks address the disk by number, so the device is identified again.
            return StillSameDisk(drive, number, identity, generation) ? fallback : null;
        }
        catch { return null; }
    }

    internal sealed record ReliabilityReading(int? Temperature, int? WearPercent, ulong? PowerOnHours,
        ulong? ReadErrorsUncorrected, ulong? WriteErrorsUncorrected)
    {
        internal bool IsNvmeLog { get; init; }
        internal byte? CriticalWarning { get; init; }
        internal int? AvailableSpare { get; init; }
        internal ulong? MediaErrors { get; init; }
        internal ulong? UnsafeShutdowns { get; init; }
    }

    // Microsoft's documented IOCTL_STORAGE_QUERY_PROPERTY NVMe log-page path.
    // Read-only, no protocol command passthrough, no vendor driver installation.
    private const int ProtocolSize = 40, DescriptorSize = 48, NvmeLogSize = 512;

    internal static byte[] NvmeHealthRequest()
    {
        var request = new byte[DescriptorSize + NvmeLogSize];
        BinaryPrimitives.WriteUInt32LittleEndian(request, 50); // StorageDeviceProtocolSpecificProperty
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(8), 3); // ProtocolTypeNvme
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(12), 2); // NVMeDataTypeLogPage
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(16), 2); // SMART / Health log
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(24), ProtocolSize);
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(28), NvmeLogSize);
        return request;
    }

    private static ReliabilityReading? ReadNvmeHealth(SafeFileHandle disk)
    {
        var request = NvmeHealthRequest();
        var output = new byte[request.Length];
        return DeviceIoControl(disk, StorageQueryProperty, request, request.Length, output, output.Length,
            out int used, IntPtr.Zero) && used >= 0 && used <= output.Length
            ? ParseNvmeHealthDescriptor(output.AsSpan(0, used)) : null;
    }

    internal static ReliabilityReading? ParseNvmeHealthDescriptor(ReadOnlySpan<byte> data)
    {
        if (data.Length < DescriptorSize ||
            BinaryPrimitives.ReadUInt32LittleEndian(data) != DescriptorSize ||
            BinaryPrimitives.ReadUInt32LittleEndian(data[4..]) != DescriptorSize ||
            BinaryPrimitives.ReadUInt32LittleEndian(data[8..]) != 3 ||
            BinaryPrimitives.ReadUInt32LittleEndian(data[12..]) != 2 ||
            BinaryPrimitives.ReadUInt32LittleEndian(data[16..]) != 2) return null;
        uint offset = BinaryPrimitives.ReadUInt32LittleEndian(data[24..]);
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(data[28..]);
        if (offset < ProtocolSize || length < NvmeLogSize ||
            8UL + offset + length > (ulong)data.Length) return null;
        return ParseNvmeHealthLog(data.Slice(8 + (int)offset, NvmeLogSize));
    }

    internal static ReliabilityReading? ParseNvmeHealthLog(ReadOnlySpan<byte> log)
    {
        if (log.Length < NvmeLogSize) return null;
        bool allZero = true;
        foreach (byte value in log[..NvmeLogSize]) if (value != 0) { allZero = false; break; }
        if (allZero) return null;
        int temperature = BinaryPrimitives.ReadUInt16LittleEndian(log[1..]) - 273;
        // The protocol reports 128-bit counters. Do not silently truncate.
        static ulong? Counter(ReadOnlySpan<byte> value)
        {
            if (BinaryPrimitives.ReadUInt64LittleEndian(value[8..]) != 0) return null;
            return BinaryPrimitives.ReadUInt64LittleEndian(value);
        }
        // PercentageUsed can legitimately exceed 100; 255 represents >=255.
        return new ReliabilityReading(SensorService.IsValidTemperature(temperature) ? temperature : null,
            log[5], Counter(log.Slice(128, 16)), null, null)
        {
            IsNvmeLog = true,
            CriticalWarning = log[0],
            AvailableSpare = log[3] <= 100 ? log[3] : null,
            MediaErrors = Counter(log.Slice(160, 16)),
            UnsafeShutdowns = Counter(log.Slice(144, 16))
        };
    }

    // CIM counter properties are unsigned integers (temperature is separately
    // validated). Do not convert null, text, signed sentinel or floating values
    // into an apparently valid zero.
    internal static ulong? ReadUnsignedCounter(object? value) => value switch
    {
        byte n when n != byte.MaxValue => n,
        ushort n when n != ushort.MaxValue => n,
        uint n when n != uint.MaxValue => n,
        ulong n when n != ulong.MaxValue => n,
        _ => null
    };

    internal static ReliabilityReading ParseReliabilityReading(object? temperature, object? wear,
        object? hours, object? readErrors, object? writeErrors)
    {
        var t = ReadUnsignedCounter(temperature);
        var w = ReadUnsignedCounter(wear);
        return new(t.HasValue && SensorService.IsValidTemperature(t.Value) ? (int)t.Value : null,
            w.HasValue && w.Value <= 100 ? (int)w.Value : null,
            ReadUnsignedCounter(hours), ReadUnsignedCounter(readErrors), ReadUnsignedCounter(writeErrors));
    }

    private static int? ReadReliabilityCounter(uint number) => ReadWindowsReliability(number)?.Temperature;

    internal static ReliabilityReading? ReadReliability(uint number)
    {
        try
        {
            using (var disk = Open(@"\\.\PhysicalDrive" + number))
            {
                if (!disk.IsInvalid)
                {
                    var descriptor = QueryProperty(disk, 0);
                    if (descriptor != null && ParseBusType(descriptor) == 17 &&
                        ReadNvmeHealth(disk) is { } native) return native;
                }
            }
        }
        catch { /* retain the existing WMI provider fallback */ }
        return ReadWindowsReliability(number);
    }

    private static ReliabilityReading? ReadWindowsReliability(uint number)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                new ManagementScope(@"root\Microsoft\Windows\Storage"),
                new ObjectQuery($"SELECT * FROM MSFT_Disk WHERE Number = {number}"),
                new EnumerationOptions { Timeout = TimeSpan.FromSeconds(4), ReturnImmediately = true });
            using var disks = searcher.Get();
            int diskCount = 0;
            ReliabilityReading? reading = null;
            foreach (ManagementObject disk in disks)
            {
                using (disk)
                {
                    if (++diskCount != 1) return null;
                    using var counters = disk.GetRelated("MSFT_StorageReliabilityCounter", "MSFT_DiskToStorageReliabilityCounter", null, null, null, null, false,
                        new EnumerationOptions { Timeout = TimeSpan.FromSeconds(4), ReturnImmediately = true });
                    int count = 0;
                    foreach (ManagementObject counter in counters)
                    {
                        using (counter)
                        {
                            if (++count != 1) return null;
                            object? Property(string name)
                            {
                                try { return counter[name]; } catch (ManagementException) { return null; }
                            }
                            reading = ParseReliabilityReading(Property("Temperature"), Property("Wear"),
                                Property("PowerOnHours"), Property("ReadErrorsUncorrected"), Property("WriteErrorsUncorrected"));
                        }
                    }
                }
            }
            return diskCount == 1 ? reading : null;
        }
        catch { return null; }
    }

    internal static uint? ParseDiskNumber(ReadOnlySpan<byte> extents)
    {
        // VOLUME_DISK_EXTENTS: aligned DISK_EXTENT begins at byte 8 on win-x64.
        if (extents.Length < 32 || BinaryPrimitives.ReadUInt32LittleEndian(extents) != 1) return null;
        return BinaryPrimitives.ReadUInt32LittleEndian(extents.Slice(8));
    }

    internal static int? ParseDescriptor(ReadOnlySpan<byte> data)
    {
        const int header = 24, item = 16;
        if (data.Length < header) return null;
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(12));
        if (version < header + item || version > size || size > data.Length || size < header || count == 0 ||
            count > (size - header) / item) return null;
        int? composite = null;
        bool seenComposite = false;
        for (int i = 0; i < count; i++)
        {
            var entry = data.Slice(header + i * item, item);
            if (BinaryPrimitives.ReadUInt16LittleEndian(entry) != 0) continue;
            if (seenComposite) return null;
            seenComposite = true;
            int value = BinaryPrimitives.ReadInt16LittleEndian(entry.Slice(2));
            if (SensorService.IsValidTemperature(value)) composite = value;
        }
        return composite;
    }
}
