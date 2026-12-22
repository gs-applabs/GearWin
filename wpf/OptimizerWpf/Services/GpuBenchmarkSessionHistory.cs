using System.Collections.Generic;
using System.Linq;

namespace OptimizerWpf.Services;

// One completed result per exact adapter in this view only. No raw adapter
// identity is written to disk. A successful fresh inventory prunes missing cards.
internal sealed class GpuBenchmarkSessionHistory
{
    internal const int Limit = 32;
    private readonly Dictionary<DxgiAdapter, GpuBufferBenchmark.Result> _rows = new();

    internal void Retain(IReadOnlyList<DxgiAdapter> adapters)
    {
        foreach (var key in _rows.Keys.Where(k => !adapters.Contains(k)).ToArray())
            _rows.Remove(key);
    }

    internal GpuBufferBenchmark.Result? Record(GpuBufferBenchmark.Result result)
    {
        if (!result.Valid) return null;
        _rows.TryGetValue(result.Adapter, out var previous);
        if (previous != null && previous.CapturedAtUtc >= result.CapturedAtUtc) return null;
        if (_rows.Count >= Limit && previous == null)
            _rows.Remove(_rows.OrderBy(p => p.Value.CapturedAtUtc).First().Key);
        _rows[result.Adapter] = result;
        return GpuBufferBenchmark.Compare(previous, result).HasValue ? previous : null;
    }
}
