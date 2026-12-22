namespace GearWin.Migration.Tests;

public sealed class LinuxBlockInventoryTests
{
    [Fact]
    public void KernelCapacityUses512ByteSectorsAndNeverOverflows()
    {
        Assert.Equal(0L, LinuxBlockInventory.Capacity("0"));
        Assert.Equal(1048576L, LinuxBlockInventory.Capacity("2048\n"));
        Assert.Null(LinuxBlockInventory.Capacity("-1"));
        Assert.Null(LinuxBlockInventory.Capacity("9223372036854775807"));
        Assert.Null(LinuxBlockInventory.Capacity(null));
        Assert.Null(LinuxBlockInventory.Flag("2"));
        Assert.Equal(false, LinuxBlockInventory.Flag("0"));
        Assert.Equal(true, LinuxBlockInventory.Flag("1\n"));
    }

    [Fact]
    public void KernelDeviceRowsKeepUnknownSeparateAndNeverSumOverlappingDevices()
    {
        var rows = LinuxBlockInventory.Collect(new[] { "dm-0", "nvme0n1", "../escape", "nvme0n1" },
            (name, attr) =>
            {
                Assert.Contains(name, new[] { "dm-0", "nvme0n1" });
                return attr switch { "size" => "2048", "ro" => "0", "removable" => null,
                    "queue/rotational" => name == "dm-0" ? null : "0", _ => throw new Exception("Unexpected attribute") };
            });
        Assert.True(rows.SourceReadable);
        Assert.True(rows.Incomplete);
        Assert.Equal(2, rows.Devices.Count);
        Assert.Equal(1048576L, rows.Devices[0].CapacityBytes);
        Assert.Null(rows.Devices[0].Rotational);
        Assert.Equal(false, rows.Devices[1].Rotational);
        Assert.Null(rows.Devices[1].Removable);
    }

    [Fact]
    public void EnumerationIsBoundedAndCancellationStopsBeforeRead()
    {
        var rows = LinuxBlockInventory.Collect(Enumerable.Range(0, 500).Select(i => "loop" + i),
            (_, attr) => attr == "size" ? "0" : "1");
        Assert.Equal(LinuxBlockInventory.MaxDevices, rows.Devices.Count);
        Assert.True(rows.Incomplete);
        Assert.ThrowsAny<OperationCanceledException>(() => LinuxBlockInventory.Collect(new[] { "sda" },
            (_, _) => throw new Exception("No reads after cancellation"), new CancellationToken(true)));
    }

    [Fact]
    public void ReportDoesNotConfuseKernelCapacityWithFreeSpaceOrPhysicalHealth()
    {
        var snapshot = new LinuxHealthSnapshot(1, DateTimeOffset.UtcNow, "fixture", null, 500,
            new(null, null, null, null), null, null, new(false, true, Array.Empty<LinuxThermalZone>()))
        {
            BlockDevices = new(true, true, new LinuxBlockDevice[]
            { new("virtual<device>", 1L << 30, true, null, false), new("loop0", null, null, null, null) })
        };
        var html = LinuxHealthReport.Render(snapshot);
        Assert.Contains("Kernel block devices", html);
        Assert.Contains("1 GiB", html);
        Assert.Contains("virtual&lt;device&gt;", html);
        Assert.Contains("Not a physical disk count", html);
        Assert.Contains("Unavailable", html);
        Assert.DoesNotContain("virtual<device>", html);
    }
}
