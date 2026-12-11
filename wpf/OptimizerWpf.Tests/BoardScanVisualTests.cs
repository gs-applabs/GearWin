using OptimizerWpf.Views;

namespace OptimizerWpf.Tests;

public class BoardScanVisualTests
{
    [Theory]
    [InlineData("HealthCheck_StageNetwork", 1)]
    [InlineData("HealthCheck_StageSpace", 2)]
    [InlineData("HealthCheck_StageTraces", 0)]
    [InlineData("HealthCheck_StageRestore", 0)]
    [InlineData("HealthCheck_StageApps", 0)]
    [InlineData("Unknown", 0)]
    public void OnlyRelatedRealStagesHaveARegion(string key, int expected)
        => Assert.Equal((BoardScanRegion)expected, BoardScanVisual.RegionForStage(key));

    [Fact]
    public void SharedThermalReadLightsOnlyItsThreeRelatedRegions()
    {
        Assert.Equal(BoardScanRegion.Cpu | BoardScanRegion.Gpu | BoardScanRegion.Memory,
            BoardScanVisual.ThermalSnapshotRegions);
        Assert.Equal(BoardScanRegion.None, BoardScanVisual.ThermalSnapshotRegions &
            (BoardScanRegion.Network | BoardScanRegion.Storage));
    }
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    public void PhotorealAuraMaskFitsOriginalArtwork(int region)
    {
        var bounds = BoardScanVisual.PhotoRegionBounds((BoardScanRegion)region);
        Assert.False(bounds.IsEmpty);
        Assert.True(bounds.Left >= 0 && bounds.Top >= 0);
        Assert.True(bounds.Right <= 1536 && bounds.Bottom <= 1024);
    }
}
