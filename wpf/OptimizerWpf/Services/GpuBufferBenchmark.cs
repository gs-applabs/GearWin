using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

// A real, finite D3D11 default-buffer -> CPU-readable staging workload.
// This is end-to-end logical copy/readback throughput, NOT shader speed,
// VRAM bandwidth, a graphics score or game FPS. No software device fallback.
internal static class GpuBufferBenchmark
{
    internal const int BlockBytes = 4 * 1024 * 1024;
    internal const int Blocks = 8;
    internal const int ThermalLimit = AlertService.DefaultTempThresholdC;
    internal const string Protocol = "d3d11-default-to-staging-readback-4MiB-x8-v1";
    internal sealed record Result(DateTimeOffset CapturedAtUtc, DxgiAdapter Adapter, uint FeatureLevel,
        double Seconds, int ThermalChecks, int HighestC)
    {
        public double MiBps => Blocks * (BlockBytes / 1048576d) / Seconds;
        internal bool Valid => CapturedAtUtc != default && !Adapter.Software &&
            !string.IsNullOrWhiteSpace(Adapter.Description) && !string.IsNullOrWhiteSpace(Adapter.Luid) &&
            FeatureLevel >= 0xa000 && double.IsFinite(Seconds) && Seconds > 0 && Seconds <= 30 &&
            double.IsFinite(MiBps) && ThermalChecks >= 2 && SensorService.IsValidTemperature(HighestC) && HighestC < ThermalLimit;
    }

    internal static int? ExactTemperature(DxgiAdapter adapter, IReadOnlyList<GpuSensorReading> readings)
    {
        // The native inventory independently requires a unique physical
        // adapter name. The sensor snapshot must also contain exactly one
        // matching name; unrelated GPU sensors are never borrowed.
        if (adapter.Software || string.IsNullOrWhiteSpace(adapter.Description)) return null;
        var matches = readings.Where(r => string.Equals(r.HardwareName.Trim(), adapter.Description.Trim(),
            StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0].TemperatureCelsius : null;
    }

    internal static Task<Result> RunAsync(DxgiAdapter selected, IProgress<int>? progress, CancellationToken ct) =>
        GearWinCore.RunAsync(CoreWork.Benchmark, () => Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var demand = SensorService.Subscribe();
            if (demand == null) throw new IOException(LanguageService.T("GpuBench_SensorRequired"));
            var result = GpuAdapterService.WithBenchmarkAdapter(selected, (adapter, pointer) =>
            {
                int? Sensor()
                {
                    ct.ThrowIfCancellationRequested();
                    // Revalidate eligibility at every actual thermal sample.
                    // This is a finite workload, not an idle polling service.
                    if (!GpuAdapterService.ReadBenchmarkAdapters().Contains(adapter)) return null;
                    return ExactTemperature(adapter, SensorService.ReadGpuSensors());
                }
                var initial = new BenchmarkThermalGuard(Sensor, limit: ThermalLimit, requireKnown: true,
                    stopKey: "GpuBench_ThermalStop", requiredKey: "GpuBench_SensorRequired");
                initial.Check(ct, force: true);
                using var native = new NativeReadback(pointer);
                return Measure(adapter, native.FeatureLevel, native.Read, Sensor, progress, ct);
            });
            ct.ThrowIfCancellationRequested();
            var stillMatches = GpuAdapterService.WithBenchmarkAdapter(selected, (adapter, _) => adapter == result.Adapter);
            if (!stillMatches) throw new IOException(LanguageService.T("Adv_OpNotConfirmed"));
            return result;
        }, ct), ct: ct);

    // Independent protocol fixture boundary. NativeReadback returns only
    // measured and fully verified blocks; no successful partial result.
    internal static Result Measure(DxgiAdapter adapter, uint featureLevel, Func<int, CancellationToken, double> read,
        Func<int?> sensor, IProgress<int>? progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (adapter.Software || featureLevel < 0xa000 || string.IsNullOrWhiteSpace(adapter.Description))
            throw new IOException(LanguageService.T("GpuBench_AdapterRequired"));
        var wall = Stopwatch.StartNew();
        var thermal = new BenchmarkThermalGuard(sensor, limit: ThermalLimit, requireKnown: true,
            stopKey: "GpuBench_ThermalStop", requiredKey: "GpuBench_SensorRequired");
        thermal.Check(ct, force: true);
        double total = 0;
        for (int i = 0; i < Blocks; i++)
        {
            thermal.Check(ct);
            if (wall.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException();
            double elapsed = read(i, ct);
            if (!double.IsFinite(elapsed) || elapsed <= 0 || elapsed > 3) throw new IOException(LanguageService.T("Adv_OpNotConfirmed"));
            total += elapsed;
            ct.ThrowIfCancellationRequested();
            progress?.Report(i + 1);
        }
        thermal.Check(ct, force: true);
        if (wall.Elapsed > TimeSpan.FromSeconds(30)) throw new TimeoutException();
        var result = new Result(DateTimeOffset.UtcNow, adapter, featureLevel, total,
            thermal.Observation.Checks, thermal.Observation.HighestC!.Value);
        if (!result.Valid) throw new IOException(LanguageService.T("Adv_OpNotConfirmed"));
        return result;
    }

    internal static double? Compare(Result? prior, Result current)
    {
        if (prior == null || !prior.Valid || !current.Valid || prior.Adapter != current.Adapter ||
            prior.FeatureLevel != current.FeatureLevel || prior.CapturedAtUtc >= current.CapturedAtUtc) return null;
        double delta = (current.MiBps / prior.MiBps - 1) * 100;
        return double.IsFinite(delta) ? delta : null;
    }

    internal static void Export(string path, Result current, Result? previous, CancellationToken ct)
    {
        if (!current.Valid) throw new InvalidDataException("Invalid GPU buffer readback observation.");
        double? change = Compare(previous, current);
        static object Map(Result r) => new
        {
            r.CapturedAtUtc, adapter = r.Adapter.Description, r.Adapter.VendorId, r.Adapter.DeviceId,
            r.Adapter.SubSystemId, r.Adapter.Revision, r.FeatureLevel, r.Seconds, r.MiBps, r.ThermalChecks, r.HighestC
        };
        LocalJsonReport.Save(path, new
        {
            schema = 1, exportedAtUtc = DateTimeOffset.UtcNow, protocol = Protocol, blockBytes = BlockBytes, blocks = Blocks,
            thermalLimitC = ThermalLimit, fullReadbackVerified = true,
            caveat = "D3D11 default buffer copy to CPU-readable staging, flush, wait, map and managed readback wall time; includes driver/CPU overhead and possible shared-memory architecture. Not raw VRAM bandwidth, GPU compute/rendering throughput or game FPS. Thermal checks at block boundaries; explicit hardware selection, unique adapter and sensor name, no software fallback. Comparison only within this view on matching reported adapter and feature level.",
            current = Map(current), previous = change.HasValue ? Map(previous!) : null, changePercent = change
        }, ct);
    }

    // Test assembly supplies its own isolated D3D11 software device. This
    // exercises the native ABI and both contrasting readbacks, never returns
    // a benchmark result and is not reachable by the user-facing run path.
    internal static void VerifyNativeAbiFixture(IntPtr device, IntPtr context, uint featureLevel)
    {
        using var native = new NativeReadback(device, context, featureLevel);
        for (int i = 0; i < 2; i++)
            if (!double.IsFinite(native.Read(i, CancellationToken.None)))
                throw new InvalidDataException("D3D11 fixture readback timing invalid.");
    }

    // ABI from Windows SDK d3d11.h. All COM references and pinned memory
    // are owned by this object or a single CreateBuffer call.
    private sealed class NativeReadback : IDisposable
    {
        private IntPtr _device, _context, _first, _second, _staging;
        private readonly byte[] _a = new byte[BlockBytes], _b = new byte[BlockBytes], _readback = new byte[BlockBytes];
        internal uint FeatureLevel { get; }

        [StructLayout(LayoutKind.Sequential)]
        private struct BufferDesc
        {
            public uint ByteWidth, Usage, BindFlags, CPUAccessFlags, MiscFlags, StructureByteStride;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct SubresourceData { public IntPtr Data; public uint Pitch, SlicePitch; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Mapped { public IntPtr Data; public uint RowPitch, DepthPitch; }

        [DllImport("d3d11.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int D3D11CreateDevice(IntPtr adapter, uint driverType, IntPtr software, uint flags,
            IntPtr featureLevels, uint featureLevelCount, uint sdkVersion, out IntPtr device,
            out uint featureLevel, out IntPtr immediateContext);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateBufferDelegate(IntPtr device, in BufferDesc desc, IntPtr data, out IntPtr buffer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void CopyResourceDelegate(IntPtr context, IntPtr destination, IntPtr source);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int MapDelegate(IntPtr context, IntPtr resource, uint subresource, uint mapType, uint flags, out Mapped mapped);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void UnmapDelegate(IntPtr context, IntPtr resource, uint subresource);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void FlushDelegate(IntPtr context);
        private static T Method<T>(IntPtr instance, int slot) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));

        internal NativeReadback(IntPtr adapter)
        {
            try
            {
                if (adapter == IntPtr.Zero) throw new ArgumentException("Missing hardware adapter.");
                // UNKNOWN driver type is required for an explicit adapter.
                int hr = D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, 7,
                    out _device, out uint feature, out _context);
                Check(hr);
                FeatureLevel = feature;
                InitializeBuffers();
            }
            catch { Dispose(); throw; }
        }

        // Borrow valid fixture-owned references; acquire our own references
        // before any allocation. The production constructor is hardware-only.
        internal NativeReadback(IntPtr device, IntPtr context, uint feature)
        {
            FeatureLevel = feature;
            try
            {
                if (device == IntPtr.Zero || context == IntPtr.Zero || feature < 0xa000)
                    throw new ArgumentException("Invalid D3D11 fixture device.");
                Marshal.AddRef(device); _device = device;
                Marshal.AddRef(context); _context = context;
                InitializeBuffers();
            }
            catch { Dispose(); throw; }
        }

        private void InitializeBuffers()
        {
            if (_device == IntPtr.Zero || _context == IntPtr.Zero || FeatureLevel < 0xa000)
                throw new IOException(LanguageService.T("GpuBench_AdapterRequired"));
            // Fixed nonzero contrasting patterns. Source is default usage;
            // staging is read-only CPU access, no pipeline binding.
            for (int i = 0; i < BlockBytes; i++)
            { _a[i] = unchecked((byte)(i * 73 + (i >> 8))); _b[i] = unchecked((byte)~_a[i]); }
            Create(ref _first, _a);
            Create(ref _second, _b);
            Create(ref _staging, null);
        }

        private void Create(ref IntPtr buffer, byte[]? data)
        {
            var desc = new BufferDesc { ByteWidth = BlockBytes, Usage = data == null ? 3u : 0u,
                BindFlags = data == null ? 0u : 1u, CPUAccessFlags = data == null ? 0x20000u : 0u };
            var pin = default(GCHandle);
            IntPtr initial = IntPtr.Zero;
            try
            {
                if (data != null)
                {
                    pin = GCHandle.Alloc(data, GCHandleType.Pinned);
                    initial = Marshal.AllocHGlobal(Marshal.SizeOf<SubresourceData>());
                    Marshal.StructureToPtr(new SubresourceData { Data = pin.AddrOfPinnedObject() }, initial, false);
                }
                Check(Method<CreateBufferDelegate>(_device, 3)(_device, in desc, initial, out buffer));
                if (buffer == IntPtr.Zero) throw new IOException(LanguageService.T("Adv_OpNotConfirmed"));
            }
            finally
            {
                if (initial != IntPtr.Zero) Marshal.FreeHGlobal(initial);
                if (pin.IsAllocated) pin.Free();
            }
        }

        internal double Read(int block, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var source = block % 2 == 0 ? _first : _second;
            var expected = block % 2 == 0 ? _a : _b;
            var copy = Method<CopyResourceDelegate>(_context, 47);
            var flush = Method<FlushDelegate>(_context, 111);
            var map = Method<MapDelegate>(_context, 14);
            var unmap = Method<UnmapDelegate>(_context, 15);
            var clock = Stopwatch.StartNew();
            copy(_context, _staging, source);
            flush(_context);
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (clock.Elapsed > TimeSpan.FromSeconds(2)) throw new TimeoutException();
                int hr = map(_context, _staging, 0, 1, 0x100000, out var mapped);
                if (hr == unchecked((int)0x887A000A)) // DXGI_ERROR_WAS_STILL_DRAWING
                { Thread.Sleep(1); continue; }
                Check(hr);
                if (hr != 0) throw new IOException(LanguageService.T("Adv_OpNotConfirmed"));
                try
                {
                    if (mapped.Data == IntPtr.Zero) throw new IOException(LanguageService.T("Adv_OpNotConfirmed"));
                    Marshal.Copy(mapped.Data, _readback, 0, BlockBytes);
                }
                finally { unmap(_context, _staging, 0); }
                clock.Stop();
                break;
            }
            ct.ThrowIfCancellationRequested();
            if (!_readback.AsSpan().SequenceEqual(expected)) throw new IOException(LanguageService.T("Adv_OpNotConfirmed"));
            return clock.Elapsed.TotalSeconds;
        }

        private static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
        private static void Release(ref IntPtr pointer)
        {
            if (pointer == IntPtr.Zero) return;
            var value = pointer;
            pointer = IntPtr.Zero;
            Marshal.Release(value);
        }

        public void Dispose()
        {
            Release(ref _staging); Release(ref _second); Release(ref _first);
            Release(ref _context); Release(ref _device);
        }
    }
}
