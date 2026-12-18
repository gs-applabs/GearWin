using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ModLifecycleReceiptTests
{
    private static readonly GameEntry Game = new("Steam", "42", "Game", @"C:\Games\Game", 0,
        null, false, null, null, null);
    private static readonly string Hash = Convert.ToHexString(SHA256.HashData(new byte[] { 42 }));
    private static ModLifecycleReceipt.Receipt Make() => ModLifecycleReceipt.Create(Game,
        @"C:\Games\Game\Mods", @"C:\Games\Game\DisabledMods", "Example",
        new(new[] { new ModInstallTransaction.FileEvidence("assets/item.dat", 1, Hash) }, 1));

    [Fact]
    public void ReceiptRoundTripPreservesIdentityPathsAndHashes()
    {
        var original = Make();
        var parsed = ModLifecycleReceipt.Parse(ModLifecycleReceipt.Serialize(original));
        Assert.Equal("Steam:42", parsed.ProviderKey);
        Assert.Equal(original.GameRoot, parsed.GameRoot);
        Assert.Equal(original.ActiveRoot, parsed.ActiveRoot);
        Assert.Equal(original.DisabledRoot, parsed.DisabledRoot);
        Assert.Equal(original.PackageName, parsed.PackageName);
        Assert.Equal(original.Files.Single(), parsed.Files.Single());
    }

    [Fact]
    public void DeclaredVersionSurvivesRoundTripWithoutChangingLegacySchema()
    {
        var old = Make();
        Assert.Null(ModLifecycleReceipt.Parse(ModLifecycleReceipt.Serialize(old)).DeclaredVersion);
        var tagged = old with { DeclaredVersion = new("example", "1.2.3-beta.1") };
        var parsed = ModLifecycleReceipt.Parse(ModLifecycleReceipt.Serialize(tagged));
        Assert.Equal(1, parsed.Schema);
        Assert.Equal(tagged.DeclaredVersion, parsed.DeclaredVersion);
        Assert.Equal(old.Files.Single(), parsed.Files.Single());
        var row = Assert.Single(ModRegistryCatalog.Summarize(new[] { ("id", parsed) }));
        Assert.Equal(tagged.DeclaredVersion, row.DeclaredVersion);
    }

    [Theory]
    [InlineData("", "1.2.3")]
    [InlineData("example", "unknown")]
    [InlineData("other/id", "1.2.3")]
    public void InvalidDeclaredVersionCannotBeSaved(string id, string version)
    {
        var receipt = Make() with { DeclaredVersion = new(id, version) };
        Assert.Throws<InvalidDataException>(() => ModLifecycleReceipt.Serialize(receipt));
    }

    [Theory]
    [InlineData(@"C:\Games\Game\Mods")]
    [InlineData(@"C:\Games\Game\Mods\Hidden")]
    [InlineData(@"C:\Games\Game")]
    [InlineData(@"C:\OtherGame\DisabledMods")]
    public void RejectsSharedNestedOrExternalDisabledRoot(string root)
    {
        Assert.Throws<InvalidDataException>(() => ModLifecycleReceipt.Validate(Make() with { DisabledRoot = root }));
    }

    [Theory]
    [InlineData("../outside.dat")]
    [InlineData("C:/outside.dat")]
    [InlineData("assets/NUL.txt")]
    public void RejectsUnsafeReceiptPaths(string path)
    {
        var receipt = Make();
        Assert.Throws<InvalidDataException>(() => ModLifecycleReceipt.Validate(receipt with
        { Files = new[] { receipt.Files[0] with { RelativePath = path } } }));
    }

    [Fact]
    public void RejectsDuplicatesInvalidHashAndUnsupportedSchema()
    {
        var receipt = Make();
        Assert.Throws<InvalidDataException>(() => ModLifecycleReceipt.Validate(receipt with
        { Files = new[] { receipt.Files[0], receipt.Files[0] with { RelativePath = "ASSETS/ITEM.DAT" } } }));
        Assert.Throws<InvalidDataException>(() => ModLifecycleReceipt.Validate(receipt with
        { Files = new[] { receipt.Files[0] with { Sha256 = "bad" } } }));
        Assert.Throws<InvalidDataException>(() => ModLifecycleReceipt.Validate(receipt with { Schema = 2 }));
    }

    [Fact]
    public void RejectsFileDirectoryCollision()
    {
        var receipt = Make();
        Assert.Throws<InvalidDataException>(() => ModLifecycleReceipt.Validate(receipt with
        { Files = new[] { receipt.Files[0], receipt.Files[0] with { RelativePath = "assets" } } }));
    }

    [Fact]
    public void MismatchedProviderCannotInspectOrMove()
    {
        var receipt = Make();
        var state = ModLifecycleReceipt.Inspect(Game with { Launcher = "EA" },
            receipt.ActiveRoot, receipt.DisabledRoot, receipt);
        Assert.Equal(ModLifecycleReceipt.Location.Unavailable, state.State);
        Assert.False(state.Matches);
    }

    [Fact]
    public void NonAdminIsolatedLifecycleRoundTrip()
    {
        // This fixture does not establish native acceptance when the runner is elevated.
        if (!ModInstallTransaction.IsNonAdminWindowsUser())
        {
            Assert.Throws<UnauthorizedAccessException>(() =>
                ModLifecycleReceipt.AcquireRegistryLock(@"C:\Registry", @"C:\Games\Game"));
            return;
        }

        var workspace = Path.Combine(Path.GetTempPath(), "gearwin-mod-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workspace);
        try
        {
            var gameRoot = Directory.CreateDirectory(Path.Combine(workspace, "Game")).FullName;
            var active = Directory.CreateDirectory(Path.Combine(gameRoot, "Mods")).FullName;
            var disabled = Directory.CreateDirectory(Path.Combine(gameRoot, "Disabled")).FullName;
            var registry = Directory.CreateDirectory(Path.Combine(workspace, "Registry")).FullName;
            var game = Game with { InstallDir = gameRoot };
            var original = Path.Combine(gameRoot, "base.dat");
            File.WriteAllText(original, "original");
            var zip = Path.Combine(workspace, "mod.zip");
            using (var stream = File.Create(zip))
            using (var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create))
            using (var output = archive.CreateEntry("assets/item.dat").Open())
                output.WriteByte(42);
            var installed = ModLifecycleReceipt.InstallRegistered(game, active, disabled, registry, "Example", zip);
            Assert.True(installed.State.Matches);
            Assert.Equal(ModLifecycleReceipt.Location.Active, installed.State.State);
            var receipt = ModLifecycleReceipt.Read(registry, installed.ReceiptPath);
            Assert.Throws<IOException>(() =>
                ModLifecycleReceipt.InstallRegistered(game, active, disabled, registry, "Example", zip));
            using (ModLifecycleReceipt.AcquireRegistryLock(registry, gameRoot))
                Assert.Throws<IOException>(() => ModLifecycleReceipt.AcquireRegistryLock(registry, gameRoot));
            var moved = ModLifecycleReceipt.SetEnabled(game, active, disabled, receipt, false);
            Assert.True(moved.Matches);
            Assert.Equal(ModLifecycleReceipt.Location.Disabled, moved.State);
            Assert.False(Directory.Exists(Path.Combine(active, "Example")));
            var restored = ModLifecycleReceipt.SetEnabled(game, active, disabled, receipt, true);
            Assert.True(restored.Matches);
            Assert.Equal(ModLifecycleReceipt.Location.Active, restored.State);
            File.WriteAllText(Path.Combine(active, "Example", "assets", "extra.dat"), "unexpected");
            Assert.Throws<IOException>(() =>
                ModLifecycleReceipt.SetEnabled(game, active, disabled, receipt, false));
            Assert.Equal("original", File.ReadAllText(original));
        }
        finally
        {
            Directory.Delete(workspace, recursive: true);
        }
    }

    [Fact]
    public void ElevatedProcessCannotWriteOrMove()
    {
        if (ModInstallTransaction.IsNonAdminWindowsUser()) return;
        var receipt = Make();
        Assert.Throws<UnauthorizedAccessException>(() => ModLifecycleReceipt.SaveNew(receipt, @"C:\Registry"));
        Assert.Throws<UnauthorizedAccessException>(() => ModLifecycleReceipt.SetEnabled(Game,
            receipt.ActiveRoot, receipt.DisabledRoot, receipt, false));
        Assert.Throws<UnauthorizedAccessException>(() => ModLifecycleReceipt.InstallRegistered(Game,
            receipt.ActiveRoot, receipt.DisabledRoot, @"C:\Registry", "Example", @"C:\mod.zip"));
    }
}
