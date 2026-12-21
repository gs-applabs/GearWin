using OptimizerWpf.Services;
namespace OptimizerWpf.Tests;
public class BloatwareReviewReasonTests
{
    [Theory]
    [InlineData("Microsoft.XboxApp_1.0.0.0_x64__8wekyb3d8bbwe", "Blt_ReasonGaming")]
    [InlineData("Microsoft.ZuneVideo_1.0.0.0_x64__8wekyb3d8bbwe", "Blt_ReasonMedia")]
    [InlineData("Microsoft.YourPhone_1.0.0.0_x64__8wekyb3d8bbwe", "Blt_ReasonPhone")]
    [InlineData("Microsoft.MicrosoftOfficeHub_1.0.0.0_x64__8wekyb3d8bbwe", "Blt_ReasonOffice")]
    [InlineData("Microsoft.Copilot_1.0.0.0_x64__8wekyb3d8bbwe", "Blt_ReasonOptional")]
    [InlineData("Microsoft.Copilot_1.0.0.0_x64__123456789abcd", "Blt_ReasonUnknown")]
    [InlineData("Microsoft.WindowsStore_1.0.0.0_x64__8wekyb3d8bbwe", "Blt_ReasonProtected")]
    public void ExplanationFollowsExactIdentity(string id, string expected) =>
        Assert.Equal(expected, UwpRemovalReview.ReasonKey(id));
}
