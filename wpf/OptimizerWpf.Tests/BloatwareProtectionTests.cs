using OptimizerWpf.Services;
namespace OptimizerWpf.Tests;
public class BloatwareProtectionTests
{
    [Theory]
    [InlineData("Microsoft Visual C++ 2015-2022 Redistributable (x64)", true)]
    [InlineData("Microsoft Visual C++ 2015-2022 Redistributable (x86) - 14.40.33810", true)]
    [InlineData("Microsoft Visual C++ 2013 Runtime (x86)", true)]
    [InlineData("Microsoft Visual C++ Tools", false)]
    [InlineData("Microsoft .NET Runtime - 8.0.1 (x64)", true)]
    [InlineData("Microsoft Windows Desktop Runtime - 8.0.1", true)]
    [InlineData("Microsoft Edge WebView2 Runtime", true)]
    [InlineData("Microsoft Edge", false)]
    [InlineData("Unknown OEM Utility", false)]
    public void RuntimeNamesAreConservativeRemovalBlocks(string name, bool expected) =>
        Assert.Equal(expected, BloatwareProtection.IsProtectedDesktop(new InstalledApp(name, null, "")));

    [Theory]
    [InlineData("Microsoft.DotNet.DesktopRuntime.8", true)]
    [InlineData("Microsoft.VCRedist.2015+.x64", true)]
    [InlineData("Microsoft.DirectX", true)]
    [InlineData("VideoLAN.VLC", false)]
    public void CatalogRuntimeIdsCannotBeUninstalledThroughGearWin(string id, bool expected) =>
        Assert.Equal(expected, BloatwareProtection.IsRuntimeId(id));

    [Fact]
    public void ExactStoreFamilyCannotBeSpoofedByName()
    {
        Assert.Equal(UwpRemovalReview.Kind.Suggested, UwpRemovalReview.Classify("Microsoft.Copilot_1.0.0.0_x64__8wekyb3d8bbwe"));
        Assert.Equal(UwpRemovalReview.Kind.Review, UwpRemovalReview.Classify("Microsoft.Copilot_1.0.0.0_x64__123456789abcd"));
        Assert.Equal(UwpRemovalReview.Kind.Protected, UwpRemovalReview.Classify("Microsoft.WindowsStore_1.0.0.0_x64__8wekyb3d8bbwe"));
    }
}
