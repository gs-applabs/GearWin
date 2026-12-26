using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

internal sealed record DxgiAdapter(string Description, uint VendorId, uint DeviceId, uint SubSystemId,
    uint Revision, long DedicatedBytes, string Luid, bool Software);

// One row per Windows video controller. A null value means "not attributable to this exact
// adapter", never zero: readings of another card are not borrowed.
internal sealed record GpuLiveReading(bool Matched, int? UsagePercent, long? DedicatedUsedBytes,
    int? TemperatureCelsius, double? Volts);

internal sealed record GpuSensorReading(string HardwareName, int? TemperatureCelsius, double? Volts);

internal static class GpuAdapterService
{
    private const int MaxAdapters = 32;
    private const int MaxInstances = 8192;

    internal static string LuidKey(int high, uint low) => $"luid_0x{(uint)high:x8}_0x{low:x8}";

    internal static (uint Vendor, uint Device, uint SubSystem, uint Revision)? ParsePnpIds(string? pnpDeviceId)
    {
        var match = Regex.Match(pnpDeviceId ?? "",
            @"\APCI\\VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})&SUBSYS_([0-9A-F]{8})&REV_([0-9A-F]{2})(?:\\|&)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success) return null;
        uint Hex(int group) => Convert.ToUInt32(match.Groups[group].Value, 16);
        return (Hex(1), Hex(2), Hex(3), Hex(4));
    }

    // Windows counters are keyed by adapter LUID and the inventory by device instance. They are
    // joined only when the PCI identity is unique on both sides (two identical cards stay unmatched).
    internal static IReadOnlyList<DxgiAdapter?> Correlate(IReadOnlyList<string?> pnpDeviceIds,
        IReadOnlyList<DxgiAdapter> adapters)
    {
        var parsed = pnpDeviceIds.Select(ParsePnpIds).ToArray();
        // LUID is the key used by telemetry. Conflicting inventory records
        // must never associate the same counters with two physical devices.
        var physical = adapters.Where(a => !a.Software).ToArray();
        var ambiguousKeys = physical.GroupBy(a => a.Luid, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return parsed.Select(ids =>
        {
            if (ids == null || parsed.Count(other => other == ids) != 1) return null;
            var matches = physical.Where(a => (a.VendorId, a.DeviceId, a.SubSystemId, a.Revision) == ids.Value)
                .Take(2).ToArray();
            if (matches.Length != 1) return null;
            var match = matches[0];
            return !string.IsNullOrWhiteSpace(match.Luid) && !ambiguousKeys.Contains(match.Luid)
                ? match : null;
        }).ToArray();
    }

    internal static string? AdapterKey(string instance)
    {
        var match = Regex.Match(instance, @"(?:\A|_)(luid_0x[0-9a-f]{8}_0x[0-9a-f]{8})_phys_[0-9]+",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success ? match.Groups[1].Value.ToLowerInvariant() : null;
    }

    internal static IReadOnlyDictionary<string, int> UsageByAdapter(IEnumerable<(string Instance, float Value)> readings)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var group in readings.GroupBy(r => AdapterKey(r.Instance)))
            if (group.Key != null && GpuInfoService.AggregateEngineUsage(group) is int usage)
                result[group.Key] = usage;
        return result;
    }

    internal static IReadOnlyDictionary<string, long> MemoryByAdapter(IEnumerable<(string Instance, long Bytes)> readings)
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        var refused = new HashSet<string>(StringComparer.Ordinal);
        var seenInstances = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (instance, bytes) in readings)
        {
            var key = AdapterKey(instance);
            if (key == null) continue;
            long total = result.GetValueOrDefault(key);
            if (!seenInstances.Add(instance) || bytes < 0 || bytes > (1L << 40) - total)
            { refused.Add(key); continue; }
            result[key] = total + bytes;
        }
        foreach (var key in refused) result.Remove(key);
        return result;
    }

    internal static IReadOnlyList<GpuLiveReading> Compose(IReadOnlyList<(string Name, string? PnpDeviceId)> gpus,
        IReadOnlyList<DxgiAdapter> adapters, IReadOnlyDictionary<string, int> usage,
        IReadOnlyDictionary<string, long> memory, IReadOnlyList<GpuSensorReading> sensors)
    {
        var matched = Correlate(gpus.Select(g => g.PnpDeviceId).ToArray(), adapters);
        bool Same(string a, string b) => !string.IsNullOrWhiteSpace(a) &&
            !string.IsNullOrWhiteSpace(b) && a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);
        return gpus.Select((gpu, index) =>
        {
            var adapter = matched[index];
            var named = sensors.Where(s => Same(s.HardwareName, gpu.Name)).Take(2).ToArray();
            var sensor = named.Length == 1 && gpus.Count(g => Same(g.Name, gpu.Name)) == 1 ? named[0] : null;
            return new GpuLiveReading(adapter != null,
                adapter != null && usage.TryGetValue(adapter.Luid, out var percent) ? percent : null,
                adapter != null && memory.TryGetValue(adapter.Luid, out var used) ? used : null,
                sensor?.TemperatureCelsius, sensor?.Volts);
        }).ToArray();
    }

    internal static async Task<IReadOnlyList<GpuLiveReading>> ReadAsync(
        IReadOnlyList<(string Name, string? PnpDeviceId)> gpus, CancellationToken ct)
    {
        using var lease = await GearWinCore.EnterAsync(CoreWork.HardwareScan, ct: ct).ConfigureAwait(false);
        return await Task.Run(async () =>
        {
            var adapters = ReadAdapters();
            var first = ReadCategory("GPU Engine", "Utilization Percentage");
            await Task.Delay(1000, ct).ConfigureAwait(false);
            var second = ReadCategory("GPU Engine", "Utilization Percentage");
            var usage = UsageByAdapter(second.Where(pair => first.ContainsKey(pair.Key))
                .Select(pair => (pair.Key, GpuInfoService.Percent(first[pair.Key], pair.Value))));
            var memory = MemoryByAdapter(ReadCategory("GPU Adapter Memory", "Dedicated Usage")
                .Select(pair => (pair.Key, pair.Value.RawValue)));
            ct.ThrowIfCancellationRequested();
            return Compose(gpus, adapters, usage, memory, SensorService.ReadGpuSensors());
        }, ct).ConfigureAwait(false);
    }

    // One bulk read per category; no counter handle is kept per process.
    internal static Dictionary<string, CounterSample> ReadCategory(string category, string counter)
    {
        var result = new Dictionary<string, CounterSample>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var data = new PerformanceCounterCategory(category).ReadCategory()[counter];
            if (data == null || data.Count > MaxInstances) return result;
            foreach (InstanceData instance in data.Values) result[instance.InstanceName] = instance.Sample;
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Trace.TraceWarning("GPU counters: " + ex.Message);
        }
        return result;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDesc1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    [DllImport("dxgi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CreateDXGIFactory1(in Guid riid, out IntPtr factory);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdapters1Delegate(IntPtr factory, uint index, out IntPtr adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDesc1Delegate(IntPtr adapter, out AdapterDesc1 desc);

    private static T Method<T>(IntPtr instance, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));

    internal static IReadOnlyList<DxgiAdapter> ReadAdapters() =>
        VisitAdapters((entries, _) => entries.Select(e => e.Info).ToArray());

    // Only a complete inventory can authorize a benchmark. A sensor name
    // must identify exactly one physical adapter, including excluded remote
    // adapters; identical names are not guessed or resolved by list order.
    internal static IReadOnlyList<DxgiAdapter> BenchmarkCandidates(
        IReadOnlyList<(DxgiAdapter Info, uint Flags)> entries, bool complete)
    {
        if (!complete) return Array.Empty<DxgiAdapter>();
        var physical = entries.Where(e => !e.Info.Software).ToArray();
        if (physical.Any(e => string.IsNullOrWhiteSpace(e.Info.Luid) || string.IsNullOrWhiteSpace(e.Info.Description)) ||
            physical.Select(e => e.Info.Luid).Distinct(StringComparer.OrdinalIgnoreCase).Count() != physical.Length)
            return Array.Empty<DxgiAdapter>();
        return physical.Where(e => e.Flags == 0 &&
            physical.Count(other => string.Equals(other.Info.Description.Trim(), e.Info.Description.Trim(),
                StringComparison.OrdinalIgnoreCase)) == 1).Select(e => e.Info).ToArray();
    }

    internal static IReadOnlyList<DxgiAdapter> ReadBenchmarkAdapters() =>
        VisitAdapters((entries, complete) => BenchmarkCandidates(
            entries.Select(e => (e.Info, e.Flags)).ToArray(), complete));

    // The chosen exact record is revalidated against a fresh enumeration;
    // COM pointers never escape the enumerator or enter the UI.
    internal static T WithBenchmarkAdapter<T>(DxgiAdapter selected, Func<DxgiAdapter, IntPtr, T> action) =>
        VisitAdapters((entries, complete) =>
        {
            if (!BenchmarkCandidates(entries.Select(e => (e.Info, e.Flags)).ToArray(), complete).Contains(selected))
                throw new System.IO.IOException(LanguageService.T("GpuBench_AdapterRequired"));
            var entry = entries.Single(e => e.Info == selected && e.Flags == 0);
            return action(entry.Info, entry.Pointer);
        });

    private sealed record AdapterReference(DxgiAdapter Info, IntPtr Pointer, uint Flags);

    private static T VisitAdapters<T>(Func<IReadOnlyList<AdapterReference>, bool, T> action)
    {
        var entries = new List<AdapterReference>();
        // IID_IDXGIFactory1. EnumAdapters1 = 12, GetDesc1 = 10.
        if (CreateDXGIFactory1(new Guid("770aae78-f26f-4dba-a829-253c83d1b387"), out var factory) < 0 || factory == IntPtr.Zero)
        {
            if (factory != IntPtr.Zero) Marshal.Release(factory);
            return action(entries, false);
        }
        bool complete = true, ended = false;
        try
        {
            var enumerate = Method<EnumAdapters1Delegate>(factory, 12);
            for (uint index = 0; index < MaxAdapters; index++)
            {
                int hr = enumerate(factory, index, out var adapter);
                if (hr == unchecked((int)0x887A0002)) { ended = true; break; } // DXGI_ERROR_NOT_FOUND
                if (hr < 0 || adapter == IntPtr.Zero) { complete = false; break; }
                bool retained = false;
                try
                {
                    if (Method<GetDesc1Delegate>(adapter, 10)(adapter, out var desc) < 0) { complete = false; continue; }
                    entries.Add(new(new(desc.Description, desc.VendorId, desc.DeviceId, desc.SubSysId, desc.Revision,
                        (long)desc.DedicatedVideoMemory, LuidKey(desc.LuidHigh, desc.LuidLow), (desc.Flags & 2) != 0), adapter, desc.Flags));
                    retained = true;
                }
                finally { if (!retained) Marshal.Release(adapter); }
            }
            return action(entries, complete && ended);
        }
        finally
        {
            foreach (var entry in entries) Marshal.Release(entry.Pointer);
            Marshal.Release(factory);
        }
    }
}
