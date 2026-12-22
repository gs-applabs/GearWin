using System;
using System.Collections.Generic;
using System.Linq;

namespace OptimizerWpf.Services;

// Pure binary-partition treemap over the existing bounded displayed rows.
// The sum of areas is the viewport area, without minimum-size inflation.
internal static class DiskTreemapLayout
{
    internal sealed record Tile(int Index, double X, double Y, double Width, double Height);

    internal static IReadOnlyList<Tile> Build(IReadOnlyList<long> bytes, double width, double height)
    {
        if (bytes.Count > 100 || !double.IsFinite(width) || !double.IsFinite(height) ||
            width <= 0 || height <= 0) return Array.Empty<Tile>();
        var entries = bytes.Select((value, index) => (Value: value, Index: index))
            .Where(item => item.Value > 0).OrderByDescending(item => item.Value).ThenBy(item => item.Index).ToArray();
        if (entries.Length == 0) return Array.Empty<Tile>();
        var tiles = new List<Tile>(entries.Length);

        void Split(int first, int end, double x, double y, double w, double h)
        {
            if (end - first == 1) { tiles.Add(new(entries[first].Index, x, y, w, h)); return; }
            double total = 0;
            for (int i = first; i < end; i++) total += entries[i].Value;
            double sum = entries[first].Value;
            int cut = first + 1;
            // Partition near half the area and cut along the longer axis.
            while (cut < end - 1 && Math.Abs(total / 2 - (sum + entries[cut].Value)) < Math.Abs(total / 2 - sum))
                sum += entries[cut++].Value;
            double fraction = Math.Clamp(sum / total, 0, 1);
            if (w >= h)
            {
                double left = w * fraction;
                Split(first, cut, x, y, left, h);
                Split(cut, end, x + left, y, Math.Max(0, w - left), h);
            }
            else
            {
                double top = h * fraction;
                Split(first, cut, x, y, w, top);
                Split(cut, end, x, y + top, w, Math.Max(0, h - top));
            }
        }

        Split(0, entries.Length, 0, 0, width, height);
        return tiles.AsReadOnly();
    }
}
