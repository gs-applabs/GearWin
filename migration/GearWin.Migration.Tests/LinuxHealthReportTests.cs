namespace GearWin.Migration.Tests;

public sealed class LinuxHealthReportTests
{
    private static LinuxHealthSnapshot Sample(double? cpu = 0) => new(1,
        new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero),
        "Scope <script>alert(1)</script>", cpu, 500, new(8L << 30, 4L << 30, 0, 0),
        new(1, 2, 3), 7200, new(true, true, new LinuxThermalZone[]
        { new("thermal_zone0", "test <img src=x>", 42.5), new("thermal_zone1", null, null) }));

    [Fact]
    public void OfflineReportEscapesTextAndSeparatesZeroFromUnknown()
    {
        var html = LinuxHealthReport.Render(Sample());
        Assert.Contains("value=\"0\"", html);
        Assert.Contains("value=\"50\"", html);
        Assert.Contains("No swap capacity reported.", html);
        Assert.Contains("42.5", html);
        Assert.Contains("Unavailable", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("&lt;img", html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<img", html);
        Assert.Contains("default-src 'none'", html);
        Assert.DoesNotContain("http://", html);
        Assert.DoesNotContain("https://", html);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1d)]
    [InlineData(101d)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void MissingOrInvalidCpuDoesNotProduceAMeter(double? cpu)
    {
        var html = LinuxHealthReport.Render(Sample(cpu));
        Assert.DoesNotContain("aria-label=\"CPU non-idle\"", html);
        Assert.Contains("aria-label=\"Memory used\"", html);
    }
}
