using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ModVersionPolicyTests
{
    [Theory]
    [InlineData("1.2.3", "1.3.0", "UpdateAvailable")]
    [InlineData("1.9.9", "2.0.0", "UpdateAvailable")]
    [InlineData("1.0.0-alpha.2", "1.0.0-alpha.10", "UpdateAvailable")]
    [InlineData("1.0.0-rc.1", "1.0.0", "UpdateAvailable")]
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1", "UpdateAvailable")]
    [InlineData("1.0.0-2", "1.0.0-beta", "UpdateAvailable")]
    [InlineData("2.0.0", "1.9.9", "OlderCandidate")]
    [InlineData("1.0.0", "1.0.0+build.2", "Same")]
    [InlineData("1.0.0", "1.0", "Unknown")]
    [InlineData("1.0.0", "01.0.0", "Unknown")]
    [InlineData("1.0.0", "1.0.0-01", "Unknown")]
    [InlineData("1.0.0", "1.0.0+", "Unknown")]
    [InlineData("1.0.0", "v2.0.0", "Unknown")]
    [InlineData("1.0.0", "18446744073709551616.0.0", "Unknown")]
    public void ComparesOnlyRecognizedSemanticVersions(string current, string candidate, string expected)
        => Assert.Equal(expected, ModVersionPolicy.Assess("package", current, "package", candidate).ToString());

    [Theory]
    [InlineData("other")]
    [InlineData("Package")]
    [InlineData("")]
    public void NeverComparesDifferentPackageIdentity(string candidateId)
        => Assert.Equal(ModVersionPolicy.Relation.Unknown, ModVersionPolicy.Assess("package", "1.0.0", candidateId, "2.0.0"));
}
