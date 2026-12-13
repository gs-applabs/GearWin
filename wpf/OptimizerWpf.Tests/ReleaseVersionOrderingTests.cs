using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ReleaseVersionOrderingTests
{
    [Theory]
    [InlineData("7.3.0-dev.99999999999999999999", "7.3.0-dev.100000000000000000000")]
    [InlineData("7.3.0-dev.99999999999999999999", "7.3.0-dev.alpha")]
    [InlineData("7.3.0-dev.1", "7.3.0")]
    [InlineData("7.3.0", "7.5.0-dev.1")]
    [InlineData("7.5.0-dev.1", "7.5.0")]
    [InlineData("7.1.0", "7.1.0.2")]
    public void OrdersNumericalIdentifiersWithoutIntegerOverflow(string older, string newer) =>
        Assert.True(ReleaseVersion.IsNewer(newer, older));

    [Theory]
    [InlineData("7.3.0-dev.01", "7.3.0-dev.1")]
    [InlineData("7.3.0-dev.000", "7.3.0-dev.0")]
    [InlineData("7.3.0", "7.3.0.0")]
    [InlineData("7.3.0+build1", "7.3.0+build2")]
    public void EqualVersionsHaveIdenticalHashCodes(string first, string second)
    {
        var a = ReleaseVersion.ParseOrNull(first)!;
        var b = ReleaseVersion.ParseOrNull(second)!;
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }
}
