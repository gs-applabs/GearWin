using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class HealthAttentionTests
{
    [Theory]
    [InlineData("Storage", "Storage", "Health#2")]
    [InlineData("Startup", "Startup", "Health#3")]
    [InlineData("Defender", "Defender", "Network#0")]
    [InlineData("DefenderOtherAV", "Defender", "Network#0")]
    [InlineData("RestorePoint", "RestorePoint", "System#1")]
    [InlineData("Restart", "Restart", "System#0")]
    public void OneIssueMarksOnlyItsLeafAndAncestors(string fix, string leaf, string route)
    {
        var result = new HealthResult(90, new[] { new HealthIssue("fixture", fix) });
        var hints = HealthAttentionState.Build(result);
        var tab = route.Split('#')[0];
        Assert.Equal(3, hints.Count);
        foreach (var key in new[] { leaf, route, tab })
        {
            Assert.Equal(System.Windows.Visibility.Visible, hints[key].Visibility);
            Assert.Equal("fixture", hints[key].Message);
        }
        Assert.True(TabLayout.TryResolveNavigation(route, out _, out _));
    }

    [Theory]
    [InlineData("HealthData_DiskSpace", "Storage")]
    [InlineData("HealthData_StartupEntries", "Startup")]
    [InlineData("HealthData_Antivirus", "Defender")]
    [InlineData("HealthData_OtherAntivirus", "Defender")]
    [InlineData("HealthData_RestorePoints", "RestorePoint")]
    [InlineData("HealthData_PendingReboot", "Restart")]
    public void UnavailableCheckRetainsItsRealDestination(string subject, string leaf)
    {
        var issue = new HealthIssue("unavailable", "Unknown") { SubjectKey = subject };
        Assert.Equal(leaf, HealthAttentionState.Leaf(issue));
    }

    [Fact]
    public void ResolvedIssueClearsAllItsMarkersButKeepsOtherIssues()
    {
        var state = new HealthAttentionState();
        var storage = new HealthIssue("storage", "Storage");
        var startup = new HealthIssue("startup", "Startup");
        state.Apply(new HealthResult(80, new[] { storage, startup }));
        Assert.Contains("storage", state["Health"].Message);
        Assert.Contains("startup", state["Health"].Message);
        state.Apply(new HealthResult(90, new[] { startup }));
        Assert.Equal(System.Windows.Visibility.Collapsed, state["Storage"].Visibility);
        Assert.Equal(System.Windows.Visibility.Collapsed, state["Health#2"].Visibility);
        Assert.Equal(System.Windows.Visibility.Visible, state["Health"].Visibility);
        Assert.Equal("startup", state["Health"].Message);
        state.Apply(new HealthResult(100, System.Array.Empty<HealthIssue>()));
        Assert.Equal(System.Windows.Visibility.Collapsed, state["Health"].Visibility);
        Assert.Equal(System.Windows.Visibility.Collapsed, state["Health#3"].Visibility);
        Assert.Equal(System.Windows.Visibility.Collapsed, state["Startup"].Visibility);
    }

    [Fact]
    public void UnknownUnmappedIssueDoesNotInventASetting()
    {
        var result = new HealthResult(100, new[] { new HealthIssue("future check", "Unknown") });
        Assert.Empty(HealthAttentionState.Build(result));
    }
}
