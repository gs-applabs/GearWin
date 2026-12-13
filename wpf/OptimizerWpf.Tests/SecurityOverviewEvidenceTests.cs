using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class SecurityOverviewEvidenceTests
{
    [Fact]
    public void MissingProtectionEvidenceIsVisibleButNotReportedDisabled()
    {
        var items = SecurityStatusService.Build(null, null, null, null);
        foreach (var key in new[] { "Defender", "Firewall", "Uac", "SecureBoot", "Tpm", "BitLocker" })
        {
            var item = Assert.Single(items.Where(i => i.Key == key));
            Assert.Equal(SecurityLevel.Info, item.Level);
            Assert.Equal(LanguageService.T("Sec_Unknown"), item.Detail);
        }
    }

    [Theory]
    [InlineData(true, SecurityLevel.Good)]
    [InlineData(false, SecurityLevel.Warning)]
    public void ExplicitSecureBootEvidenceIsNotConfusedWithUnknown(bool enabled, SecurityLevel expected)
    {
        var item = SecurityStatusService.Build(null, null, null, null, enabled).Single(i => i.Key == "SecureBoot");
        Assert.Equal(expected, item.Level);
    }
}
