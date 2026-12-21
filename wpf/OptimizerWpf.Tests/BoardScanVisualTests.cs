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

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    public void DetailCropContainsActivePolygonAndStaysInsideApprovedArt(int region)
    {
        var bounds = BoardScanVisual.PhotoRegionBounds((BoardScanRegion)region);
        var crop = BoardScanVisual.PhotoFocusBounds((BoardScanRegion)region);
        Assert.True(crop.Contains(bounds));
        Assert.True(new System.Windows.Rect(0, 0, 1536, 1024).Contains(crop));
    }

    [Fact]
    public void DetailCropDoesNotInventIndividualThermalProgress()
    {
        Assert.True(BoardScanVisual.PhotoFocusBounds(BoardScanRegion.None).IsEmpty);
        Assert.True(BoardScanVisual.PhotoFocusBounds(BoardScanVisual.ThermalSnapshotRegions).IsEmpty);
    }

    [Fact]
    public void ScanChecklistDistinguishesRunningIncompleteAndFailedFromCompleted()
    {
        var row = new ScanChecklistRow("test", "description");
        Assert.False(row.IsActive);
        Assert.Equal(System.Windows.Visibility.Collapsed, row.DoneVisibility);
        row.MarkRunning();
        Assert.True(row.IsActive);
        Assert.Empty(row.Detail);
        row.MarkFinished("unavailable", false);
        Assert.False(row.IsActive);
        Assert.Equal("!", row.Symbol);
        Assert.Equal(System.Windows.Visibility.Collapsed, row.DoneVisibility);
        row.MarkFailed("error");
        Assert.Equal("×", row.Symbol);
        Assert.Equal(System.Windows.Visibility.Collapsed, row.DoneVisibility);
        row.MarkRunning();
        Assert.Empty(row.Detail);
        row.MarkFinished("observed", true);
        Assert.Equal("observed", row.Detail);
        Assert.Equal(System.Windows.Visibility.Visible, row.DoneVisibility);
        Assert.False(row.IsActive);
    }

    [Fact]
    public void EmbeddedMotherboardMatchesApprovedBytesAndDecodesWithAlpha()
    {
        using var stream = typeof(BoardScanVisual).Assembly.GetManifestResourceStream("GearWin.HealthCheck.Motherboard");
        Assert.NotNull(stream);
        Assert.Equal(894756L, stream!.Length);
        Assert.Equal("E69CD6D54EFD04A96D096564469A2931E8A8DC8A7AFD55209DC1D17857004421",
            System.Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)));
        stream.Position = 0;
        var decoder = new System.Windows.Media.Imaging.PngBitmapDecoder(stream,
            System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
            System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        var frame = Assert.Single(decoder.Frames);
        Assert.Equal(960, frame.PixelWidth);
        Assert.Equal(640, frame.PixelHeight);
        Assert.Equal(32, frame.Format.BitsPerPixel);
        var pixels = new byte[960 * 640 * 4];
        var converted = new System.Windows.Media.Imaging.FormatConvertedBitmap(frame,
            System.Windows.Media.PixelFormats.Bgra32, null, 0);
        converted.CopyPixels(pixels, 960 * 4, 0);
        Assert.Contains((byte)0, System.Linq.Enumerable.Where(pixels, (value, index) => index % 4 == 3));
        Assert.Contains((byte)255, System.Linq.Enumerable.Where(pixels, (value, index) => index % 4 == 3));
    }
}
