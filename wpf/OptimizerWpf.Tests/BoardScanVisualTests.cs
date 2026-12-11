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
}
