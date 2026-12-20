using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class SmartHealthWorkerTests
{
    [Theory]
    [InlineData(20, true)]
    [InlineData(21, false)]
    [InlineData(22, null)]
    [InlineData(23, null)]
    [InlineData(0, null)]
    [InlineData(1, null)]
    [InlineData(null, null)]
    public void OnlyExplicitHealthCodesAreKnown(int? code, bool? expected) =>
        Assert.Equal(expected, SmartHealthWorker.Decode(code));

    [Theory]
    [InlineData("c:", "C:")]
    [InlineData("D:\\", "D:")]
    [InlineData("C:\\Windows", null)]
    [InlineData("--reset-tweaks", null)]
    [InlineData("1:", null)]
    public void OnlyDriveLettersAreAccepted(string value, string? expected) =>
        Assert.Equal(expected, SmartHealthWorker.ParseDrive(new[] { SmartHealthWorker.Mode, value }));

    [Fact]
    public void InProcessTestHostDoesNotLaunchHardwareWorkers()
    {
        Assert.Equal("1", System.Environment.GetEnvironmentVariable("GEARWIN_TEST_HOST"));
        Assert.Null(SmartHealthWorker.Read("C:"));
    }

    [Fact]
    public void MixedModesAndMissingArgumentsAreRejected()
    {
        Assert.Null(SmartHealthWorker.ParseDrive(new[] { SmartHealthWorker.Mode }));
        Assert.Null(SmartHealthWorker.ParseDrive(new[] { SmartHealthWorker.Mode, "C:", "--reset-tweaks" }));
        Assert.Null(SmartHealthWorker.ParseDrive(new[] { "--tray", "C:" }));
    }
}
