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
    [Theory]
    [InlineData("Active via ESET", "Active via {0}", true)]
    [InlineData("Active via ", "Active via {0}", false)]
    [InlineData("Unknown", "Active via {0}", false)]
    [InlineData("ESET active", "{0} active", true)]
    [InlineData("Unknown", "{0}", false)]
    public void ThirdPartyProtectionRequiresRecognizedNonemptyProvider(string value, string format, bool expected)
    {
        Assert.Equal(expected, SecurityStatusService.IsReportedThirdPartyProtection(value, format));
    }

    [Fact]
    public void ReportedProviderCannotOverrideUnavailableProtectionEvidence()
    {
        var reported = string.Format(LanguageService.T("Sys_DefenderActiveViaFormat"), "Fixture AV");
        var unknown = new HealthIssue("unavailable", "Unknown");
        var item = SecurityStatusService.BuildAntivirus((0, unknown), reported);
        Assert.Equal(SecurityLevel.Info, item.Level);
        Assert.True(item.EvidenceUnavailable);
        Assert.Equal(LanguageService.T("Sec_Unknown"), item.Detail);
        Assert.Equal(reported, item.EvidenceDetail);
    }

    [Fact]
    public void ConfirmedProtectionRetainsReportedProviderWithoutPenalty()
    {
        var reported = string.Format(LanguageService.T("Sys_DefenderActiveViaFormat"), "Fixture AV");
        var item = SecurityStatusService.BuildAntivirus((0, null), reported);
        Assert.Equal(SecurityLevel.Good, item.Level);
        Assert.False(item.EvidenceUnavailable);
        Assert.Equal(reported, item.Detail);
    }

    [Fact]
    public void ConfirmedDisabledProtectionOverridesStaleReportedProvider()
    {
        var reported = string.Format(LanguageService.T("Sys_DefenderActiveViaFormat"), "Fixture AV");
        var item = SecurityStatusService.BuildAntivirus((-20, new HealthIssue("disabled", "Defender")), reported);
        Assert.Equal(SecurityLevel.Warning, item.Level);
        Assert.False(item.EvidenceUnavailable);
        Assert.Equal(LanguageService.T("Sys_Disabled"), item.Detail);
    }
}
