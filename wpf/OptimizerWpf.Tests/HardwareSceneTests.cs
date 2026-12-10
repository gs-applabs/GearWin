using System;
using System.Linq;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests;

public class HardwareSceneTests
{
    private static DeviceSummary Snapshot(bool complete, string? cpuName = null)
    {
        return new DeviceSummary(
            new MotherboardInfo(null, null, null, null, null, null, null, null, null, false, 0, 0, null, Array.Empty<string>()),
            Array.Empty<StorageDriveInfo>(),
            new OsInfo(null, null, null, null, null, null, null, 0, 0, 0, null, null, null, null, false, null, null, false, null),
            Array.Empty<NetworkAdapterInfo>(),
            new CpuInfo(cpuName, null, null, 0, 0, 0, 0, null, null, false),
            new BatteryInfo(false, null, null, null),
            new RamInfo(32, Array.Empty<MemoryModuleInfo>()) { InventoryComplete = complete },
            Array.Empty<GpuFullInfo>());
    }

    [Fact]
    public void IncompleteInventoryDoesNotInventHardwareOrMemoryCapacity()
    {
        var items = HardwareSceneModel.Project(Snapshot(false), "unavailable");
        Assert.Equal(4, items.Count);
        Assert.All(items, item => { Assert.False(item.Observed); Assert.Equal("unavailable", item.Detail); });
    }

    [Fact]
    public void CompleteInventoryUsesObservedValuesAndKeepsMissingGroupsUnknown()
    {
        var snapshot = Snapshot(true, "Fixture CPU") with
        {
            Gpus = Enumerable.Range(1, 6).Select(i => new GpuFullInfo("GPU " + i, null, null, null, null, null, null)).ToArray()
        };
        var items = HardwareSceneModel.Project(snapshot, "unavailable");
        Assert.Equal("Fixture CPU", items[0].Detail);
        Assert.Equal("32 GB", items[1].Detail);
        Assert.Contains("GPU 4", items[2].Detail);
        Assert.EndsWith("(+2)", items[2].Detail);
        Assert.DoesNotContain("GPU 5", items[2].Detail);
        Assert.False(items[3].Observed);
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, false, false)]
    [InlineData(2, false, true)]
    [InlineData(2, true, false)]
    public void SoftwareRenderingAndHighContrastUseTextFallback(int tier, bool contrast, bool expected) =>
        Assert.Equal(expected, HardwareSnapshotScene.CanRender3D(tier, contrast));
}
