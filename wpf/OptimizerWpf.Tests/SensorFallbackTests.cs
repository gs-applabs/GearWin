using System;
using System.Buffers.Binary;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class SensorFallbackTests
{
    [Theory]
    [InlineData(0.0, false)]
    [InlineData(-273.0, false)]
    [InlineData(45.0, true)]
    [InlineData(150.0, true)]
    [InlineData(151.0, false)]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, false)]
    public void InvalidSensorValuesAreNotDisplayed(double value, bool expected)
        => Assert.Equal(expected, SensorService.IsValidTemperature(value));

    [Theory]
    [InlineData("DIMM #0", true)]
    [InlineData("Composite Temperature", true)]
    [InlineData("Warning Temperature", false)]
    [InlineData("Critical Temperature", false)]
    [InlineData("Thermal Sensor High Limit", false)]
    [InlineData("Temperature Sensor Resolution", false)]
    [InlineData("Core Distance to TjMax", false)]
    [InlineData("CPU Temperature Offset", false)]
    [InlineData("CPU Target Temperature", false)]
    [InlineData("CPU Die (average)", true)]
    [InlineData("Core (Tctl/Tdie)", true)]
    public void LiveSensorIsNotConfusedWithLimit(string name, bool expected)
        => Assert.Equal(expected, SensorService.IsLiveTemperatureName(name));

    private static byte[] Descriptor(short temperature, ushort index = 0)
    {
        var bytes = new byte[40];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 40);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 40);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(24), index);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(26), temperature);
        return bytes;
    }

    [Theory]
    [InlineData(42, 42)]
    [InlineData(0, null)]
    [InlineData(-32768, null)]
    [InlineData(999, null)]
    public void NativeDescriptorReturnsOnlyValidCompositeTemperature(int temperature, int? expected)
        => Assert.Equal(expected, StorageTemperatureService.ParseDescriptor(Descriptor((short)temperature)));

    [Fact]
    public void NativeDescriptorRejectsNonCompositeAndTruncatedData()
    {
        Assert.Null(StorageTemperatureService.ParseDescriptor(Descriptor(44, 1)));
        Assert.Null(StorageTemperatureService.ParseDescriptor(Descriptor(44).AsSpan(0, 27)));
        var malformed = Descriptor(44);
        BinaryPrimitives.WriteUInt16LittleEndian(malformed.AsSpan(12), 99);
        Assert.Null(StorageTemperatureService.ParseDescriptor(malformed));
    }

    [Fact]
    public void StorageDescriptorRejectsConflictingPrimarySensorAndInvalidVersion()
    {
        var duplicate = new byte[56];
        Descriptor(42).CopyTo(duplicate, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(duplicate.AsSpan(4), 56);
        BinaryPrimitives.WriteUInt16LittleEndian(duplicate.AsSpan(12), 2);
        BinaryPrimitives.WriteInt16LittleEndian(duplicate.AsSpan(42), 60);
        Assert.Null(StorageTemperatureService.ParseDescriptor(duplicate));
        BinaryPrimitives.WriteUInt16LittleEndian(duplicate.AsSpan(40), 1);
        Assert.Equal(42, StorageTemperatureService.ParseDescriptor(duplicate));
        var invalid = Descriptor(42);
        BinaryPrimitives.WriteUInt32LittleEndian(invalid, 41);
        Assert.Null(StorageTemperatureService.ParseDescriptor(invalid));
        BinaryPrimitives.WriteUInt32LittleEndian(invalid, 24);
        Assert.Null(StorageTemperatureService.ParseDescriptor(invalid));
    }

    [Fact]
    public void AggregateTemperatureIgnoresUnknownReadingsAndVendorOrder()
    {
        Assert.Equal(75, SensorService.HighestTemperature(40, null, 75, 0, 999));
        Assert.Equal(75, SensorService.HighestTemperature(75, 40));
        Assert.Null(SensorService.HighestTemperature(null, 0, 999));
    }

    [Theory]
    [InlineData(1000L, 0L, true)]
    [InlineData(3000L, 1000L, false)]
    [InlineData(4000L, 1000L, true)]
    [InlineData(900L, 1000L, true)]
    public void SensorRefreshRecoversFromClockDiscontinuity(long now, long last, bool expected)
        => Assert.Equal(expected, SensorService.RefreshDue(now, last));

    [Fact]
    public void ReliabilityCountersPreserveUnsignedValuesAndUnknownFields()
    {
        var reading = StorageTemperatureService.ParseReliabilityReading((byte)42, (byte)12, (ushort)4200, 0UL, 15UL);
        Assert.Equal(42, reading.Temperature);
        Assert.Equal(12, reading.WearPercent);
        Assert.Equal(4200UL, reading.PowerOnHours);
        Assert.Equal(0UL, reading.ReadErrorsUncorrected);
        Assert.Equal(15UL, reading.WriteErrorsUncorrected);
        var unknown = StorageTemperatureService.ParseReliabilityReading(null, (byte)101, ushort.MaxValue, ulong.MaxValue, -1);
        Assert.Null(unknown.Temperature);
        Assert.Null(unknown.WearPercent);
        Assert.Null(unknown.PowerOnHours);
        Assert.Null(unknown.ReadErrorsUncorrected);
        Assert.Null(unknown.WriteErrorsUncorrected);
    }

    [Fact]
    public void ReliabilityCountersDoNotConvertTextOrSignedValues()
    {
        Assert.Null(StorageTemperatureService.ReadUnsignedCounter("0"));
        Assert.Null(StorageTemperatureService.ReadUnsignedCounter(0));
        Assert.Null(StorageTemperatureService.ReadUnsignedCounter(0.0));
        Assert.Null(StorageTemperatureService.ReadUnsignedCounter(byte.MaxValue));
        Assert.Null(StorageTemperatureService.ReadUnsignedCounter(uint.MaxValue));
        Assert.Equal(0UL, StorageTemperatureService.ReadUnsignedCounter((byte)0));
    }

    [Fact]
    public void ReliabilityDisplayDistinguishesUnavailableAndZero()
    {
        var reading = new StorageTemperatureService.ReliabilityReading(null, 0, null, 0, null);
        var display = OptimizerWpf.Views.SystemView.FormatReliability(reading, false, "N/A");
        Assert.Contains("Temperature: N/A", display);
        Assert.Contains("Wear: 0%", display);
        Assert.Contains("Power-on hours: N/A", display);
        Assert.Contains("0 / N/A", display);
        Assert.Contains("N/A", OptimizerWpf.Views.SystemView.FormatReliability(null, true, "N/A"));
    }

    [Fact]
    public void VolumeExtentMappingRejectsMultipleDisksAndShortBuffers()
    {
        var extents = new byte[32];
        BinaryPrimitives.WriteUInt32LittleEndian(extents, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(extents.AsSpan(8), 3);
        Assert.Equal(3u, StorageTemperatureService.ParseDiskNumber(extents));
        Assert.Null(StorageTemperatureService.ParseDiskNumber(extents.AsSpan(0, 12)));
        BinaryPrimitives.WriteUInt32LittleEndian(extents, 2);
        Assert.Null(StorageTemperatureService.ParseDiskNumber(extents));
    }

    [Fact]
    public void AdlInventoryUsesActualIndicesAndRejectsAbsentOrForeignAdapters()
    {
        const int size = SensorService.AdlAdapterInfoSize;
        var data = new byte[size * 5];
        void Row(int row, int index, int vendor, int exists)
        {
            var span = data.AsSpan(row * size, size);
            BinaryPrimitives.WriteInt32LittleEndian(span, size);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], index);
            BinaryPrimitives.WriteInt32LittleEndian(span[276..], vendor);
            BinaryPrimitives.WriteInt32LittleEndian(span[796..], exists);
        }
        Row(0, 7, 1002, 1);
        Row(1, 21, 0x1002, 1);
        Row(2, 7, 1002, 1);
        Row(3, 35, 1002, 0);
        Row(4, 90, 0x8086, 1);
        Assert.Equal(new[] { 7, 21 }, SensorService.ParseAdlAdapterIndices(data));
        Assert.Empty(SensorService.ParseAdlAdapterIndices(data.AsSpan(1)));
        Row(4, -1, 1002, 1);
        Assert.Empty(SensorService.ParseAdlAdapterIndices(data));
    }

    [Fact]
    public void CpuAndGpuSelectionRejectUnrelatedThermalZones()
    {
        var cpu = new[] { "CPU Package", "CPU Die", "Tdie", "Tctl", "Core #" };
        var gpu = new[] { "GPU Core", "Core", "GPU Hot Spot", "Hot Spot", "GPU Junction", "Junction" };
        Assert.Equal(57, SensorService.SelectTemperature(LibreHardwareMonitor.Hardware.HardwareType.Cpu,
            new[] { ("SoC Package", 90.0), ("CPU Package", 57.0), ("Core #0", 65.0) }, cpu));
        Assert.Equal(61, SensorService.SelectTemperature(LibreHardwareMonitor.Hardware.HardwareType.Cpu,
            new[] { ("Core (Tctl/Tdie)", 61.0), ("CPU Die Offset", 90.0) }, cpu));
        Assert.Null(SensorService.SelectTemperature(LibreHardwareMonitor.Hardware.HardwareType.Cpu,
            new[] { ("VRM Core", 60.0), ("Package Power", 40.0) }, cpu));
        Assert.Equal(67, SensorService.SelectTemperature(LibreHardwareMonitor.Hardware.HardwareType.GpuAmd,
            new[] { ("GPU Memory Junction", 92.0), ("GPU Core", 67.0) }, gpu));
        Assert.Null(SensorService.SelectTemperature(LibreHardwareMonitor.Hardware.HardwareType.GpuNvidia,
            new[] { ("GPU Memory Junction", 92.0), ("VRM Core", 80.0) }, gpu));
    }

    [Fact]
    public void MemoryInventorySeparatesConfiguredSpeedAndUnknownCapacity()
    {
        var a = MyDeviceService.ParseMemoryModule(17179869184UL, 5600U, 4800U, (ushort)34,
            "Vendor", "DIMM A1", "BANK 0", "Part 123 ");
        Assert.Equal(16, a.CapacityGb);
        Assert.Equal("DDR5", a.Type);
        Assert.Equal(5600, a.SpeedMhz);
        Assert.Equal(4800, a.ConfiguredSpeed);
        Assert.Equal("Part 123", a.PartNumber);
        var b = MyDeviceService.ParseMemoryModule(null, 0U, uint.MaxValue, (ushort)35, null, null, "BANK 1", null);
        Assert.Null(b.CapacityBytes);
        Assert.Null(b.ConfiguredSpeed);
        Assert.Equal("LPDDR5", b.Type);
        Assert.Equal("BANK 1", b.Location);
        Assert.False(MyDeviceService.SummarizeMemory(new[] { a, b }, true).InventoryComplete);
        Assert.False(MyDeviceService.SummarizeMemory(new[] { a }, false).InventoryComplete);
        Assert.True(MyDeviceService.SummarizeMemory(new[] { a }, true).InventoryComplete);
        Assert.Equal(16, MyDeviceService.SummarizeMemory(new[] { a }, true).TotalGb);
    }

    [Fact]
    public void NvmeHealthDescriptorValidatesIdentityAndBoundsAndRetainsWearAbove100()
    {
        var buffer = StorageTemperatureService.NvmeHealthRequest();
        Assert.Equal(50u, BinaryPrimitives.ReadUInt32LittleEndian(buffer));
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, 48);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(4), 48);
        var log = buffer.AsSpan(48);
        log[0] = 4;
        BinaryPrimitives.WriteUInt16LittleEndian(log[1..], 315);
        log[3] = 98;
        log[5] = 123;
        BinaryPrimitives.WriteUInt64LittleEndian(log[128..], 12000);
        BinaryPrimitives.WriteUInt64LittleEndian(log[144..], 5);
        BinaryPrimitives.WriteUInt64LittleEndian(log[160..], 7);
        var result = StorageTemperatureService.ParseNvmeHealthDescriptor(buffer)!;
        Assert.True(result.IsNvmeLog);
        Assert.Equal(42, result.Temperature);
        Assert.Equal(123, result.WearPercent);
        Assert.Equal((byte)4, result.CriticalWarning);
        Assert.Equal(98, result.AvailableSpare);
        Assert.Equal(12000UL, result.PowerOnHours);
        Assert.Equal(5UL, result.UnsafeShutdowns);
        Assert.Equal(7UL, result.MediaErrors);
        Assert.Null(result.ReadErrorsUncorrected);
        Assert.Contains("123%", OptimizerWpf.Views.SystemView.FormatReliability(result, false, "N/A"));
        log[136] = 1;
        Assert.Null(StorageTemperatureService.ParseNvmeHealthDescriptor(buffer)!.PowerOnHours);
        Assert.Null(StorageTemperatureService.ParseNvmeHealthDescriptor(buffer.AsSpan(0, buffer.Length - 1)));
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(24), uint.MaxValue);
        Assert.Null(StorageTemperatureService.ParseNvmeHealthDescriptor(buffer));
        Assert.Null(StorageTemperatureService.ParseNvmeHealthLog(new byte[512]));
    }

    [Fact]
    public void MemoryThermalsPreserveHardwareIdentityAndRejectLimitsAndAmbiguousNames()
    {
        var rows = SensorService.SelectMemoryReadings(new[]
        {
            ("/ram/0", "DIMM", "Temperature", 42.0),
            ("/ram/1", "DIMM", "Temperature", 51.0),
            ("/ram/1", "DIMM", "Temperature Limit", 85.0),
            ("/ram/2", "DIMM", "Temperature", 0.0),
            ("/ram/3", "DIMM", "Temperature", 40.0),
            ("/ram/3", "DIMM", "Temperature", 43.0)
        });
        Assert.Equal(2, rows.Count);
        Assert.Equal("/ram/0", rows[0].HardwareId);
        Assert.Equal(51, rows[1].Celsius);
    }
}
