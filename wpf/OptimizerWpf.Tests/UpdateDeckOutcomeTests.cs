using OptimizerWpf.Services;
namespace OptimizerWpf.Tests;
public class UpdateDeckOutcomeTests
{
    [Theory]
    [InlineData(false, true, true, 0, "NoOffers")]
    [InlineData(false, true, true, 2, "Offers")]
    [InlineData(false, false, true, 0, "Partial")]
    [InlineData(false, true, false, 0, "Partial")]
    [InlineData(true, true, true, 0, "Cancelled")]
    public void ScanOutcomeRequiresBothPhases(bool cancelled, bool apps, bool drivers, int rows, string expected) =>
        Assert.Equal(expected, UpdateDeckOutcomePolicy.AfterScan(cancelled, apps, drivers, rows).ToString());

    [Theory]
    [InlineData(false, false, false, "Recheck")]
    [InlineData(false, false, true, "Restart")]
    [InlineData(false, true, true, "Partial")]
    [InlineData(true, false, false, "Cancelled")]
    public void InstallNeverClaimsAllUpdatesAreVerified(bool cancelled, bool failed, bool restart, string expected) =>
        Assert.Equal(expected, UpdateDeckOutcomePolicy.AfterInstall(cancelled, failed, restart).ToString());

    [Theory]
    [InlineData(true, false, true, true, false)]
    [InlineData(true, true, true, true, true)]
    [InlineData(true, false, false, true, true)]
    [InlineData(true, false, true, false, true)]
    [InlineData(false, false, false, false, false)]
    public void OnlyConfirmedCombinedScanClearsExistingRecheck(bool pending, bool cancelled, bool apps, bool drivers, bool expected) =>
        Assert.Equal(expected, UpdateDeckOutcomePolicy.RecheckPendingAfterCombinedScan(pending, cancelled, apps, drivers));

    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(true, true, true, false)]
    public void UpdatePlanStopsAfterUnconfirmedPredecessorOrRestart(bool cancelled, bool restart, bool unconfirmed, bool expected) =>
        Assert.Equal(expected, UpdateDeckOutcomePolicy.CanContinuePlan(cancelled, restart, unconfirmed));

    [Fact]
    public void SuccessBadgeClearsWhenEvidenceInvalidated()
    {
        Assert.Equal(UpdateDeckOutcome.NoOffers, UpdateDeckOutcomePolicy.Visible(UpdateDeckOutcome.NoOffers, false, 0, 0, 0, 0));
        Assert.Equal(UpdateDeckOutcome.None, UpdateDeckOutcomePolicy.Visible(UpdateDeckOutcome.NoOffers, false, 0, null, 0, 0));
        Assert.Equal(UpdateDeckOutcome.None, UpdateDeckOutcomePolicy.Visible(UpdateDeckOutcome.NoOffers, false, 1, 0, 0, 0));
        Assert.Equal(UpdateDeckOutcome.None, UpdateDeckOutcomePolicy.Visible(UpdateDeckOutcome.NoOffers, true, 0, 0, 0, 0));
    }
}
