using System;
using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class DiskTreemapLayoutTests
{
    [Theory]
    [InlineData(800d, 132d)]
    [InlineData(280d, 132d)]
    [InlineData(132d, 800d)]
    public void TilesKeepAreaProportionalAndNeverOverlap(double width, double height)
    {
        long[] bytes = { 50, 20, 15, 10, 5, 0 };
        var tiles = DiskTreemapLayout.Build(bytes, width, height);
        Assert.Equal(5, tiles.Count);
        Assert.Equal(width * height, tiles.Sum(t => t.Width * t.Height), 7);
        foreach (var tile in tiles)
        {
            Assert.True(tile.X >= 0 && tile.Y >= 0);
            Assert.True(tile.X + tile.Width <= width + 1e-8 && tile.Y + tile.Height <= height + 1e-8);
            Assert.Equal(bytes[tile.Index] / 100d, tile.Width * tile.Height / (width * height), 10);
        }
        for (int i = 0; i < tiles.Count; i++)
            for (int k = i + 1; k < tiles.Count; k++)
            {
                var a = tiles[i]; var b = tiles[k];
                double overlapX = Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X);
                double overlapY = Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y);
                Assert.True(overlapX <= 1e-8 || overlapY <= 1e-8);
            }
    }

    [Fact]
    public void EmptyAndUnboundedInputsDoNotInventTiles()
    {
        Assert.Empty(DiskTreemapLayout.Build(new long[] { 0, -1 }, 400, 132));
        Assert.Empty(DiskTreemapLayout.Build(new long[] { 1 }, double.NaN, 132));
        Assert.Empty(DiskTreemapLayout.Build(new long[101], 400, 132));
        var one = Assert.Single(DiskTreemapLayout.Build(new long[] { 0, 5 }, 400, 132));
        Assert.Equal(1, one.Index);
        Assert.Equal(400, one.Width);
        Assert.Equal(132, one.Height);
    }

    [Fact]
    public void BalancedEntriesUseBothAxesAndKeepStableRowIdentity()
    {
        var tiles = DiskTreemapLayout.Build(new long[] { 1, 1, 1, 1 }, 200, 200);
        Assert.Equal(new[] { 0, 1, 2, 3 }, tiles.Select(t => t.Index));
        Assert.Equal(2, tiles.Select(t => t.X).Distinct().Count());
        Assert.Equal(2, tiles.Select(t => t.Y).Distinct().Count());
    }
}
