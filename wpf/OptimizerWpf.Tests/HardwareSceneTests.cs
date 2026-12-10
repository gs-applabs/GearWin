using System;
using System.Linq;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests;

public class HardwareSceneTests
{
    internal static DeviceSummary Snapshot(bool complete, string? cpuName = null)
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

    [Fact]
    public void BoundedLiveGpuInventoryDisclosesOmittedAdapters()
    {
        var snapshot = Snapshot(true) with
        {
            Gpus = Enumerable.Range(1, 6).Select(i => new GpuFullInfo("GPU " + i, null, null, null, null, null, null)).ToArray()
        };
        var readings = Enumerable.Range(1, 6).Select(i => new GpuLiveReading(true, i, null, null, null)).ToArray();
        var items = HardwareSceneModel.Project(snapshot, "unavailable", readings, key => key == "Gpu_Live" ? "{0} | {1} | {2} | {3}" : key);
        Assert.EndsWith("(+2)", items[2].Detail);
        Assert.Contains("GPU 4", items[2].Detail);
        Assert.DoesNotContain("GPU 5", items[2].Detail);
    }

    [Fact]
    public void SceneDoesNotInventTemperatureOrUseAnIncompleteGpuReadback()
    {
        var snapshot = Snapshot(true) with
        {
            Gpus = new[] { new GpuFullInfo("Fixture GPU", null, null, null, null, null, null) },
            Drives = new[] { new StorageDriveInfo("D", "", "Fixture disk", "Unknown", "", "", "", "", "", 50, 100) }
        };
        string Translate(string key) => key == "Gpu_Live" ? "{0} | {1} | {2} | {3}" : key;
        var partial = HardwareSceneModel.Project(snapshot, "unavailable", Array.Empty<GpuLiveReading>(), Translate);
        Assert.Equal("Fixture GPU", partial[2].Detail);
        Assert.Contains("Sys_DriveHealthUnknown", partial[3].Detail);
        var observed = HardwareSceneModel.Project(snapshot, "unavailable",
            new[] { new GpuLiveReading(true, 23, null, null, null) }, Translate);
        Assert.Contains("23%", observed[2].Detail);
        Assert.Contains("unavailable", observed[2].Detail);
        Assert.DoesNotContain("°C", observed[2].Detail);
        var invalid = HardwareSceneModel.Project(snapshot with
        {
            Drives = new[] { snapshot.Drives[0] with { FreeGb = 101 } }
        }, "unavailable", translate: Translate);
        Assert.Contains("unavailable", invalid[3].Detail);
        Assert.DoesNotContain("101 GB", invalid[3].Detail);
    }

    [Fact]
    public void InvalidOrUnmatchedGpuReadingsAreNotPresentedAsMeasurements()
    {
        var snapshot = Snapshot(true) with
        {
            Gpus = new[] { new GpuFullInfo("Fixture GPU", null, null, null, null, null, null) }
        };
        string Translate(string key) => key == "Gpu_Live" ? "{0} | {1} | {2} | {3}" : key;
        foreach (var reading in new[]
        {
            new GpuLiveReading(true, 101, -1, null, double.NaN),
            new GpuLiveReading(true, -1, -1, null, double.PositiveInfinity),
            new GpuLiveReading(false, 25, 1073741824, null, -1)
        })
        {
            var items = HardwareSceneModel.Project(snapshot, "unavailable", new[] { reading }, Translate);
            Assert.Equal("Fixture GPU: unavailable | unavailable | unavailable | unavailable", items[2].Detail);
        }
        // A uniquely identified sensor may be present even without a DXGI adapter match.
        var sensor = HardwareSceneModel.Project(snapshot, "unavailable",
            new[] { new GpuLiveReading(false, null, null, 42, null) }, Translate);
        Assert.Contains("42 °C", sensor[2].Detail);
    }

    [Theory]
    [InlineData(double.NaN, 190)]
    [InlineData(double.PositiveInfinity, 190)]
    [InlineData(-1, 190)]
    [InlineData(0, 190)]
    [InlineData(200, 90)]
    [InlineData(400, 128)]
    [InlineData(1000, 190)]
    public void SchematicViewportScalesWithoutUnboundedLayout(double width, double expected) =>
        Assert.Equal(expected, HardwareSnapshotScene.CalculateViewportHeight(width), 6);

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, false, false)]
    [InlineData(2, false, true)]
    [InlineData(2, true, false)]
    public void SoftwareRenderingAndHighContrastUseTextFallback(int tier, bool contrast, bool expected) =>
        Assert.Equal(expected, HardwareSnapshotScene.CanRender3D(tier, contrast));
}
