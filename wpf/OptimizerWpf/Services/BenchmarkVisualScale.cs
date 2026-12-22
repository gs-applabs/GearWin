using System;
using System.Linq;

namespace OptimizerWpf.Services;

// Presentation-only normalization; absolute observations remain authoritative.
internal static class BenchmarkVisualScale
{
    internal static double[]? Normalize(double[] values)
    {
        if (values.Length < 2 || values.Any(value => !double.IsFinite(value) || value < 0))
            return null;
        double max = values.Max();
        return max > 0 ? values.Select(value => value / max).ToArray() : null;
    }
}
