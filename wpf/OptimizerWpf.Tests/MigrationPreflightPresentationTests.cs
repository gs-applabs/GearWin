using System;
using System.Linq;
using GearWin.Migration;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class MigrationPreflightPresentationTests
{
    private static string Translate(string key) => LanguageService.AllTranslations["en"][key];

    [Fact]
    public void VisualGroupsKeepPlanAndIndependentEvidenceSeparate()
    {
        var plan = new ApplicationPlan[]
        {
            new("A", PlanStatus.CommandPreview, null, null, "",
                Verification: new(VerificationStatus.InstalledOnDestination, null, null, ""),
                DestinationMatch: new(DestinationMatchStatus.ExplicitIdentityFound)),
            new("B", PlanStatus.Manual, null, null, ""),
            new("C", PlanStatus.Unresolved, null, null, "",
                Verification: new(VerificationStatus.NotConfirmed, null, null, ""),
                DestinationMatch: new(DestinationMatchStatus.MultipleMatches))
        };
        var groups = MigrationPreflightPresentation.Summarize(plan, Translate);
        Assert.Equal(3, groups.Count);
        Assert.All(groups, group => Assert.Equal(3, group.Bars.Sum(b => b.Count)));
        Assert.Equal(new[] { 1, 1, 1 }, groups[0].Bars.Select(b => b.Count));
        Assert.Equal(new[] { 1, 1, 0, 1 }, groups[1].Bars.Select(b => b.Count));
        Assert.Equal(new[] { 1, 1, 0, 0, 1 }, groups[2].Bars.Select(b => b.Count));
        Assert.Equal(100d / 3, groups[0].Bars[0].Percent, 10);
        Assert.Empty(MigrationPreflightPresentation.Summarize(Array.Empty<ApplicationPlan>(), Translate));
    }

    [Fact]
    public void VisualKeysExistInAllLanguages()
    {
        foreach (var catalog in LanguageService.AllTranslations.Values)
            foreach (var key in new[] { "Mig_VisualOverview", "Mig_VisualPlan", "Mig_VisualDestination",
                "Mig_VisualVerification", "Mig_VisualNotChecked", "Mig_VisualMetadata" })
                Assert.False(string.IsNullOrWhiteSpace(catalog[key]));
    }

    [Fact]
    public void MissingEvidenceIsNotInvented()
    {
        Assert.Empty(MigrationPreflightPresentation.Format(null, Translate));
    }

    [Fact]
    public void CatalogMatchAndRejectionReasonsRemainDistinct()
    {
        var evidence = new PackagePreflight(2, 1, 1, new CandidatePreflight[]
        {
            new(0, PackageManager.Apt, "vlc", new[] { PackagePreflightIssue.DistributionUnknown, PackagePreflightIssue.ArchitectureMismatch }),
            new(1, PackageManager.Winget, "VideoLAN.VLC", Array.Empty<PackagePreflightIssue>())
        }, 0);
        string text = MigrationPreflightPresentation.Format(evidence, Translate);
        Assert.Contains("1/2", text);
        Assert.Contains("not verified availability or installation", text);
        Assert.Contains("Unknown field: distribution", text);
        Assert.Contains("Mismatch: architecture", text);
        Assert.DoesNotContain("VideoLAN.VLC", text);
    }

    [Fact]
    public void BoundedPreviewDoesNotLabelUnobservedCandidatesRejected()
    {
        var rejected = Enumerable.Range(0, 5).Select(i =>
            new CandidatePreflight(i, PackageManager.Apt, "test-" + i, new[] { PackagePreflightIssue.BackendNotDetected })).ToArray();
        var evidence = new PackagePreflight(10, 2, 6, rejected, 5);
        var text = MigrationPreflightPresentation.Format(evidence, Translate);
        Assert.Contains("2/10", text);
        Assert.Contains("test-2", text);
        Assert.DoesNotContain("test-3", text);
        Assert.Contains("detail limit: 7", text);
    }
}
