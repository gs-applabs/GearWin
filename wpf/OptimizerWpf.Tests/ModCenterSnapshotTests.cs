using System;
using System.IO;
using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ModCenterSnapshotTests
{
    private static ModDownloadQueue.Item Item(string id, string url = "https://mods.example.org/package.zip") =>
        new(new ModDownloadPlan.Package(id, "1.0", url, new string('A', 64), 100,
            Array.Empty<ModDownloadPlan.Requirement>()), "mods.example.org", @"C:\ModCache", @"C:\Games\Example");

    [Fact]
    public void CheckpointRoundTripPreservesPendingAndHistory()
    {
        var source = new ModCenterSnapshot.Snapshot(1, new[] { Item("mod") }, new[] { "12:00:00 · verify · Active" });
        var result = ModCenterSnapshot.Parse(ModCenterSnapshot.Serialize(source));
        Assert.Equal(1, result.Schema);
        Assert.Equal("mod", Assert.Single(result.Pending).Package.Id);
        Assert.Equal(source.Pending[0].Package.Sha256, result.Pending[0].Package.Sha256);
        Assert.Equal(source.History, result.History);
    }

    [Fact]
    public void RejectsQueryBearingUrl()
    {
        var source = new ModCenterSnapshot.Snapshot(1, new[] { Item("mod", "https://mods.example.org/a.zip?token=example") }, Array.Empty<string>());
        Assert.Throws<InvalidDataException>(() => ModCenterSnapshot.Serialize(source));
    }

    [Fact]
    public void RejectsDuplicateQueueAndInvalidHistory()
    {
        Assert.Throws<InvalidDataException>(() => ModCenterSnapshot.Serialize(new(1,
            new[] { Item("mod"), Item("mod") }, Array.Empty<string>())));
        Assert.Throws<InvalidDataException>(() => ModCenterSnapshot.Serialize(new(1,
            Array.Empty<ModDownloadQueue.Item>(), new[] { "invalid\nhistory" })));
        Assert.Throws<InvalidDataException>(() => ModCenterSnapshot.Serialize(new(1,
            Array.Empty<ModDownloadQueue.Item>(), Enumerable.Repeat("x", 101).ToArray())));
    }

    [Fact]
    public void RejectsUnknownSchemaAndOversizedInput()
    {
        Assert.Throws<InvalidDataException>(() => ModCenterSnapshot.Serialize(new(2,
            Array.Empty<ModDownloadQueue.Item>(), Array.Empty<string>())));
        Assert.Throws<InvalidDataException>(() => ModCenterSnapshot.Parse(new byte[ModCenterSnapshot.MaxBytes + 1]));
    }
}
