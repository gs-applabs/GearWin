using System;
using System.Buffers.Binary;
using System.Text;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class DiskIdentityTests
{
    private static byte[] Descriptor(string product, string serial, int bus = 17)
    {
        var data = new byte[128];
        BinaryPrimitives.WriteUInt32LittleEndian(data, 40);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 128);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16), 40);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24), 80);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(28), (uint)bus);
        Encoding.ASCII.GetBytes(product).CopyTo(data, 40);
        Encoding.ASCII.GetBytes(serial).CopyTo(data, 80);
        return data;
    }

    [Fact]
    public void TheDescriptorYieldsTheDevicesOwnIdentity()
    {
        var identity = StorageTemperatureService.ParseIdentity(Descriptor(" Fast Disk ", "S1"));
        Assert.Equal(new StorageTemperatureService.DiskIdentity(17, "", "Fast Disk", "", "S1"), identity);
        Assert.Null(StorageTemperatureService.ParseIdentity(Descriptor("", "")));
        var outside = Descriptor("Disk", "S1");
        BinaryPrimitives.WriteUInt32LittleEndian(outside.AsSpan(24), 4000);
        Assert.Null(StorageTemperatureService.ParseIdentity(outside));
        Assert.Null(StorageTemperatureService.ParseIdentity(new byte[10]));
    }

    [Fact]
    public void AReusedDiskNumberOrATopologyChangeDiscardsTheReading()
    {
        var first = StorageTemperatureService.ParseIdentity(Descriptor("Disk", "S1"));
        var again = StorageTemperatureService.ParseIdentity(Descriptor("Disk", "S1"));
        var other = StorageTemperatureService.ParseIdentity(Descriptor("Disk", "S2"));
        Assert.True(StorageTemperatureService.SameObservation(1, 1, first, again, 4, 4));
        Assert.False(StorageTemperatureService.SameObservation(1, 1, first, other, 4, 4));
        Assert.False(StorageTemperatureService.SameObservation(1, 2, first, again, 4, 4));
        Assert.False(StorageTemperatureService.SameObservation(1, null, first, again, 4, 4));
        Assert.False(StorageTemperatureService.SameObservation(1, 1, null, null, 4, 4));
        Assert.False(StorageTemperatureService.SameObservation(1, 1, first, again, 4, 5));
    }
}
