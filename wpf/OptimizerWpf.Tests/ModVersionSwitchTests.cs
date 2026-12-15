using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ModVersionSwitchTests
{
    private static readonly GameEntry Game = new("Steam", "42", "Game", @"C:\Games\Example", 0,
        null, false, null, null, null);
    private static ModLifecycleReceipt.Receipt Receipt(string folder, string id, string version) =>
        ModLifecycleReceipt.Create(Game, @"C:\Games\Example\Mods", @"C:\Games\Example\Disabled", folder,
            new(new[] { new ModInstallTransaction.FileEvidence("mod.dat", 1,
                Convert.ToHexString(SHA256.HashData(new byte[] { 42 }))) }, 1), new(id, version));

    [Fact]
    public void RequiresDistinctVersionsOfSamePackageAndInstallation()
    {
        var old = Receipt("one", "example", "1.0.0");
        var next = Receipt("two", "example", "2.0.0");
        Assert.True(ModVersionSwitch.IsPair(old, next));
        Assert.True(ModVersionSwitch.IsPair(next, old));
        Assert.False(ModVersionSwitch.IsPair(old, old));
        Assert.False(ModVersionSwitch.IsPair(old, next with { PackageName = "ONE" }));
        Assert.False(ModVersionSwitch.IsPair(old, next with { DeclaredVersion = null }));
        Assert.False(ModVersionSwitch.IsPair(old, Receipt("two", "other", "2.0.0")));
        Assert.False(ModVersionSwitch.IsPair(old, Receipt("two", "example", "1.0.0+build")));
        Assert.False(ModVersionSwitch.IsPair(old, next with { ProviderKey = "EA:42" }));
        Assert.False(ModVersionSwitch.IsPair(old, next with { ActiveRoot = @"C:\Games\Example\OtherMods" }));
    }

    [Fact]
    public void NonAdminVersionSwitchAndRollbackRoundTrip()
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser())
        {
            Assert.Throws<UnauthorizedAccessException>(() =>
                ModVersionSwitch.Switch(Game, @"C:\Games\Example\Mods", @"C:\Games\Example\Disabled",
                    @"C:\Registry", "", ""));
            return;
        }
        var workspace = Path.Combine(Path.GetTempPath(), "gearwin-version-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workspace);
        try
        {
            var game = Game with { InstallDir = Directory.CreateDirectory(Path.Combine(workspace, "Game")).FullName };
            var active = Directory.CreateDirectory(Path.Combine(game.InstallDir, "Mods")).FullName;
            var disabled = Directory.CreateDirectory(Path.Combine(game.InstallDir, "Disabled")).FullName;
            var registry = Directory.CreateDirectory(Path.Combine(workspace, "Registry")).FullName;
            var zip = Path.Combine(workspace, "mod.zip");
            using (var stream = File.Create(zip))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            using (var output = archive.CreateEntry("mod.dat").Open()) output.WriteByte(42);
            var next = ModLifecycleReceipt.InstallRegistered(game, active, disabled, registry, "next", zip,
                declaredVersion: new("example", "2.0.0"));
            Assert.True(next.State.Matches);
            var nextReceipt = ModLifecycleReceipt.Read(registry, next.ReceiptPath);
            Assert.Equal(ModLifecycleReceipt.Location.Disabled,
                ModLifecycleReceipt.SetEnabled(game, active, disabled, nextReceipt, false).State);
            var old = ModLifecycleReceipt.InstallRegistered(game, active, disabled, registry, "old", zip,
                declaredVersion: new("example", "1.0.0"));
            Assert.True(old.State.Matches);
            var a = Path.GetFileNameWithoutExtension(old.ReceiptPath);
            var b = Path.GetFileNameWithoutExtension(next.ReceiptPath);
            Assert.True(ModVersionSwitch.Switch(game, active, disabled, registry, a, b).Matches);
            Assert.True(Directory.Exists(Path.Combine(active, "next")));
            Assert.True(Directory.Exists(Path.Combine(disabled, "old")));
            Assert.False(Directory.Exists(Path.Combine(active, "old")));
            Assert.True(ModVersionSwitch.Switch(game, active, disabled, registry, b, a).Matches);
            Assert.True(Directory.Exists(Path.Combine(active, "old")));
            Assert.True(Directory.Exists(Path.Combine(disabled, "next")));
            File.WriteAllText(Path.Combine(disabled, "next", "extra.dat"), "unexpected");
            Assert.Throws<IOException>(() => ModVersionSwitch.Switch(game, active, disabled, registry, a, b));
            Assert.True(Directory.Exists(Path.Combine(active, "old")));
        }
        finally { Directory.Delete(workspace, recursive: true); }
    }
}
