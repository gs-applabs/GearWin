using System.Collections.Generic;
using System.Linq;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public class GpuAdapterTests
{
    private const string FirstPnp = @"PCI\VEN_1002&DEV_744C&SUBSYS_0E3A1002&REV_CC\6&1&0&00000019";
    private const string SecondPnp = @"PCI\VEN_10DE&DEV_2484&SUBSYS_146B10DE&REV_A1\4&2&0&0008";
    private static readonly string First = GpuAdapterService.LuidKey(0, 0x1a2b3);
    private static readonly string Second = GpuAdapterService.LuidKey(0, 0x2c4d5);

    private static DxgiAdapter Adapter(uint vendor, uint device, uint subSystem, uint revision, string luid, bool software = false) =>
        new("adapter", vendor, device, subSystem, revision, 16L << 30, luid, software);

    private static readonly DxgiAdapter[] Adapters =
    {
        Adapter(0x1002, 0x744C, 0x0E3A1002, 0xCC, First),
        Adapter(0x10DE, 0x2484, 0x146B10DE, 0xA1, Second),
        Adapter(0x1414, 0x8C, 0, 0, GpuAdapterService.LuidKey(0, 9), software: true),
    };

    [Fact]
    public void CountersAreKeptPerAdapterAndNeverBorrowed()
    {
        var usage = GpuAdapterService.UsageByAdapter(new[]
        {
            ($"pid_1_{First}_phys_0_eng_0_engtype_3D", 30f),
            ($"pid_2_{First}_phys_0_eng_0_engtype_3D", 20f),
            ($"pid_2_{Second}_phys_0_eng_0_engtype_3D", 7f),
            ("unreadable", 90f),
        });
        var memory = GpuAdapterService.MemoryByAdapter(new[]
        {
            ($"{First}_phys_0", 1000L), ($"{Second}_phys_0", -1L), ($"{Second}_phys_1", 5L),
        });
        var sensors = new[] { new GpuSensorReading("Radeon", 51, 0.9) };
        var rows = GpuAdapterService.Compose(new[] { ("Radeon", (string?)FirstPnp), ("GeForce", (string?)SecondPnp) },
            Adapters, usage, memory, sensors);

        Assert.Equal(new GpuLiveReading(true, 50, 1000, 51, 0.9), rows[0]);
        Assert.Equal(new GpuLiveReading(true, 7, null, null, null), rows[1]);
    }

    [Fact]
    public void TwoIdenticalCardsStayUnmatched()
    {
        var twin = FirstPnp.Replace("00000019", "00000041");
        var matched = GpuAdapterService.Correlate(new[] { FirstPnp, twin, SecondPnp, @"ROOT\DISPLAY\0000", null }, Adapters);
        Assert.Equal(new[] { null, null, Second, null, null }, matched.Select(a => a?.Luid).ToArray());
        var rows = GpuAdapterService.Compose(new[] { ("Radeon", (string?)FirstPnp), ("Radeon", (string?)twin) }, Adapters,
            new Dictionary<string, int> { [First] = 4 }, new Dictionary<string, long>(),
            new[] { new GpuSensorReading("Radeon", 51, 0.9) });
        Assert.All(rows, row => Assert.Equal(new GpuLiveReading(false, null, null, null, null), row));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConflictingPhysicalLuidsNeverBorrowCounters(bool reverse)
    {
        var conflict = new[] { Adapters[0], Adapters[1] with { Luid = First.ToUpperInvariant() } };
        if (reverse) System.Array.Reverse(conflict);
        var rows = GpuAdapterService.Compose(new[] { ("Radeon", (string?)FirstPnp), ("GeForce", (string?)SecondPnp) },
            conflict, new Dictionary<string, int> { [First] = 60 },
            new Dictionary<string, long> { [First] = 1024 }, System.Array.Empty<GpuSensorReading>());
        Assert.All(rows, row => Assert.Equal(new GpuLiveReading(false, null, null, null, null), row));
    }

    [Fact]
    public void MissingLuidDoesNotHideAnIndependentValidAdapter()
    {
        var inventory = new[] { Adapters[0] with { Luid = "" }, Adapters[1] };
        var matches = GpuAdapterService.Correlate(new[] { FirstPnp, SecondPnp }, inventory);
        Assert.Null(matches[0]);
        Assert.Equal(Second, matches[1]?.Luid);
    }

    [Fact]
    public void DuplicateMemoryInstanceInvalidatesOnlyItsOwnAdapter()
    {
        var memory = GpuAdapterService.MemoryByAdapter(new[]
        {
            ($"{First}_phys_0", 100L), ($"{First.ToUpperInvariant()}_PHYS_0", 100L),
            ($"{Second}_phys_0", 200L), ($"{Second}_phys_1", 300L)
        });
        Assert.False(memory.ContainsKey(First));
        Assert.Equal(500L, memory[Second]);
    }

    [Fact]
    public void EmptyHardwareNamesNeverAuthorizeSensorReadings()
    {
        var rows = GpuAdapterService.Compose(new[] { (" ", (string?)FirstPnp) }, Adapters,
            new Dictionary<string, int>(), new Dictionary<string, long>(),
            new[] { new GpuSensorReading("", 80, 1.2) });
        Assert.True(rows[0].Matched);
        Assert.Null(rows[0].TemperatureCelsius);
        Assert.Null(rows[0].Volts);
    }

    [Fact]
    public void LuidAndInstanceNamesUseTheSameKey()
    {
        Assert.Equal("luid_0x00000000_0x0001a2b3", First);
        Assert.Equal(First, GpuAdapterService.AdapterKey("luid_0x00000000_0x0001A2B3_phys_0"));
        Assert.Equal(First, GpuAdapterService.AdapterKey("pid_9_luid_0x00000000_0x0001a2b3_phys_0_eng_3_engtype_Copy"));
        Assert.Null(GpuAdapterService.AdapterKey("_Total"));
    }


    [Fact]
    public void BenchmarkCandidatesRequireCompleteAndUniquePhysicalInventory()
    {
        var first = Adapters[0] with { Description = "Radeon" };
        var second = Adapters[1] with { Description = "GeForce" };
        var entries = new[] { (first, 0u), (second, 0u), (Adapters[2], 2u) };
        Assert.Equal(new[] { first, second }, GpuAdapterService.BenchmarkCandidates(entries, true));
        Assert.Empty(GpuAdapterService.BenchmarkCandidates(entries, false));
        Assert.Empty(GpuAdapterService.BenchmarkCandidates(new[] { (first, 0u), (second with { Luid = first.Luid }, 0u) }, true));
        Assert.Empty(GpuAdapterService.BenchmarkCandidates(new[] { (first, 0u), (second with { Description = " radeon " }, 0u) }, true));
        Assert.Empty(GpuAdapterService.BenchmarkCandidates(new[] { (first, 0u), (second with { Description = "Radeon" }, 1u) }, true));
        Assert.Equal(new[] { first }, GpuAdapterService.BenchmarkCandidates(new[] { (first, 0u), (second, 1u) }, true));
    }

    [Fact]
    public void WindowsListsItsAdaptersWithStableKeys()
    {
        // Read only; a machine without any adapter returns an empty list.
        var adapters = GpuAdapterService.ReadAdapters();
        Assert.All(adapters, a =>
        {
            Assert.False(string.IsNullOrWhiteSpace(a.Description));
            Assert.Equal(a.Luid, GpuAdapterService.AdapterKey(a.Luid + "_phys_0"));
        });
        Assert.Equal(adapters.Count, adapters.Select(a => a.Luid).Distinct().Count());
    }
}
