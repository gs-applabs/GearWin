using OptimizerWpf.Services;
namespace OptimizerWpf.Tests;
public class BloatwareRecoveryTests
{
    [Theory]
    [InlineData("Microsoft.MicrosoftStickyNotes")]
    [InlineData("Microsoft.Office.OneNote")]
    [InlineData("Microsoft.People")]
    [InlineData("Microsoft.WindowsAlarms")]
    [InlineData("Microsoft.WindowsMaps")]
    [InlineData("Microsoft.WindowsSoundRecorder")]
    [InlineData("Microsoft.PowerAutomateDesktop")]
    public void DataBearingKnownAppsRemainManualReview(string name)
    {
        string id = name + "_1.0.0.0_x64__8wekyb3d8bbwe";
        Assert.Equal(UwpRemovalReview.Kind.Review, UwpRemovalReview.Classify(id));
        Assert.Equal("Blt_ReasonDataWorkflow", UwpRemovalReview.ReasonKey(id));
        Assert.Equal("Blt_ReasonUnknown", UwpRemovalReview.ReasonKey(name + "_1.0.0.0_x64__123456789abcd"));
    }
    [Theory]
    [InlineData("HP Inc.", "Blt_ReasonOem")]
    [InlineData("Dell Inc.", "Blt_ReasonOem")]
    [InlineData("Unknown HP Inc. impostor", "Blt_ReasonUnknown")]
    [InlineData(null, "Blt_ReasonUnknown")]
    public void OemMetadataOnlyExplainsManualReview(string? publisher, string reason) =>
        Assert.Equal(reason, BloatwareProtection.DesktopReasonKey(new InstalledApp("Fixture utility", publisher, "")));
    [Fact]
    public void StoreSearchUsesValidatedIdentityAndNeverACommand()
    {
        Assert.Equal("ms-windows-store://search/?query=Microsoft.BingNews",
            UwpRemovalReview.StoreSearchUri("Microsoft.BingNews_1.0.0.0_x64__8wekyb3d8bbwe"));
        Assert.Null(UwpRemovalReview.StoreSearchUri("Microsoft.WindowsStore_1.0.0.0_x64__8wekyb3d8bbwe"));
        Assert.Null(UwpRemovalReview.StoreSearchUri("https://example.com"));
        Assert.Equal(7, UwpRemovalReview.KnownReviewCount);
    }
}
