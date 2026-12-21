using System;
using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class BenchmarkSafetyTests
{
    [Theory]
    [InlineData("c", "C:\\")]
    [InlineData("D:", "D:\\")]
    [InlineData("z:\\", "Z:\\")]
    public void NormalizesOnlyDriveRoot(string input, string expected)
        => Assert.Equal(expected, SystemService.BenchmarkRoot(input));

    [Theory]
    [InlineData("")]
    [InlineData("1:")]
    [InlineData("C:\\Windows")]
    [InlineData("C:foo")]
    [InlineData("\\\\server\\share")]
    [InlineData("C:/")]
    [InlineData("C::")]
    public void RejectsNonDrivePaths(string input)
        => Assert.Throws<ArgumentException>(() => SystemService.BenchmarkRoot(input));

    [Theory]
    [InlineData("Write", 0, 0)]
    [InlineData("Write", 128, 25)]
    [InlineData("Write", 256, 50)]
    [InlineData("Flush", 256, 50)]
    [InlineData("Read", 0, 50)]
    [InlineData("Read", 128, 75)]
    [InlineData("Read", 256, 100)]
    public void ProgressIsBasedOnActualPhaseBytes(string phase, long bytes, double percent)
    {
        var report = new BenchmarkProgress(Enum.Parse<BenchmarkPhase>(phase), bytes, 256);
        Assert.Equal(percent, report.Percent);
    }

    [Fact]
    public async System.Threading.Tasks.Task CancelledBenchmarkDoesNotAdmitDiskWork()
    {
        using var cts = new System.Threading.CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SystemService.RunBenchmarkAsync("invalid drive", null, cts.Token));
    }

    private static BenchmarkResult Measurement(double write, double read, string? volume, int minute = 0, string? error = null) =>
        new(write, read, error) { VolumeIdentity = volume, CapturedAtUtc = new DateTimeOffset(2026, 12, 21, 12, minute, 0, TimeSpan.Zero) };

    [Fact]
    public void BenchmarkComparisonUsesOnlyEarlierSameVolumeMeasurements()
    {
        var before = Measurement(100, 200, "volume-a");
        var after = Measurement(125, 100, "volume-A", 1);
        var delta = BenchmarkComparison.Compare(before, after);
        Assert.NotNull(delta);
        Assert.Equal(25, delta!.WritePercent);
        Assert.Equal(-50, delta.ReadPercent);
        Assert.Null(BenchmarkComparison.Compare(before, after with { VolumeIdentity = "volume-b" }));
        Assert.Null(BenchmarkComparison.Compare(after, before));
        Assert.Null(BenchmarkComparison.Compare(null, after));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(-1, 100)]
    [InlineData(100, 0)]
    [InlineData(double.NaN, 100)]
    [InlineData(100, double.PositiveInfinity)]
    public void InvalidBenchmarkMeasurementsCannotBeCompared(double write, double read)
    {
        Assert.Null(BenchmarkComparison.Compare(Measurement(write, read, "volume-a"), Measurement(100, 100, "volume-a", 1)));
    }

    [Fact]
    public void MissingIdentityOrProviderErrorCannotCreateComparison()
    {
        var prior = Measurement(100, 100, "volume-a");
        Assert.Null(BenchmarkComparison.Compare(prior, Measurement(100, 100, null, 1)));
        Assert.Null(BenchmarkComparison.Compare(prior, Measurement(100, 100, "volume-a", 1, "failed")));
    }

    [Fact]
    public void ExistingFileIsNeverTruncatedOrDeleted()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".bin");
        try
        {
            File.WriteAllText(path, "preserve");
            Assert.Throws<IOException>(() => SystemService.OpenBenchmarkFile(path, 4096));
            Assert.Equal("preserve", File.ReadAllText(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void OwnedFileCanBeReadAndIsDeletedOnClose()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".bin");
        using (var stream = SystemService.OpenBenchmarkFile(path, 4096))
        {
            stream.WriteByte(42);
            stream.Flush(true);
            stream.Position = 0;
            Assert.Equal(42, stream.ReadByte());
        }
        Assert.False(File.Exists(path));
    }
}
