using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class GpuBufferBenchmarkTests
{
    private static readonly DxgiAdapter Adapter = new("Fixture GPU", 1, 2, 3, 4, 1024, "fixture-luid", false);
    private static readonly DateTimeOffset T = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    [DllImport("d3d11.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int D3D11CreateDevice(IntPtr adapter, uint driverType, IntPtr software, uint flags,
        IntPtr featureLevels, uint featureLevelCount, uint sdkVersion, out IntPtr device,
        out uint featureLevel, out IntPtr immediateContext);

    [Fact]
    public void WindowsWarpFixtureExercisesNativeAbiWithoutCreatingGpuScore()
    {
        // WARP is explicitly test-only. It proves ABI/resource/readback behavior
        // against the installed D3D11 runtime, not physical GPU performance.
        IntPtr device = IntPtr.Zero, context = IntPtr.Zero;
        try
        {
            int hr = D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0, IntPtr.Zero, 0, 7,
                out device, out uint feature, out context);
            Assert.True(hr == 0 && device != IntPtr.Zero && context != IntPtr.Zero,
                $"D3D11 WARP fixture unavailable: 0x{hr:X8}");
            GpuBufferBenchmark.VerifyNativeAbiFixture(device, context, feature);
        }
        finally
        {
            if (context != IntPtr.Zero) Marshal.Release(context);
            if (device != IntPtr.Zero) Marshal.Release(device);
        }
    }

    [Fact]
    public void TemperatureMustBeUnambiguousAndExact()
    {
        Assert.Equal(45, GpuBufferBenchmark.ExactTemperature(Adapter, new[] { new GpuSensorReading("fixture gpu", 45, null) }));
        Assert.Null(GpuBufferBenchmark.ExactTemperature(Adapter, new[] { new GpuSensorReading("another GPU", 45, null) }));
        Assert.Equal(45, GpuBufferBenchmark.ExactTemperature(Adapter, new[] { new GpuSensorReading("Fixture GPU", 45, null), new GpuSensorReading("other", 40, null) }));
        Assert.Null(GpuBufferBenchmark.ExactTemperature(Adapter, new[] { new GpuSensorReading("Fixture GPU", 45, null), new GpuSensorReading(" fixture gpu ", 40, null) }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(85)]
    public void MissingOrCriticalTemperatureRefusesWork(int? reading)
    {
        int calls = 0;
        Assert.Throws<IOException>(() => GpuBufferBenchmark.Measure(Adapter, 0xb000, (_, _) => { calls++; return 0.01; }, () => reading, null, default));
        Assert.Equal(0, calls);
    }

    [Fact]
    public void ProtocolRequiresEveryBlockAndKnownFinalTemperature()
    {
        int calls = 0;
        var result = GpuBufferBenchmark.Measure(Adapter, 0xb000, (i, _) =>
        {
            Assert.Equal(calls, i); calls++; return 0.05;
        }, () => 50, null, default);
        Assert.Equal(GpuBufferBenchmark.Blocks, calls);
        Assert.Equal(80d, result.MiBps, 6);
        Assert.True(result.Valid);
        calls = 0;
        Assert.Throws<IOException>(() => GpuBufferBenchmark.Measure(Adapter, 0xb000,
            (_, _) => { calls++; return calls == 3 ? double.NaN : 0.05; }, () => 50, null, default));
        Assert.Equal(3, calls);
    }

    [Fact]
    public void SoftwareAndCancellationNeverStartTheWorkload()
    {
        int calls = 0;
        Assert.Throws<IOException>(() => GpuBufferBenchmark.Measure(Adapter with { Software = true }, 0xb000, (_, _) => { calls++; return 0.05; }, () => 50, null, default));
        Assert.Throws<OperationCanceledException>(() => GpuBufferBenchmark.Measure(Adapter, 0xb000, (_, _) => { calls++; return 0.05; }, () => 50, null, new CancellationToken(true)));
        Assert.Equal(0, calls);
    }

    [Fact]
    public void ExportOnlyComparesSameAdapterAndOmitsLuid()
    {
        var previous = new GpuBufferBenchmark.Result(T, Adapter, 0xb000, 1, 2, 50);
        var current = previous with { CapturedAtUtc = T.AddMinutes(1), Seconds = 0.5 };
        Assert.Equal(100d, GpuBufferBenchmark.Compare(previous, current));
        Assert.Null(GpuBufferBenchmark.Compare(previous with { Adapter = Adapter with { Luid = "different" } }, current));
        Assert.Null(GpuBufferBenchmark.Compare(current, previous));
        string dir = Directory.CreateTempSubdirectory("gw-gpu-report-").FullName;
        try
        {
            string path = Path.Combine(dir, "report.json");
            GpuBufferBenchmark.Export(path, current, previous, default);
            string text = File.ReadAllText(path);
            Assert.DoesNotContain("fixture-luid", text);
            Assert.Contains("not", text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("fullReadbackVerified", text);
            Assert.Throws<IOException>(() => GpuBufferBenchmark.Export(path, current, previous, default));
        }
        finally { Directory.Delete(dir, true); }
    }
}
