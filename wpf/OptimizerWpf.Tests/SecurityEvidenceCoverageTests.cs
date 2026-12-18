using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class SecurityEvidenceCoverageTests
{
    [Fact]
    public void MissingOsInventoryDoesNotOmitRebootOrMarkAllGood()
    {
        var items = SecurityStatusService.Build(null, null, false, null);
        Assert.Equal(SecurityLevel.Warning, Assert.Single(items.Where(item => item.Key == "Firewall")).Level);
        Assert.True(Assert.Single(items.Where(item => item.Key == "Reboot")).EvidenceUnavailable);
        Assert.True(Assert.Single(items.Where(item => item.Key == "Defender")).EvidenceUnavailable);
        Assert.True(SecurityStatusService.IsIncomplete(items));
    }

    [Fact]
    public void UnavailableEvidenceIsIndependentOfRenderedLanguage()
    {
        var item = new SecurityItem("Firewall", "Firewall", SecurityLevel.Info, "localized detail") { EvidenceUnavailable = true };
        Assert.True(SecurityStatusService.IsIncomplete(new[] { item }));
        Assert.False(SecurityStatusService.IsIncomplete(new[] { item with { EvidenceUnavailable = false } }));
    }
}
