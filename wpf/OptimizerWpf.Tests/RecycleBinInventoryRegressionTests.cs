using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class RecycleBinInventoryRegressionTests
{
    [Theory]
    [InlineData(0L, 0L)]
    [InlineData(0L, 1L)]
    [InlineData(1024L, 2L)]
    public void ValidInventoryPreservesBytesAndCount(long bytes, long count)
    {
        Assert.Equal((bytes, count), QuickCleanService.ValidateRecycleBinQuery(0, bytes, count));
    }

    [Theory]
    [InlineData(-1, 0L, 0L)]
    [InlineData(1, 0L, 0L)]
    [InlineData(0, -1L, 0L)]
    [InlineData(0, 0L, -1L)]
    public void InvalidInventoryIsNotReportedAsEmpty(int result, long bytes, long count)
    {
        Assert.Throws<IOException>(() => QuickCleanService.ValidateRecycleBinQuery(result, bytes, count));
    }

    [Fact]
    public async Task EmptySelectionDoesNotRequireCoreAdmission()
    {
        Assert.Equal(0L, await QuickCleanService.CleanAsync(System.Array.Empty<string>()));
    }
}
