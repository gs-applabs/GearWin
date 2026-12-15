using System;
using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ModRegistryCatalogTests
{
    private static readonly GameEntry Game = new("Steam", "42", "Game", @"C:\Games\Game", 0,
        null, false, null, null, null);
    private static ModLifecycleReceipt.Receipt Make(string name, string active = @"C:\Games\Game\Mods",
        string disabled = @"C:\Games\Game\Disabled") =>
        ModLifecycleReceipt.Create(Game, active, disabled, name,
            new(new[] { new ModInstallTransaction.FileEvidence("a.dat", 5, new string('A', 64)) }, 5));

    [Fact]
    public void RegistryIdentityIncludesProviderIdAndInstallationPath()
    {
        var receipt = Make("Example");
        Assert.True(ModRegistryCatalog.MatchesGame(Game, receipt));
        Assert.False(ModRegistryCatalog.MatchesGame(Game with { Launcher = "EA" }, receipt));
        Assert.False(ModRegistryCatalog.MatchesGame(Game with { Id = "43" }, receipt));
        Assert.False(ModRegistryCatalog.MatchesGame(Game with { InstallDir = @"D:\Games\Game" }, receipt));
        Assert.True(ModRegistryCatalog.MatchesGame(Game with { InstallDir = @"c:\games\game\" }, receipt));
    }

    [Fact]
    public void DuplicateDestinationsAreFlaggedAcrossActiveAndDisabledRoots()
    {
        var first = Make("Example");
        var second = Make("example", @"C:\Games\Game\Disabled", @"C:\Games\Game\Other");
        var unique = Make("Unique");
        var rows = ModRegistryCatalog.Summarize(new[] { ("1", first), ("2", second), ("3", unique) });
        Assert.Equal(3, rows.Count);
        Assert.Equal(2, rows.Count(x => x.Duplicate));
        Assert.False(rows.Single(x => x.ReceiptId == "3").Duplicate);
        Assert.Equal(5L, rows[0].Bytes);
        Assert.Equal(1, rows[0].Files);
    }

    [Fact]
    public void SameNameInSeparateRootsIsNotAutomaticallyADuplicate()
    {
        var rows = ModRegistryCatalog.Summarize(new[]
        {
            ("1", Make("Example")),
            ("2", Make("Example", @"C:\Games\Game\OtherMods", @"C:\Games\Game\OtherDisabled"))
        });
        Assert.All(rows, x => Assert.False(x.Duplicate));
    }
}
