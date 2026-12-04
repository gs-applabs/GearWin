using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class GpuMemoryProbeTests
{
    private const long GiB = 1073741824L;

    [Fact]
    public void DriverSizeBeatsTheTruncated32BitField()
    {
        Assert.Equal(16.0, GpuMemoryProbe.ResolveGb(16 * GiB, 4293918720));
        Assert.Equal(24.0, GpuMemoryProbe.ResolveGb(24 * GiB, 0));
    }

    [Fact]
    public void SaturatedOrMissingValuesStayUnknown()
    {
        Assert.Null(GpuMemoryProbe.ResolveGb(null, uint.MaxValue));
        Assert.Null(GpuMemoryProbe.ResolveGb(null, 0xFFF00000));
        Assert.Null(GpuMemoryProbe.ResolveGb(-1, null));
        Assert.Null(GpuMemoryProbe.ResolveGb(long.MaxValue, null));
        Assert.Equal(2.0, GpuMemoryProbe.ResolveGb(null, (uint)(2 * GiB)));
    }

    [Fact]
    public void RegistryValueFormsAreParsed()
    {
        Assert.Equal(8 * GiB, GpuMemoryProbe.ParseDriverBytes(8 * GiB));
        Assert.Equal(8 * GiB, GpuMemoryProbe.ParseDriverBytes(BitConverter.GetBytes(8 * GiB)));
        Assert.Null(GpuMemoryProbe.ParseDriverBytes("8"));
        Assert.Null(GpuMemoryProbe.ParseDriverBytes(new byte[4]));
    }

    [Fact]
    public void OnlyAnExactDisplayClassInstanceIsFollowed()
    {
        Assert.EndsWith(@"\0001", GpuMemoryProbe.ClassSubKey(@"{4d36e968-e325-11ce-bfc1-08002be10318}\0001"));
        Assert.Null(GpuMemoryProbe.ClassSubKey(@"{4d36e972-e325-11ce-bfc1-08002be10318}\0001"));
        Assert.Null(GpuMemoryProbe.ClassSubKey(@"{4d36e968-e325-11ce-bfc1-08002be10318}\..\x"));
        Assert.Null(GpuMemoryProbe.ReadDriverBytes(@"PCI\..\x"));
        Assert.Null(GpuMemoryProbe.ReadDriverBytes(null));
    }
}
