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
    [Theory]
    [InlineData("microsoft.xboxapp", "TabGamesMedia", "Blt_ReasonGaming")]
    [InlineData("MICROSOFT.ZUNEVIDEO", "Bloatware_GroupMultimedia", "Blt_ReasonMedia")]
    [InlineData("Microsoft.YourPhone", "Bloatware_GroupCommunication", "Blt_ReasonPhone")]
    [InlineData("microsoft.microsoftstickynotes", "Bloatware_GroupDocuments", "Blt_ReasonDataWorkflow")]
    public void CategoryAndReasonUseSameCaseInsensitiveIdentity(string name, string category, string reason)
    {
        string id = name + "_1.0.0.0_x64__8wekyb3d8bbwe";
        Assert.Equal(category, UwpRemovalReview.CategoryKey(id));
        Assert.Equal(reason, UwpRemovalReview.ReasonKey(id));
        Assert.Equal("Uwp_Review", UwpRemovalReview.CategoryKey(name + "_1.0.0.0_x64__123456789abcd"));
    }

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
