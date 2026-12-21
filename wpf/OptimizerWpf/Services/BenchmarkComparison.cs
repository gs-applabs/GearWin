using System;

namespace OptimizerWpf.Services;

// Comparison of completed observations of the existing fixed 256 MiB workload.
// The same volume GUID is necessary, not proof of identical cache/load state.
internal static class BenchmarkComparison
{
    internal sealed record Delta(double WritePercent, double ReadPercent);

    internal static bool IsComparable(BenchmarkResult result) =>
        result.Error == null && !string.IsNullOrEmpty(result.VolumeIdentity) &&
        result.CapturedAtUtc != default &&
        double.IsFinite(result.WriteMbps) && result.WriteMbps > 0 &&
        double.IsFinite(result.ReadMbps) && result.ReadMbps > 0;

    internal static Delta? Compare(BenchmarkResult? previous, BenchmarkResult current)
    {
        if (previous == null || !IsComparable(previous) || !IsComparable(current) ||
            !string.Equals(previous.VolumeIdentity, current.VolumeIdentity, StringComparison.OrdinalIgnoreCase) ||
            previous.CapturedAtUtc >= current.CapturedAtUtc) return null;
        double write = (current.WriteMbps / previous.WriteMbps - 1) * 100;
        double read = (current.ReadMbps / previous.ReadMbps - 1) * 100;
        return double.IsFinite(write) && double.IsFinite(read) ? new(write, read) : null;
    }
}
