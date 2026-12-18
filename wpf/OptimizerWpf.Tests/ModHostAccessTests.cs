using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ModHostAccessTests
{
    [Fact]
    public void OnlyFixedCompanionIsResolved()
    {
        const string root = @"C:\Program Files\GearWin";
        var expected = Path.Combine(root, "ModHost", "GearWin.ModHost.exe");
        string? probed = null;
        Assert.Equal(expected, ModHostAccess.Candidate(root, path =>
        {
            probed = path;
            return true;
        }));
        Assert.Equal(expected, probed);
        Assert.Null(ModHostAccess.Candidate(root, _ => false));
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative")]
    [InlineData(@"C:\")]
    public void InvalidApplicationRootsNeverProbe(string root)
    {
        Assert.Null(ModHostAccess.Candidate(root, _ => throw new System.InvalidOperationException("Unexpected probe")));
    }
}
