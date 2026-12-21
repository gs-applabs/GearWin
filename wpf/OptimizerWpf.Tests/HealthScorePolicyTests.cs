using System.Linq;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

public sealed class HealthScorePolicyTests
{
    [Theory]
    [InlineData(85, true, 49)]
    [InlineData(75, true, 49)]
    [InlineData(30, true, 30)]
    [InlineData(100, false, 100)]
    [InlineData(85, false, 85)]
    [InlineData(-1, false, 0)]
    public void ConfirmedCriticalFindingCannotBeMasked(int points, bool critical, int expected)
        => Assert.Equal(expected, HealthScoreService.ApplyCriticalLimit(points, critical));

    [Fact]
    public void WeightedCoverageCountsObservedFailuresButNotMissingChecks()
    {
        var result = new HealthResult(0, System.Array.Empty<HealthIssue>())
        {
            Components = new[] { new HealthComponent("A", 25, null), new HealthComponent("B", 75, 0) }
        };
        Assert.Equal(75, result.EvidenceWeight);
        Assert.Equal(100, result.TotalEvidenceWeight);
        Assert.Equal(75d, result.EvidenceCoveragePercent);
        Assert.False(result.IsComplete);
        Assert.Equal("—", result.DisplayScore);
        Assert.Equal(0d, new HealthResult(0, System.Array.Empty<HealthIssue>()).EvidenceCoveragePercent);
    }

    [Fact]
    public void SmartFailureIsCriticalEvenWithUnknownSecurityUpdateEvidence()
    {
        var probes = new (int Delta, HealthIssue? Issue)[]
        {
            (0,null),(0,null),(0,null),(0,null),(0,null),
            HealthScoreService.EvaluateSecurityUpdates(null), HealthScoreService.EvaluateSmart(false)
        };
        var components = HealthScoreService.BuildComponents(probes);
        var issues = probes.Where(x => x.Issue != null).Select(x => x.Issue!).ToArray();
        var result = new HealthResult(HealthScoreService.ApplyCriticalLimit(components.Sum(x => x.Points ?? 0), issues.Any(HealthScoreService.IsCritical)), issues) { Components = components };
        Assert.True(result.HasCriticalIssue);
        Assert.False(result.IsComplete);
        Assert.Equal("—", result.DisplayScore);
        Assert.Equal("49–49/100", result.EvidenceRange);
        Assert.Null(components[5].Points);
        Assert.Equal(0, components[6].Points);
    }

    [Fact]
    public void CompleteSmartFailureShowsAdjustmentWithoutChangingProbePoints()
    {
        var probes = new (int Delta, HealthIssue? Issue)[]
        {
            (0,null),(0,null),(0,null),(0,null),(0,null),(0,null),HealthScoreService.EvaluateSmart(false)
        };
        var components = HealthScoreService.BuildComponents(probes);
        var issues = probes.Where(x => x.Issue != null).Select(x => x.Issue!).ToArray();
        var result = new HealthResult(HealthScoreService.ApplyCriticalLimit(components.Sum(x=>x.Points ?? 0), true), issues) { Components = components };
        Assert.True(result.IsComplete);
        Assert.Equal("49",result.DisplayScore);
        Assert.Equal("Σ 85 → 49/100",result.ScoreAdjustment);
    }

    [Fact]
    public void UnknownSmartAndOtherAvAreNotCriticalAndCannotBeTreatedAsVerified()
    {
        Assert.False(HealthScoreService.IsCritical(HealthScoreService.EvaluateSmart(null).Issue!));
        var av=HealthScoreService.EvaluateAntivirusInventory("{\"RealTimeProtectionEnabled\":false,\"Products\":[{\"displayName\":\"Other AV\",\"productState\":4096}]}");
        Assert.Equal(0,av.Delta);
        Assert.Equal("Unknown",av.Issue!.FixType);
        Assert.False(HealthScoreService.IsCritical(av.Issue));
        Assert.True(HealthScoreService.IsCritical(HealthScoreService.EvaluateAntivirusInventory("{\"RealTimeProtectionEnabled\":false,\"Products\":[]}").Issue!));
    }
}
