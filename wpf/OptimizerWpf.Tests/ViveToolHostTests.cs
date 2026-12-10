using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// Το ViVeTool τρέχει elevated και κατεβαίνει από URL που επιστρέφει το GitHub API: ο έλεγχος host πρέπει να είναι ακριβής
// (το παλιό EndsWith("github.com") δεχόταν και το "evilgithub.com").
public class ViveToolHostTests
{
    [Theory]
    [InlineData("01234", false)]
    [InlineData("000062762248", false)]
    [InlineData("62762248", true)]
    [InlineData("4294967296", false)]
    [InlineData("1234", true)]
    public void FeatureIdsMustUseCanonicalDecimalSyntax(string id, bool expected) =>
        Assert.Equal(expected, ViveToolService.ValidId(id));

    [Fact]
    public void UnknownOrMixedStoreNeverAuthorizesMutation()
    {
        Assert.False(ViveToolService.CanChangeObservedConfiguration(ViveConfigurationObservation.Unknown));
        Assert.False(ViveToolService.CanChangeObservedConfiguration(new(ViveFeatureState.Enabled, ViveFeatureState.NotFound, ViveFeatureState.Unknown, ViveFeatureState.Unknown)));
        Assert.False(ViveToolService.CanChangeObservedConfiguration(new(ViveFeatureState.Mixed, ViveFeatureState.Enabled, ViveFeatureState.Unknown, ViveFeatureState.Unknown)));
        Assert.True(ViveToolService.CanChangeObservedConfiguration(new(ViveFeatureState.Default, ViveFeatureState.Enabled, ViveFeatureState.Unknown, ViveFeatureState.Unknown)));
    }

    private sealed class InlineProgress : System.IProgress<(int Completed, int Total)>
    {
        internal readonly System.Collections.Generic.List<(int, int)> Values = new();
        public void Report((int Completed, int Total) value) => Values.Add(value);
    }

    [Fact]
    public async System.Threading.Tasks.Task DistinctReadProgressCountsEachIdOnlyOnce()
    {
        var progress = new InlineProgress();
        var result = await ViveToolService.ObserveIdsAsync(new[] { "1234", "1234", "2345" },
            _ => System.Threading.Tasks.Task.FromResult(ViveFeatureState.Enabled), progress: progress);
        Assert.Equal(2, result.Count);
        Assert.Equal(new[] { (0, 2), (1, 2), (2, 2) }, progress.Values);
    }

    [Theory]
    [InlineData("github.com")]
    [InlineData("GitHub.com")]
    [InlineData("api.github.com")]
    [InlineData("objects.githubusercontent.com")]
    [InlineData("release-assets.githubusercontent.com")]
    [InlineData("githubusercontent.com")]
    public void IsGitHubHost_AcceptsGitHubHosts(string host)
    {
        Assert.True(ViveToolService.IsGitHubHost(host));
    }

    [Theory]
    [InlineData("evilgithub.com")]
    [InlineData("notgithub.com")]
    [InlineData("github.com.evil.example")]
    [InlineData("evilgithubusercontent.com")]
    [InlineData("example.com")]
    [InlineData("")]
    public void IsGitHubHost_RejectsLookalikes(string host)
    {
        Assert.False(ViveToolService.IsGitHubHost(host));
    }
}
