using System;
using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class RegistryGameAdmissionTests
{
    private const string Root = @"C:\Games\Example";
    private static GameEntry? Gog(string? exe, string? root = Root, bool exists = true) =>
        GameLibraryService.ParseRegistryGame("GOG", "42", root, "Example", exe, "1.0", _ => exists, _ => true);

    [Fact]
    public void LocalGameAndContainedExecutableAreAdmitted()
    {
        var row = Assert.IsType<GameEntry>(Gog(@"bin\game.exe"));
        Assert.Equal(Path.Combine(Root, @"bin\game.exe"), row.LaunchTarget);
        Assert.Equal("1.0", row.Metadata?.Version);
        Assert.Null(row.UninstallTarget);
    }

    [Theory]
    [InlineData(@"..\other.exe")]
    [InlineData(@"C:\Other\game.exe")]
    [InlineData(@"C:game.exe")]
    [InlineData(@"\\server\share\game.exe")]
    [InlineData("game.exe --arg")]
    [InlineData("script.cmd")]
    [InlineData("https://example.org/game.exe")]
    public void InvalidExecutableDoesNotHideOtherwiseInstalledGame(string exe)
        => Assert.Null(Assert.IsType<GameEntry>(Gog(exe)).LaunchTarget);

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"\\server\share\Game")]
    [InlineData("relative")]
    public void RejectsNonLocalOrRootInstallation(string root)
        => Assert.Null(Gog("game.exe", root));

    [Fact]
    public void RequiresExistingDirectoryAndFileEvidence()
    {
        Assert.Null(Gog("game.exe", exists: false));
        var row = GameLibraryService.ParseRegistryGame("GOG", "42", Root, "Example", "game.exe", null,
            _ => true, _ => false);
        Assert.Null(Assert.IsType<GameEntry>(row).LaunchTarget);
    }

    [Theory]
    [InlineData("42", "uplay://launch/42/0")]
    [InlineData("0", null)]
    [InlineData("42/other", null)]
    [InlineData("42?x=1", null)]
    public void UbisoftLaunchRequiresNumericProviderIdentity(string id, string? expected)
    {
        var row = GameLibraryService.ParseRegistryGame("Ubisoft", id, Root, null, null, null, _ => true, _ => false);
        Assert.Equal(expected, Assert.IsType<GameEntry>(row).LaunchTarget);
    }
}
