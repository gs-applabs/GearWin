namespace GearWin.Migration.Tests;

public sealed class LinuxHealthDiagnosticsTests
{
    [Fact]
    public void CpuUsesOnlyTheEightNonDuplicatedAggregateCounters()
    {
        var before = LinuxHealthDiagnostics.ParseCpu("cpu  100 0 20 100 10 0 0 0 99 0\ncpu0 1 1 1 1");
        var after = LinuxHealthDiagnostics.ParseCpu("cpu  120 0 30 160 20 0 0 0 119 0");
        Assert.Equal(30d, LinuxHealthDiagnostics.CpuNonIdle(before, after));
        Assert.Null(LinuxHealthDiagnostics.CpuNonIdle(before, before));
        Assert.Null(LinuxHealthDiagnostics.CpuNonIdle(after, before));
        Assert.Null(LinuxHealthDiagnostics.ParseCpu("cpu0 1 2 3 4 5 6 7 8"));
        Assert.Null(LinuxHealthDiagnostics.ParseCpu("cpu -1 0 0 0 0 0 0 0"));
    }

    [Fact]
    public void MemoryUsesAvailableAndNeverSubstitutesFreeOrInventsZero()
    {
        var good = LinuxHealthDiagnostics.ParseMemory("MemTotal: 1000 kB\nMemAvailable: 600 kB\nMemFree: 1 kB\nSwapTotal: 0 kB\nSwapFree: 0 kB");
        Assert.Equal(1024000L, good.TotalBytes);
        Assert.Equal(40d, good.UsedPercent);
        Assert.Equal(0L, good.SwapTotalBytes);
        Assert.Equal(0L, good.SwapFreeBytes);
        Assert.Null(LinuxHealthDiagnostics.ParseMemory("MemTotal: 100 kB\nMemFree: 50 kB").UsedPercent);
        Assert.Null(LinuxHealthDiagnostics.ParseMemory("MemTotal: 100 kB\nMemAvailable: 101 kB").AvailableBytes);
        Assert.Null(LinuxHealthDiagnostics.ParseMemory("MemTotal: 100 kB\nMemTotal: 100 kB\nMemAvailable: 1 kB").TotalBytes);
        Assert.Null(LinuxHealthDiagnostics.ParseMemory("MemTotal: 9223372036854775807 kB").TotalBytes);
    }

    [Fact]
    public void LoadAndUptimeKeepUnknownDistinctFromObservedZero()
    {
        Assert.Equal(new LinuxLoadObservation(0, 0.5, 1.25), LinuxHealthDiagnostics.ParseLoad("0.00 0.50 1.25 1/100 10"));
        Assert.Null(LinuxHealthDiagnostics.ParseLoad("NaN 1 2"));
        Assert.Null(LinuxHealthDiagnostics.ParseLoad("-1 1 2"));
        Assert.Equal(0d, LinuxHealthDiagnostics.ParseUptime("0.00 0.00"));
        Assert.Null(LinuxHealthDiagnostics.ParseUptime("unreadable"));
    }

    [Fact]
    public async Task ActualLinuxProcfsIsReadableWithoutElevation()
    {
        if (!OperatingSystem.IsLinux()) return; // Windows uses its existing native provider.
        var result = await LinuxHealthDiagnostics.CaptureAsync();
        Assert.Equal(1, result.SchemaVersion);
        Assert.True(result.Memory.TotalBytes > 0);
        Assert.True(result.UptimeSeconds >= 0);
        Assert.NotNull(result.LoadAverage);
        Assert.InRange(result.CpuNonIdlePercent ?? 0, 0, 100);
        Assert.True(result.CpuSampleMilliseconds >= 450);
    }

    [Fact]
    public async Task CancellationOrUnsupportedPlatformDoesNotReadHost()
    {
        if (OperatingSystem.IsLinux())
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => LinuxHealthDiagnostics.CaptureAsync(new CancellationToken(true)));
        else
            await Assert.ThrowsAsync<ArgumentException>(() => LinuxHealthDiagnostics.CaptureAsync());
    }
}
