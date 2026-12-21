using OptimizerWpf.Views;
namespace OptimizerWpf.Tests;
public class BloatwareLayoutTests
{
    [Theory]
    [InlineData(480, 1)]
    [InlineData(720, 2)]
    [InlineData(1050, 2)]
    [InlineData(1080, 3)]
    [InlineData(1400, 3)]
    public void CardsFollowAvailableWidth(double width, int expected)
    {
        Assert.Equal(expected, BloatwareTileWidthConverter.Columns(width));
        Assert.True((BloatwareTileWidthConverter.TileWidth(width) + 6) * expected <= width);
    }
}
