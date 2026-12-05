using System.Threading.Tasks;
using OptimizerWpf.Services;
using Xunit;

namespace OptimizerWpf.Tests;

// Module progress written to a redirected error stream was read as a failed command.
public class PowerShellProgressTests
{
    [Fact]
    public async Task LoadingAModuleDoesNotTurnASuccessfulCommandIntoAFailure() =>
        // Read only: loads the module and finds nothing.
        Assert.True(await BoundedProcessOutput.RunPowerShellMutationAsync(
            "Get-AppxPackage -Name GearWin.NoSuchPackage | Out-Null"));

    [Fact]
    public async Task ThePackagedApplicationQueryAnswersOnThisSystem()
    {
        var scan = await GearWin.Migration.WindowsPackagedInventory.ScanAsync();
        Assert.All(scan.Apps, app => Assert.True(GearWin.Migration.WindowsPackagedInventory.IsValidUwpPackageIdentity(app.PackageFullName)));
    }
}
