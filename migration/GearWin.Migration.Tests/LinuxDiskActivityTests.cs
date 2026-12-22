namespace GearWin.Migration.Tests;

public sealed class LinuxDiskActivityTests
{
    private static string Row(string name, ulong read, ulong write, uint minor = 0) =>
        $"8 {minor} {name} 1 0 {read} 0 1 0 {write} 0 0 0 0";
    private static LinuxBlockObservation Inventory(params string[] names) =>
        new(true, false, names.Select(n => new LinuxBlockDevice(n, null, null, null, null)).ToArray());

    [Fact]
    public void RatesUseSectorDeltasAndExcludePartitions()
    {
        var a = LinuxDiskActivity.Parse(Row("sda", 100, 200) + "\n" + Row("sda1", 10, 20, 1));
        var b = LinuxDiskActivity.Parse(Row("sda", 1100, 2200) + "\n" + Row("sda1", 110, 220, 1));
        var result = LinuxDiskActivity.Compare(a, b, 500, Inventory("sda"));
        var row = Assert.Single(result.Devices);
        Assert.Equal(1024000d, row.ReadBytesPerSecond);
        Assert.Equal(2048000d, row.WriteBytesPerSecond);
        Assert.False(result.Incomplete);
    }

    [Fact]
    public void ResetAndChangedIdentityStayUnknownWhileObservedZeroRemainsZero()
    {
        var a = LinuxDiskActivity.Parse(Row("sda", 100, 200) + "\n" + Row("old", 10, 20, 1));
        var b = LinuxDiskActivity.Parse(Row("sda", 90, 200) + "\n" + Row("new", 100, 200, 1));
        var result = LinuxDiskActivity.Compare(a, b, 500, Inventory("sda", "new", "missing"));
        Assert.True(result.Incomplete);
        var sda = result.Devices.Single(r => r.Device == "sda");
        Assert.Null(sda.ReadBytesPerSecond);
        Assert.Equal(0d, sda.WriteBytesPerSecond);
        var replacement = result.Devices.Single(r => r.Device == "new");
        Assert.Null(replacement.ReadBytesPerSecond);
        Assert.Null(replacement.WriteBytesPerSecond);
    }

    [Fact]
    public void DuplicateIdentityMalformedRowsAndInvalidIntervalFailSafely()
    {
        var valid = LinuxDiskActivity.Parse(Row("sda", 0, 0));
        Assert.False(LinuxDiskActivity.Parse(Row("sda", 0, 0) + "\n" + Row("other", 0, 0)).Readable);
        Assert.True(LinuxDiskActivity.Parse("8 0 ../escape 1 0 0 0 1 0 0 0 0 0 0").Incomplete);
        Assert.False(LinuxDiskActivity.Compare(valid, valid, double.NaN, Inventory("sda")).SourceReadable);
        Assert.False(LinuxDiskActivity.Compare(valid, valid, 100, Inventory("sda")).SourceReadable);
        Assert.False(LinuxDiskActivity.Compare(LinuxDiskActivity.Parse(null), valid, 500, Inventory("sda")).SourceReadable);
    }

    [Fact]
    public void SharedRateScaleKeepsZeroAndUnknownSeparate()
    {
        var snapshot = new LinuxHealthSnapshot(1, DateTimeOffset.UtcNow, "fixture", null, 500,
            new(null, null, null, null), null, null, new(false, true, Array.Empty<LinuxThermalZone>()))
        {
            DiskActivity = new(true, true, 500, new LinuxDiskRate[]
            { new("a", 8, 0, 2048, 0), new("b", 8, 1, 512, null) })
        };
        var html = LinuxHealthReport.Render(snapshot);
        Assert.Contains("max=\"2048\" value=\"2048\"", html);
        Assert.Contains("max=\"2048\" value=\"512\"", html);
        Assert.Contains("max=\"2048\" value=\"0\"", html);
        Assert.DoesNotContain("b write rate", html);
        Assert.Contains("512 B/s", html);
    }

    [Fact]
    public void BoundedRowsAndHtmlReportDiscloseScope()
    {
        var many = LinuxDiskActivity.Parse(string.Join("\n", Enumerable.Range(0, LinuxDiskActivity.MaxRows + 1)
            .Select(i => Row("loop" + i, 0, 0, (uint)i))));
        Assert.Equal(LinuxDiskActivity.MaxRows, many.Rows.Count);
        Assert.True(many.Incomplete);
        var snapshot = new LinuxHealthSnapshot(1, DateTimeOffset.UtcNow, "fixture", null, 500,
            new(null, null, null, null), null, null, new(false, true, Array.Empty<LinuxThermalZone>()))
        {
            DiskActivity = new(true, true, 500, new LinuxDiskRate[] { new("test<disk>", 8, 0, 1048576, null) })
        };
        string html = LinuxHealthReport.Render(snapshot);
        Assert.Contains("Observed block I/O", html);
        Assert.Contains("1 MiB/s", html);
        Assert.Contains("test&lt;disk&gt;", html);
        Assert.Contains("Not a benchmark", html);
        Assert.Contains("Shared read/write scale: 0 to 1 MiB/s", html);
        Assert.Contains("max=\"1048576\" value=\"1048576\"", html);
        Assert.DoesNotContain("test&lt;disk&gt; write rate", html);
        Assert.Contains("Unavailable", html);
    }
}
