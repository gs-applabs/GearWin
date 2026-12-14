using GearWin.Migration;
using Xunit;

namespace GearWin.Migration.Tests;

public sealed class ProtonSavesTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("gearwin-proton-").FullName;
    private string Recovered => Path.Combine(_root, "recovered");
    private string SteamApps => Path.Combine(_root, "steamapps");
    private string User => Path.Combine(SteamApps, "compatdata", "620", "pfx", "drive_c", "users", "steamuser");

    public ProtonSavesTests()
    {
        Directory.CreateDirectory(User);
        File.WriteAllText(Path.Combine(SteamApps, "appmanifest_620.acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"620\"\n\t\"name\"\t\t\"Sample Game\"\n}\n");
        Write(Path.Combine(Recovered, "My Games", "Sample", "slot1.sav"), "one");
        Write(Path.Combine(Recovered, "My Games", "Sample", "deep", "slot2.sav"), "two");
        Write(Path.Combine(Recovered, "My Games", "Other", "other.sav"), "x");
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void PrefixesAreListedWithTheGameName() =>
        Assert.Equal(new ProtonPrefix(620, "Sample Game", false, false), Assert.Single(ProtonSaves.List(SteamApps)));

    [Fact]
    public void OnlyTheNamedGameGetsItsMissingFilesAndNothingIsReplaced()
    {
        var target = Path.Combine(User, "Documents", "My Games", "Sample");
        Write(Path.Combine(target, "slot1.sav"), "newer");

        var preview = ProtonSaves.Transfer(Recovered, SteamApps, 620, "My Games/Sample", copy: false);
        Assert.True(preview.Ready, preview.Problem);
        Assert.Equal((1, 0, 1, 0), (preview.Missing, preview.Same, preview.Different, preview.Copied));
        Assert.False(File.Exists(Path.Combine(target, "deep", "slot2.sav")));

        var done = ProtonSaves.Transfer(Recovered, SteamApps, 620, "My Games/Sample", copy: true);
        Assert.Equal((1, 0), (done.Copied, done.Failed));
        Assert.Equal("two", File.ReadAllText(Path.Combine(target, "deep", "slot2.sav")));
        Assert.Equal("newer", File.ReadAllText(Path.Combine(target, "slot1.sav")));
        Assert.False(Directory.Exists(Path.Combine(User, "Documents", "My Games", "Other")));
    }

    [Theory]
    [InlineData("My Games")]
    [InlineData("Documents/Sample")]
    [InlineData("My Games/../Other")]
    [InlineData("My Games/Missing")]
    public void UnclearOrEscapingGameFoldersAreRefused(string game) =>
        Assert.False(ProtonSaves.Transfer(Recovered, SteamApps, 620, game, copy: true).Ready);

    [Fact]
    public void AGameWithoutAPrefixIsRefused() =>
        Assert.Contains("Start the game once", ProtonSaves.Transfer(Recovered, SteamApps, 730, "My Games/Sample", copy: true).Problem);
}
