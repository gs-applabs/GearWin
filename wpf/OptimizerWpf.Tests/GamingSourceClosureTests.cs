using System;
using System.IO;
using System.Linq;
using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests;

public sealed class GamingSourceClosureTests
{
    [Theory]
    [InlineData("\"AppState\" { \"appid\" \"42\" \"name\" \"Game\"")]
    [InlineData("\"AppState\" { \"appid\" \"42\" \"appid\" \"43\" \"name\" \"Game\" }")]
    [InlineData("\"AppState\" { \"appid\" \"42\" \"name\" \"Game }")]
    [InlineData("\"AppState\" { \"appid\" \"42\" \"name\" \"Game\" } }")]
    public void SteamDoesNotAcceptTruncatedOrAmbiguousRecords(string text)
    {
        Assert.Null(GameLibraryService.ParseSteamManifest(text, @"C:\Steam"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("42/evil")]
    [InlineData("4294967296")]
    public void SteamManifestDoesNotCreateCommandsFromInvalidIds(string id)
    {
        var text = $"\"AppState\" {{ \"appid\" \"{id}\" \"name\" \"Game\" \"installdir\" \"Game\" }}";
        Assert.Null(GameLibraryService.ParseSteamManifest(text, @"C:\Steam"));
    }

    [Theory]
    [InlineData("../other")]
    [InlineData("a/b")]
    [InlineData("CON")]
    [InlineData("a.")]
    public void SteamInstallationFolderMustBeOneOrdinaryName(string folder)
    {
        var text = $"\"AppState\" {{ \"appid\" \"42\" \"name\" \"Game\" \"installdir\" \"{folder}\" }}";
        Assert.Null(GameLibraryService.ParseSteamManifest(text, @"C:\Steam"));
    }

    [Theory]
    [InlineData(true,false,false,0,0,false,"Games_Scanning",false)]
    [InlineData(false,true,false,0,0,false,"Adv_OpNotConfirmed",false)]
    [InlineData(false,false,false,0,0,false,"Games_LocalLibraryHint",false)]
    [InlineData(false,false,true,0,0,false,"Games_NoGames",false)]
    [InlineData(false,false,true,0,0,true,"Adv_OpNotConfirmed",false)]
    [InlineData(false,false,true,5,0,false,"Games_NoFilterMatches",true)]
    [InlineData(false,false,true,5,2,false,"",false)]
    public void LibraryEmptyStatesDoNotConfuseFiltersWithMissingGames(bool scanning,bool failed,bool observed,int all,int shown,bool partial,string key,bool reset)
    {
        Assert.Equal((key,reset), GamesMediaView.LibraryEmptyState(scanning,failed,observed,all,shown,partial));
    }

    [Fact]
    public void ProviderCountsKeepUnknownAndPartialEvidenceDistinct()
    {
        var unknown = GameLibraryService.ProviderCounts(null);
        Assert.Equal(6, unknown.Count);
        Assert.All(unknown, row => Assert.Null(row.Records));
        var game = new GameEntry("Steam", "42", "Game", "", 0, null, false, null, null, null);
        var snapshot = new GameLibraryService.LibraryScan(new[] { game, game with { Launcher = "Epic" } }, new[] { "Steam", "Xbox" });
        var rows = GameLibraryService.ProviderCounts(snapshot);
        Assert.Equal(new GameLibraryService.ProviderEvidence("Steam", 1, true), rows[0]);
        Assert.Equal(new GameLibraryService.ProviderEvidence("Epic", 1, false), rows[1]);
        Assert.Equal(new GameLibraryService.ProviderEvidence("GOG", 0, false), rows[2]);
        Assert.Equal(new GameLibraryService.ProviderEvidence("Xbox", 0, true), rows[5]);
    }

    [Fact]
    public void LibraryPresentationKeysExistInEveryLanguage()
    {
        foreach (var catalog in LanguageService.AllTranslations.Values)
            foreach (var key in new[] { "Games_LocalLibraryHint", "Games_NoFilterMatches", "Games_ClearFilters", "Games_ProviderInventory", "Games_ProviderPartial" })
                Assert.False(string.IsNullOrWhiteSpace(catalog[key]));
    }

    [Fact]
    public void SteamLibrariesAcceptOldAndNewLocalRecordsButRejectNetworkPaths()
    {
        const string vdf = """
            "libraryfolders" {
              "0" "C:\\Steam"
              "1" { "path" "D:\\Library" }
              "2" { "path" "\\\\server\\share" }
            }
            """;
        Assert.Equal(new[] { @"C:\Steam", @"D:\Library" }, GameLibraryService.ParseSteamLibraryPaths(vdf));
    }

    [Fact]
    public void SteamActionsRequireExactProviderAndIdentity()
    {
        var game = new GameEntry("Steam", "42", "Game", @"C:\Games\Game", 0, null, false,
            "steam://rungameid/42", "steam://uninstall/42", "steam://validate/42");
        Assert.Equal("steam://uninstall/42", GameLibraryService.SteamRecordedAction(game, "uninstall"));
        Assert.Null(GameLibraryService.SteamRecordedAction(game with { UninstallTarget = "steam://uninstall/43" }, "uninstall"));
        Assert.Null(GameLibraryService.SteamRecordedAction(game with { Launcher = "EA" }, "verify"));
        Assert.Null(GameLibraryService.SteamRecordedAction(game with { LaunchTarget = "https://example.com" }, "play"));
    }

    [Fact]
    public void GameSortingKeepsFavoritesFirstAndUnknownValuesLast()
    {
        var first = new GameEntry("Steam", "42", "First", "", 0, null, false, null, null, null);
        var second = first with { Id = "43", Name = "Second", SizeBytes = 100, UpdatePending = true, LastPlayed = new DateTime(2026, 1, 1) };
        var third = first with { Id = "44", Name = "Third", SizeBytes = 200, LastPlayed = new DateTime(2026, 2, 1) };
        var entries = new[] { first, second, third };
        Assert.Equal(new[] { first, third, second }, GameLibraryService.FilterLibrary(entries, new[] { "Steam:42" },
            "", "", false, sort: GameLibraryService.LibrarySort.ReportedSize));
        Assert.Equal(new[] { third, second, first }, GameLibraryService.FilterLibrary(entries, null,
            "", "", false, sort: GameLibraryService.LibrarySort.LastPlayed));
        Assert.Equal(new[] { second }, GameLibraryService.FilterLibrary(entries, null, "", "", false, onlyUpdates: true));
    }

    [Fact]
    public void ReportedSizeNeverOverflowsOrTreatsUnknownAsMeasuredZero()
    {
        var game = new GameEntry("Steam", "42", "Game", "", long.MaxValue, null, false, null, null, null);
        var size = GameLibraryService.SummarizeSize(new[] { game, game with { SizeBytes = 5 }, game with { SizeBytes = 0 } });
        Assert.Equal(long.MaxValue, size.ReportedBytes);
        Assert.True(size.Overflow);
        Assert.Equal(1, size.UnknownCount);
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    public void ExportRequiresOwnedSnapshotAndNoConcurrentOperation(bool same, bool scanning, bool exporting, bool expected)
    {
        var snapshot = new GameLibraryService.LibraryScan(Array.Empty<GameEntry>(), Array.Empty<string>());
        var other = new GameLibraryService.LibraryScan(Array.Empty<GameEntry>(), Array.Empty<string>());
        Assert.Equal(expected, GameLibraryExport.CanExport(snapshot, same ? snapshot : other, scanning, exporting));
        Assert.False(GameLibraryExport.CanExport(null, null, scanning, exporting));
    }

    [Fact]
    public void UserOrganizationIsProviderScopedAndCanBeClearedWithoutChangingOtherEntries()
    {
        var steam = new GameEntry("Steam", "42", "Game", "", 0, null, false, null, null, null);
        var epic = steam with { Launcher = "Epic" };
        Assert.True(GameOrganizationService.TryUpdate(null, steam, new(" RPG ", "Series A", "Weekend"), out var first));
        Assert.Equal("RPG", GameOrganizationService.Get(steam, first).Category);
        Assert.True(GameOrganizationService.Matches(steam, first, "weekend"));
        Assert.False(GameOrganizationService.Matches(epic, first, "weekend"));
        Assert.True(GameOrganizationService.TryUpdate(first, epic, new("Action", "", ""), out var second));
        Assert.True(GameOrganizationService.TryUpdate(second, steam, new("", "", ""), out var cleared));
        Assert.Single(cleared);
        Assert.Equal("Action", GameOrganizationService.Get(epic, cleared).Category);
        Assert.Equal("", GameOrganizationService.Get(steam, cleared).Category);
        Assert.Equal(2, second.Count);
    }

    [Fact]
    public void UserOrganizationRejectsInvalidIdentityAndUnboundedLabels()
    {
        var game = new GameEntry("Steam", "42", "Game", "", 0, null, false, null, null, null);
        Assert.False(GameOrganizationService.TryUpdate(null, game, new(new string('x', 65), "", ""), out _));
        Assert.False(GameOrganizationService.TryUpdate(null, game, new("a\nb", "", ""), out _));
        Assert.False(GameOrganizationService.TryUpdate(null, game with { Launcher = "Unknown" }, new("RPG", "", ""), out _));
    }

    [Fact]
    public void GameOrganizationLabelsAreAvailableInAllRegisteredLanguages()
    {
        foreach (var catalog in LanguageService.AllTranslations.Values)
            foreach (var key in new[] { "GameOrg_Title", "GameOrg_Category", "GameOrg_Series", "GameOrg_Collection", "GameOrg_Save", "GameOrg_Filter" })
                Assert.False(string.IsNullOrWhiteSpace(catalog[key]));
    }

    [Fact]
    public void LibraryExportIncludesOnlyConsentedProviderScopedOrganization()
    {
        var root = Directory.CreateTempSubdirectory("gw-library-report-").FullName;
        try
        {
            var steam = new GameEntry("Steam", "42", "Game", @"C:\Private\Game", 0, null, false, "steam://rungameid/42", null, null);
            var epic = steam with { Launcher = "Epic" };
            Assert.True(GameOrganizationService.TryUpdate(null, steam, new("RPG", "Series", "Weekend"), out var org));
            var plain = Path.Combine(root, "plain.json");
            var organized = Path.Combine(root, "organized.json");
            GameLibraryExport.Save(plain, new[] { steam, epic }, Array.Empty<string>(), default);
            GameLibraryExport.Save(organized, new[] { steam, epic }, Array.Empty<string>(), default, org);
            var plainText = File.ReadAllText(plain);
            var text = File.ReadAllText(organized);
            Assert.DoesNotContain("Weekend", plainText);
            Assert.DoesNotContain("Private", text);
            Assert.DoesNotContain("steam://", text);
            using var json = System.Text.Json.JsonDocument.Parse(text);
            var rows = json.RootElement.GetProperty("games");
            Assert.Equal("Weekend", rows[0].GetProperty("userOrganization").GetProperty("collection").GetString());
            Assert.Equal(System.Text.Json.JsonValueKind.Null, rows[1].GetProperty("userOrganization").ValueKind);
            Assert.Throws<IOException>(() => GameLibraryExport.Save(organized, new[] { steam }, Array.Empty<string>(), default));
            Assert.Equal(text, File.ReadAllText(organized));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void BoundedJsonWriterDoesNotPublishOversizedPayload()
    {
        var root = Directory.CreateTempSubdirectory("gw-report-limit-").FullName;
        try
        {
            Assert.Throws<InvalidDataException>(() => LocalJsonReport.Save(Path.Combine(root, "report.json"),
                new { value = new string('x', 100) }, default, maxBytes: 32));
            Assert.Empty(Directory.GetFiles(root));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void DetailPageMapsOnlyVisibleRowsAndCanReachEveryRetainedRecord()
    {
        var page = new GameDetailPage<int>();
        int projected = 0;
        page.Reset(Enumerable.Range(1, 45).ToArray(), value => { projected++; return value; });
        Assert.Equal(20, projected);
        Assert.Equal(3, page.PageCount);
        Assert.Equal("1 / 3", page.PageText);
        Assert.False(page.CanPrevious);
        page.Move(1);
        Assert.Equal(21, page.Rows[0]);
        Assert.Equal(40, projected);
        page.Move(1);
        Assert.Equal(new[] { 41, 42, 43, 44, 45 }, page.Rows);
        Assert.False(page.CanNext);
        page.Move(1);
        Assert.Equal(45, projected);
        page.Clear();
        Assert.Empty(page.Rows);
        Assert.False(page.HasPages);
    }
}
