using GearWin.Migration;
using Xunit;

namespace GearWin.Migration.Tests;

public sealed class MachineAndPortableInventoryTests
{
    private static ApplicationInventory Windows(params InstalledApplication[] apps) => new(PackagePlanner.SchemaVersion, "windows", apps, []);

    [Fact]
    public void ProvisionedAndOtherAccountPackagesAreMergedByFamily()
    {
        var scan = WindowsPackagedInventory.ParseMachineInventory("""
            {"Packages":[
              {"Name":"Vendor.App","FullName":"Vendor.App_1.0.0.0_neutral_~_8wekyb3d8bbwe"},
              {"Name":"Vendor.App","FullName":"Vendor.App_2.0.0.0_x64__8wekyb3d8bbwe"},
              {"Name":"Mine.App","FullName":"Mine.App_1.0.0.0_x64__8wekyb3d8bbwe"},
              {"Name":"Wrong","FullName":"Other.App_1.0.0.0_x64__8wekyb3d8bbwe"},
              {"Name":"Broken","FullName":"Broken"}]}
            """);
        Assert.True(scan.Incomplete);
        Assert.Equal(new[] { "Mine.App_8wekyb3d8bbwe", "Vendor.App_8wekyb3d8bbwe" }, scan.Packages.Select(p => p.Family));

        var current = Windows(new InstalledApplication(InventorySource.WindowsPackagedApp, "Mine.App_8wekyb3d8bbwe", "Mine.App", "1.0.0.0"));
        var merged = ApplicationDiscovery.AddMachinePackages(current, scan);
        var added = Assert.Single(merged.Applications, a => a.Kind == InventorySource.WindowsOtherAccountPackage);
        Assert.Equal("2.0.0.0", added.Version);
        Assert.Contains(merged.Warnings, w => w.StartsWith("1 packaged apps", StringComparison.Ordinal));
    }

    [Fact]
    public void PackagesOfOtherAccountsAreNeverPlannedAsCommands()
    {
        var source = Windows(new InstalledApplication(InventorySource.WindowsOtherAccountPackage, "Vendor.App_8wekyb3d8bbwe", "Vendor.App"));
        var manifest = new PackageManifest(PackagePlanner.SchemaVersion,
            [new("Vendor App", [new(PackageManager.Winget, "Vendor.App")],
                [new(InventorySource.WindowsOtherAccountPackage, "vendor.app_8wekyb3d8bbwe")])]);
        var target = new PackageProfile("windows", "x64", null, null, null, [new(PackageManager.Winget, "winget.exe")], null);
        var entry = Assert.Single(PackagePlanner.CreatePlan(target, manifest, source));
        Assert.Equal(PlanStatus.Manual, entry.Status);
        Assert.Null(entry.Command);
        var json = MigrationDocuments.Serialize(source);
        Assert.Contains("windowsOtherAccountPackage", json);
    }

    [Fact]
    public void ThePortableSearchIsBoundedAndReturnsNamesOnly()
    {
        var root = Path.Combine(Path.GetTempPath(), "gearwin portable " + Guid.NewGuid().ToString("N"));
        try
        {
            var deep = Path.Combine(root, "a", "b", "c", "d");
            Directory.CreateDirectory(deep);
            foreach (var file in new[] { "tool.exe", "unins000.exe", "setup.exe", "notes.txt", @"a\Second.EXE", @"a\b\c\third.exe", @"a\b\c\d\too-deep.exe" })
                File.WriteAllText(Path.Combine(root, file.Replace('\\', Path.DirectorySeparatorChar)), "");
            var scan = PortableDiscovery.Scan(root);
            Assert.Equal(new[] { "Second.EXE", "third.exe", "tool.exe" }, scan.Names);
            Assert.True(scan.Incomplete);

            var inventory = ApplicationDiscovery.AddDiscoveredExecutables(Windows(), scan);
            Assert.Equal(3, inventory.Applications.Count);
            Assert.DoesNotContain(root, MigrationDocuments.Serialize(inventory));
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            Assert.Throws<OperationCanceledException>(() => PortableDiscovery.Scan(root, cancelled.Token));
            Assert.Throws<ArgumentException>(() => PortableDiscovery.Scan("relative"));
        }
        finally { Directory.Delete(root, true); }
    }
}
