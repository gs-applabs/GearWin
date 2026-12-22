namespace GearWin.Migration.Tests;

public sealed class LinuxHardwareMonitorTests
{
    [Fact]
    public void ConfirmedTemperatureUnitsAndFanSpeedsDoNotLeakIntoUnknownDrivers()
    {
        var actual = LinuxHardwareMonitor.Collect(new[] { "hwmon0", "hwmon1" },
            _ => new[] { "temp1_input", "fan1_input" },
            (device, attr) => attr switch
            {
                "name" => device == "hwmon0" ? "coretemp" : "unknown_driver",
                "temp1_input" => "42500",
                "fan1_input" => "0",
                _ => null
            });
        Assert.True(actual.SourceReadable);
        Assert.False(actual.Incomplete);
        var known = actual.Channels.Single(c => c.Device == "hwmon0" && c.Channel == "temp1");
        Assert.Equal(42.5, known.Value);
        Assert.Equal("°C", known.Unit);
        var unknown = actual.Channels.Single(c => c.Device == "hwmon1" && c.Channel == "temp1");
        Assert.Equal(42500L, unknown.RawValue);
        Assert.Null(unknown.Value);
        Assert.Null(unknown.Unit);
        Assert.All(actual.Channels.Where(c => c.Channel == "fan1"), c =>
        { Assert.Equal(0d, c.Value); Assert.Equal("RPM", c.Unit); });
    }

    [Fact]
    public void InvalidNamesMissingValuesAndDuplicatesNeverBecomeMeasurements()
    {
        var actual = LinuxHardwareMonitor.Collect(new[] { "../other", "hwmon0", "hwmon0" },
            _ => new[] { "../temp1_input", "temp1_input", "temp1_input", "fan1_input" },
            (device, attr) =>
            {
                Assert.Equal("hwmon0", device);
                return attr switch { "name" => "coretemp", "temp1_input" => "NaN", "fan1_input" => "-1", _ => "invalid\u0001label" };
            });
        Assert.True(actual.Incomplete);
        Assert.Equal(2, actual.Channels.Count);
        Assert.All(actual.Channels, c => { Assert.Null(c.Value); Assert.Null(c.Label); });
    }

    [Fact]
    public void ChannelAndDeviceEnumerationAreBounded()
    {
        var actual = LinuxHardwareMonitor.Collect(Enumerable.Range(0, 100).Select(i => "hwmon" + i),
            _ => Enumerable.Range(1, 200).Select(i => "fan" + i + "_input"),
            (_, attr) => attr == "name" ? "fixture" : "100");
        Assert.Equal(LinuxHardwareMonitor.MaxChannels, actual.Channels.Count);
        Assert.True(actual.Incomplete);
        var empty = LinuxHardwareMonitor.Collect(Enumerable.Range(0, 100).Select(i => "hwmon" + i),
            _ => Array.Empty<string>(), (_, _) => "fixture");
        Assert.True(empty.Incomplete);
        Assert.Empty(empty.Channels);
    }

    [Fact]
    public void OfflineReportShowsRawUnitsAndEscapesLabels()
    {
        var snapshot = new LinuxHealthSnapshot(1, DateTimeOffset.UtcNow, "fixture", null, 500,
            new(null, null, null, null), null, null, new(false, true, Array.Empty<LinuxThermalZone>()))
        {
            HardwareMonitor = new(true, false, new LinuxHwmonChannel[]
            { new("hwmon0", "<driver>", "temp1", "<label>", 1234, null, null) })
        };
        var html = LinuxHealthReport.Render(snapshot);
        Assert.Contains("1234 (raw; unit unconfirmed)", html);
        Assert.Contains("&lt;driver&gt;", html);
        Assert.Contains("&lt;label&gt;", html);
        Assert.DoesNotContain("<driver>", html);
    }
}
