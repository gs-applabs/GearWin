using System.IO;
using System;
using System.Collections.Generic;
using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// 6.1.0 - νέες καρτέλες Παιχνίδια / Πολυμέσα: καθαρή λογική (parsers, registry value builders, ορίσματα ffmpeg).
public class GameLibraryServiceTests
{
    [Fact]
    public void DetailedProviderScanRetainsPartialRowsAndDoesNotHideFailedLaunchers()
    {
        var steam = new GameEntry("Steam", "42", "Steam title", "", 0, null, false, null, null, null);
        var ea = steam with { Launcher = "EA", Name = "EA title" };
        IEnumerable<GameEntry> InterruptedSteam(Action incomplete)
        {
            yield return steam;
            throw new IOException("fixture");
        }
        var result = GameLibraryService.CollectProviders(
            new (string, Func<Action, IEnumerable<GameEntry>>)[] {
                ("Steam", InterruptedSteam),
                ("EA", incomplete => { incomplete(); incomplete(); return new[] { ea }; }),
                ("GOG", _ => Array.Empty<GameEntry>())
            });
        Assert.False(result.Complete);
        Assert.Equal(new[] { "EA", "Steam" }, result.IncompleteProviders);
        Assert.Contains(steam, result.Games);
        Assert.Contains(ea, result.Games);
        var empty = GameLibraryService.CollectProviders(new (string, Func<Action, IEnumerable<GameEntry>>)[] {
            ("Xbox", _ => Array.Empty<GameEntry>())
        });
        Assert.True(empty.Complete);
        Assert.Empty(empty.Games);
    }

    [Fact]
    public void PresentEventHistoryIsBoundedAndUsesGapsInsteadOfZeroOrPercentageClipping()
    {
        var history = new OptimizerWpf.Views.HardwareUsageHistory();
        Assert.Equal(60d, history.EventRateMaximum);
        history.Push(144, eventRate: true);
        history.Push(null, eventRate: true);
        history.Push(0, eventRate: true);
        Assert.Equal(new int?[] { 144, null, null }, history.Samples);
        Assert.Equal(150d, history.EventRateMaximum);
        for (int i = 0; i < OptimizerWpf.Views.HardwareUsageHistory.Capacity; i++) history.Push(30, eventRate: true);
        Assert.Equal(OptimizerWpf.Views.HardwareUsageHistory.Capacity, history.Count);
        Assert.Equal(60d, history.EventRateMaximum);
        history.Clear();
        Assert.Empty(history.Samples);
    }

    [Fact]
    public void FavoriteIdentityKeepsStoreEditionsSeparateAndFilterIsBounded()
    {
        var steam = new GameEntry("Steam", "42", "Same game", "", 0, null, false, null, null, null);
        var epic = steam with { Launcher = "Epic" };
        Assert.NotEqual(GameLibraryService.FavoriteKey(steam), GameLibraryService.FavoriteKey(epic));
        Assert.Null(GameLibraryService.FavoriteKey(steam with { Id = "" }));
        Assert.Null(GameLibraryService.FavoriteKey(steam with { Id = "bad\nkey" }));
        Assert.Equal(new[] { epic }, GameLibraryService.FilterLibrary(new[] { steam, epic },
            new[] { "Epic:42" }, "", "", true));
        Assert.Equal(epic, GameLibraryService.FilterLibrary(new[] { steam, epic },
            new[] { "Epic:42" }, "", "", false)[0]);
        Assert.Empty(GameLibraryService.FilterLibrary(new[] { steam, epic }, new[] { "Epic:42" }, "Steam", "", true));
        Assert.Equal(24, GameLibraryService.LibraryPageSize);
    }

    [Fact]
    public void LocalCoverRejectsInvalidIdsAndDoesNotRequireNetwork()
    {
        var game = new GameEntry("Steam", "../42", "Game", "", 0, null, false, null, null, null);
        Assert.Null(GameLibraryService.FindLocalSteamCover(@"C:\\Steam", game));
        Assert.Null(GameLibraryService.FindLocalSteamCover(null, game with { Id = "42" }));
        Assert.Null(GameLibraryService.FindLocalSteamCover(@"C:\\Steam", game with { Launcher = "Epic", Id = "42" }));
    }

    [Fact]
    public void EpicPreviewLastInstallationRecordWinsAndLegacyIsDeduplicated()
    {
        const string data = """
            {"version":1,"entries":0}
            {"installationId":"a","artifactId":"GameA","complete":true,"platform":"Windows","dir":"C:\\Games\\A","namespace":"ns","itemId":"item"}
            {"installationId":"a","artifactId":"GameA","complete":false,"platform":"Windows","dir":"C:\\Games\\A"}
            {"installationId":"b","artifactId":"GameB","complete":true,"platform":"Windows","dir":"C:\\Games\\B","namespace":"ns","itemId":"item"}
            {"installationId":"c","artifactId":"GameC","complete":true,"platform":"Linux","dir":"C:\\Games\\C"}
            {"broken":
            """;
        var parsed = GameLibraryService.ParseEpicPreview(data);
        Assert.Equal(3, parsed.Count);
        var legacy = new[] {
            new GameEntry("Epic", "GameA", "A", @"C:\Games\A", 42, null, false, null, null, null),
            new GameEntry("Epic", "GameB", "Friendly B", @"C:\Games\B", 43, null, false, null, null, null),
            new GameEntry("Epic", "Legacy", "Old", @"C:\Games\Old", 44, null, false, null, null, null)
        };
        var rows = GameLibraryService.MergeEpicInstallations(legacy, parsed, _ => true);
        Assert.Equal(2, rows.Count);
        var b = Assert.Single(rows.Where(g => g.Id == "GameB"));
        Assert.Equal("Friendly B", b.Name);
        Assert.Equal("com.epicgames.launcher://apps/ns%3Aitem%3AGameB?action=launch&silent=true", b.LaunchTarget);
        Assert.DoesNotContain(rows, g => g.Id == "GameA" || g.Id == "GameC");
        Assert.Single(GameLibraryService.MergeEpicInstallations(legacy, parsed, _ => false));
    }

    [Fact]
    public void EpicPreviewWithoutCatalogIdentityDoesNotInventLaunchTarget()
    {
        var row = new GameLibraryService.EpicPreviewRow("a", "GameA", @"C:\Games\A", null, null, true);
        var game = Assert.Single(GameLibraryService.MergeEpicInstallations(Array.Empty<GameEntry>(), new[] { row }, _ => true));
        Assert.Null(game.LaunchTarget);
        Assert.Equal("A", game.Name);
    }

    [Fact]
    public void CustomCoverPathAcceptsOnlyLocalImageExtensions()
    {
        Assert.True(GameLibraryService.IsCoverPath(@"C:\Art\cover.PNG"));
        Assert.True(GameLibraryService.IsCoverPath(@"C:\Art\cover.jpeg"));
        Assert.False(GameLibraryService.IsCoverPath("https://example.com/image.jpg"));
        Assert.False(GameLibraryService.IsCoverPath("relative.png"));
        Assert.False(GameLibraryService.IsCoverPath(@"\\server\share\cover.jpg"));
        Assert.False(GameLibraryService.IsCoverPath(@"C:\Art\cover.exe"));
        Assert.False(GameLibraryService.IsCoverPath(null));
    }

    [Theory]
    [InlineData("Steam")]
    [InlineData("Epic")]
    [InlineData("GOG")]
    [InlineData("EA")]
    [InlineData("Ubisoft")]
    [InlineData("Xbox")]
    public void LocalCoverCandidatesAreBoundedToRegisteredGameRoot(string provider)
    {
        var entry = new GameEntry(provider, "42", "Game", @"C:\Games\Title", 0, null, false, null, null, null);
        var candidates = GameLibraryService.LocalCoverCandidates(entry);
        Assert.Equal(4, candidates.Count);
        Assert.Equal(@"C:\Games\Title\cover.jpg", candidates[0]);
        Assert.All(candidates, path => Assert.True(GameLibraryService.IsCoverPath(path)));
        Assert.Empty(GameLibraryService.LocalCoverCandidates(entry with { InstallDir = @"C:\" }));
        Assert.Empty(GameLibraryService.LocalCoverCandidates(entry with { InstallDir = @"\\server\games" }));
        Assert.Empty(GameLibraryService.LocalCoverCandidates(entry with { InstallDir = "relative" }));
    }


    [Fact]
    public void ProviderGroupsPreserveEachInstallation()
    {
        var steam = new GameEntry("Steam", "42", "Same game", @"C:\Games\Steam", 100, null, true, "steam://rungameid/42", "steam://uninstall/42", null)
            { Metadata = new("acf", PlaytimeMinutes: 120) };
        var epic = new GameEntry("Epic", "artifact", "Same game", @"D:\Games\Epic", 200, null, false, null, null, null)
            { Metadata = new("item", Version: "1.2") };
        var differentEdition = steam with { Id = "43", Name = "Same game Deluxe" };
        var groups = GameLibraryService.GroupProviderChoices(new[] { steam, epic, differentEdition });
        Assert.Equal(2, groups.Count);
        Assert.Equal(new[] { steam, epic }, groups[0]);
        Assert.Equal((long?)120, groups[0][0].Metadata?.PlaytimeMinutes);
        Assert.Null(groups[0][1].Metadata?.PlaytimeMinutes);
        Assert.Equal("steam://install/42", GameLibraryService.SteamInstallTarget(steam));
        Assert.Null(GameLibraryService.SteamInstallTarget(epic));
        Assert.Equal("com.epicgames.launcher://store/library", GameLibraryService.ProviderLibraryTarget(epic));
        Assert.Null(GameLibraryService.ProviderLibraryTarget(steam));
        Assert.Null(GameLibraryService.SteamInstallTarget(steam with { Id = "42/evil" }));
    }

    [Fact]
    public void ProviderGroupsNeverMergeInstallationsOrEditionSpecificActions()
    {
        var steamC = new GameEntry("Steam", "42", "Shared Title", @"C:\\Games\\SteamOne", 100, null, false,
            "steam://rungameid/42", "steam://uninstall/42", "steam://validate/42")
            { Metadata = new("acf", BuildId: "100", PlaytimeMinutes: 45) };
        var steamD = steamC with { InstallDir = @"D:\\Games\\SteamTwo", Metadata = new("acf", BuildId: "101") };
        var epic = new GameEntry("Epic", "artifact", "Shared Title", @"E:\\Epic\\Title", 200, null, false,
            "com.epicgames.launcher://apps/ns%3Aitem%3Aartifact?action=launch&silent=true", null, null)
            { Metadata = new("item", Version: "2.0") };
        var deluxe = epic with { Name = "Shared Title Deluxe", Id = "deluxe" };

        var groups = GameLibraryService.GroupProviderChoices(new[] { steamC, steamD, epic, deluxe });
        Assert.Equal(2, groups.Count);
        Assert.Equal(new[] { steamC, steamD, epic }, groups[0]);
        Assert.Equal(new[] { deluxe }, groups[1]);
        Assert.Equal(3, groups[0].Select(x => x.InstallDir).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal("100", groups[0][0].Metadata?.BuildId);
        Assert.Equal("101", groups[0][1].Metadata?.BuildId);
        Assert.Null(groups[0][1].Metadata?.PlaytimeMinutes);
        Assert.Equal("2.0", groups[0][2].Metadata?.Version);
        Assert.Null(groups[0][2].UninstallTarget);
        Assert.Null(GameLibraryService.SteamInstallTarget(epic));
        Assert.Null(GameLibraryService.ProviderLibraryTarget(steamC));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-42")]
    [InlineData("42/evil")]
    [InlineData("42?query=1")]
    [InlineData("4294967296")]
    [InlineData("42\\n")]
    public void SteamInstallHandoffRejectsInvalidAppIds(string id)
    {
        var game = new GameEntry("Steam", id, "Game", "", 0, null, false, null, null, null);
        Assert.Null(GameLibraryService.SteamInstallTarget(game));
    }

    [Fact]
    public void EpicLibraryHandoffDoesNotBecomeAFileOperation()
    {
        var epic = new GameEntry("Epic", "artifact", "Game", @"C:\\Games\\Epic",
            0, null, false, null, null, null);
        Assert.Equal("com.epicgames.launcher://store/library", GameLibraryService.ProviderLibraryTarget(epic));
        Assert.Null(epic.UninstallTarget);
        Assert.Null(epic.VerifyTarget);
        Assert.Null(GameLibraryService.ProviderLibraryTarget(epic with { Launcher = "Unknown" }));
    }

    [Fact]
    public void EaRegistryEntryRequiresPresentLocalInstallation()
    {
        var entry = GameLibraryService.ParseEaGameRegistry("ea-game-id", @"D:\\EA Games\\Title", "Example Game",
            "1.2", _ => true);
        Assert.NotNull(entry);
        Assert.Equal("EA", entry!.Launcher);
        Assert.Equal("ea-game-id", entry.Id);
        Assert.Equal("Example Game", entry.Name);
        Assert.Equal("1.2", entry.Metadata?.Version);
        Assert.Equal("EA Games Registry", entry.Metadata?.Source);
        Assert.Null(entry.LaunchTarget);
        Assert.Null(entry.UninstallTarget);
        Assert.Null(entry.VerifyTarget);
        Assert.Null(GameLibraryService.SteamInstallTarget(entry));
        Assert.Null(GameLibraryService.ProviderLibraryTarget(entry with { Id = "" }));
        Assert.Equal("EA:ea-game-id", GameLibraryService.FavoriteKey(entry));
    }

    [Theory]
    [InlineData("C:\\\\", "Game")]
    [InlineData(@"\\\\server\\share\\game", "Game")]
    [InlineData("relative/path", "Game")]
    [InlineData("", "Game")]
    [InlineData(@"D:\\Games\\Title", "")]
    public void EaRegistryRejectsInvalidOrUnsubstantiatedRecords(string path, string name)
    {
        Assert.Null(GameLibraryService.ParseEaGameRegistry("id", path, name, null, _ => false));
    }

    [Theory]
    [InlineData("downloads", "steam://open/downloads")]
    [InlineData("library", "steam://open/games")]
    [InlineData("dlc", "https://store.steampowered.com/dlc/42/")]
    [InlineData("mods", "https://steamcommunity.com/app/42/workshop/")]
    [InlineData("dlc-help", "https://help.steampowered.com/en/faqs/view/6948-51e6-e624-8a84")]
    public void ContentActionsUseSelectedSteamAppAndFixedDestinations(string kind, string target)
    {
        var steam = new GameEntry("Steam", "42", "Game", "", 0, null, false, null, null, null);
        Assert.Equal(target, GameLibraryService.ContentManagementTarget(steam, kind));
        Assert.Null(GameLibraryService.ContentManagementTarget(steam with { Id = "42/evil" }, kind));
        Assert.Null(GameLibraryService.ContentManagementTarget(steam with { Launcher = "EA" }, kind));
        Assert.Null(GameLibraryService.ContentManagementTarget(steam, "delete"));
    }

    [Theory]
    [InlineData("EA")]
    [InlineData("Epic")]
    [InlineData("GOG")]
    [InlineData("Ubisoft")]
    [InlineData("Xbox")]
    public void OtherProvidersExposeHelpWithoutInventingContentManagement(string provider)
    {
        var game = new GameEntry(provider, "42", "Game", "", 0, null, false, null, null, null);
        Assert.StartsWith("https://", GameLibraryService.ContentManagementTarget(game, "help")!);
        Assert.Null(GameLibraryService.ContentManagementTarget(game, "mods"));
        Assert.Null(GameLibraryService.ContentManagementTarget(game, "dlc"));
        Assert.Null(GameLibraryService.ContentManagementTarget(game, "downloads"));
    }

    [Theory]
    [InlineData("EA", @"Electronic Arts\EA Desktop\EA Desktop\EADesktop.exe")]
    [InlineData("GOG", @"GOG Galaxy\GalaxyClient.exe")]
    [InlineData("Ubisoft", @"Ubisoft\Ubisoft Game Launcher\UbisoftConnect.exe")]
    public void ProviderClientCandidatesAreFixedProgramFilesPaths(string provider, string relative)
    {
        var roots = GameLibraryService.ProviderClientCandidates(provider, @"C:\Program Files", @"C:\Program Files (x86)");
        Assert.Equal(2, roots.Count);
        Assert.Equal(Path.Combine(@"C:\Program Files", relative), roots[0]);
        Assert.Equal(Path.Combine(@"C:\Program Files (x86)", relative), roots[1]);
        Assert.Empty(GameLibraryService.ProviderClientCandidates(provider, "", "relative"));
        Assert.Empty(GameLibraryService.ProviderClientCandidates("Unknown", @"C:\Program Files", ""));
    }

    [Theory]
    [InlineData("Steam", "steam://open/games")]
    [InlineData("Epic", "com.epicgames.launcher://store/library")]
    [InlineData("Xbox", "ms-windows-store://mylibrary")]
    public void ProviderHubSupportsFixedRoutesWithoutInstalledGame(string provider, string target)
    {
        Assert.Equal(target, GameLibraryService.ResolveProviderHub(provider, "", "", _ => false));
    }

    [Theory]
    [InlineData("EA")]
    [InlineData("GOG")]
    [InlineData("Ubisoft")]
    public void ProviderHubRequiresAnAdmittedLocalClientCandidate(string provider)
    {
        const string pf = @"C:\Program Files";
        const string x86 = @"C:\Program Files (x86)";
        var expected = GameLibraryService.ProviderClientCandidates(provider, pf, x86)[1];
        Assert.Equal(expected, GameLibraryService.ResolveProviderHub(provider, pf, x86, p => p == expected));
        Assert.Null(GameLibraryService.ResolveProviderHub(provider, pf, x86, _ => false));
        Assert.Null(GameLibraryService.ResolveProviderHub("Unknown", pf, x86, _ => true));
    }

    [Fact]
    public void XboxStoreRoutesAreNotSteamOrXboxSpecificInstallCommands()
    {
        var xbox = new GameEntry("Xbox", "Title", "Game", "", 0, null, false, null, null, null);
        Assert.Equal("ms-windows-store://mylibrary", GameLibraryService.ProviderLibraryTarget(xbox));
        Assert.Equal("ms-windows-store://downloadsandupdates", GameLibraryService.ContentManagementTarget(xbox, "store-updates"));
        Assert.Null(GameLibraryService.SteamInstallTarget(xbox));
        Assert.Null(GameLibraryService.ContentManagementTarget(xbox with { Launcher = "EA" }, "store-updates"));
        Assert.Null(GameLibraryService.ProviderLibraryTarget(xbox with { Id = "" }));
    }

    [Theory]
    [InlineData("EA", "provider-dlc-help", "https://help.ea.com/")]
    [InlineData("GOG", "provider-dlc-help", "https://support.gog.com/")]
    [InlineData("GOG", "provider-install-help", "https://www.gog.com/account")]
    [InlineData("Ubisoft", "provider-dlc-help", "https://www.ubisoft.com/")]
    [InlineData("Ubisoft", "provider-install-help", "https://www.ubisoft.com/")]
    [InlineData("Ubisoft", "provider-remove-help", "https://www.ubisoft.com/")]
    public void ProviderSpecificGuidanceIsScopedAndNotAnUninstallCommand(string provider, string kind, string prefix)
    {
        var game = new GameEntry(provider, "42", "Game", "", 0, null, false, null, null, null);
        Assert.StartsWith(prefix, GameLibraryService.ContentManagementTarget(game, kind)!);
        Assert.Null(GameLibraryService.ContentManagementTarget(game with { Launcher = "Epic" }, kind));
        Assert.Null(GameLibraryService.ContentManagementTarget(game with { Id = "" }, kind));
        Assert.Null(game.UninstallTarget);
    }

    [Fact]
    public void WorkshopManifestPreservesLocalEvidenceAndRejectsCrossAppRecords()
    {
        const string acf = """
            "AppWorkshop" {
              "appid" "42"
              "WorkshopItemsInstalled" {
                "1234567890" { "size" "1024" "manifest" "987" "timeupdated" "1700000000" }
                "1234567891" { "size" "-1" }
                "0" { "size" "1" }
                "bad" { "size" "1" }
              }
              "WorkshopItemDetails" { "77" { "timeupdated" "1700000000" } }
            }
            """;
        var rows = GameLibraryService.ParseWorkshopManifest(acf, "42");
        Assert.NotNull(rows);
        Assert.Equal(2, rows!.Count);
        Assert.Equal("1234567890", rows[0].Id);
        Assert.Equal((long?)1024, rows[0].Bytes);
        Assert.Equal("987", rows[0].ManifestId);
        Assert.NotNull(rows[0].Updated);
        Assert.Null(rows[1].Bytes);
        Assert.Null(GameLibraryService.ParseWorkshopManifest(acf, "43"));
        Assert.Null(GameLibraryService.ParseWorkshopManifest(acf, "42/evil"));
    }

    [Fact]
    public void WorkshopUnknownIsDistinctFromReportedEmpty()
    {
        Assert.Null(GameLibraryService.ParseWorkshopManifest("not a manifest", "42"));
        Assert.Null(GameLibraryService.ParseWorkshopManifest(
            """ "AppWorkshop" { "appid" "42" } """, "42"));
        Assert.Empty(GameLibraryService.ParseWorkshopManifest(
            """ "AppWorkshop" { "appid" "42" "WorkshopItemsInstalled" {} } """, "42")!);
    }

    [Fact]
    public void WorkshopNavigationRequiresExactSelectedProviderAndItem()
    {
        var steam = new GameEntry("Steam", "42", "Game", "", 0, null, false, null, null, null)
            { WorkshopItems = new[] { new WorkshopItem("123", 1024, "1", null) } };
        Assert.Equal("https://steamcommunity.com/sharedfiles/filedetails/?id=123",
            GameLibraryService.WorkshopItemTarget(steam, "123"));
        Assert.Null(GameLibraryService.WorkshopItemTarget(steam, "124"));
        Assert.Null(GameLibraryService.WorkshopItemTarget(steam, "123&x=1"));
        Assert.Null(GameLibraryService.WorkshopItemTarget(steam with { Launcher = "EA" }, "123"));
        Assert.Null(GameLibraryService.WorkshopItemTarget(steam with { WorkshopItems = null }, "123"));
        Assert.Null(GameLibraryService.WorkshopItemTarget(steam with { Id = "0" }, "123"));
    }

    [Fact]
    public void DlcDepotsPreserveMultipleDepotsAndRejectInvalidIds()
    {
        var game = GameLibraryService.ParseSteamManifest("""
            "AppState" {
              "appid" "42" "name" "Game" "installdir" "Game"
              "InstalledDepots" {
                "101" { "dlcappid" "55" "manifest" "987" "size" "1024" }
                "102" { "dlcappid" "55" "manifest" "bad" "size" "-1" }
                "103" { "dlcappid" "56" }
                "104" { "manifest" "1" }
                "bad" { "dlcappid" "55" }
                "105" { "dlcappid" "0" }
              }
            }
            """, @"C:\Steam")!;
        var rows = game.Metadata!.DlcDepots!;
        Assert.Equal(3, rows.Count);
        Assert.Equal(new[] { "55", "55", "56" }, rows.Select(x => x.AppId).ToArray());
        Assert.Equal("101", rows[0].DepotId);
        Assert.Equal("987", rows[0].ManifestId);
        Assert.Equal((long?)1024, rows[0].Bytes);
        Assert.Null(rows[1].ManifestId);
        Assert.Null(rows[1].Bytes);
        Assert.Equal("https://store.steampowered.com/app/55/", GameLibraryService.DlcStoreTarget(game, "55"));
        Assert.Null(GameLibraryService.DlcStoreTarget(game, "57"));
        Assert.Null(GameLibraryService.DlcStoreTarget(game, "55/evil"));
        Assert.Null(GameLibraryService.DlcStoreTarget(game with { Launcher = "EA" }, "55"));
    }

    [Fact]
    public void DlcEvidenceUnknownIsNotAnEmptyDepotSection()
    {
        var unknown = GameLibraryService.ParseSteamManifest(
            """ "AppState" { "appid" "42" "name" "Game" } """, @"C:\Steam")!;
        var empty = GameLibraryService.ParseSteamManifest(
            """ "AppState" { "appid" "42" "name" "Game" "InstalledDepots" {} } """, @"C:\Steam")!;
        Assert.Null(unknown.Metadata!.DlcDepots);
        Assert.Empty(empty.Metadata!.DlcDepots!);
        Assert.Null(GameLibraryService.DlcStoreTarget(unknown, "55"));
        Assert.Null(GameLibraryService.DlcStoreTarget(empty, "55"));
    }

    [Fact]
    public void SteamMetadataUsesActualBuildAndReportedDownload()
    {
        var game = GameLibraryService.ParseSteamManifest("""
            "AppState" {
              "appid" "42" "name" "Game" "installdir" "Game"
              "StateFlags" "6" "buildid" "101" "TargetBuildID" "102"
              "BytesToDownload" "1000" "BytesDownloaded" "250"
              "LastUpdated" "1700000000"
              "InstalledDepots" { "10" { "dlcappid" "12" } "11" { "manifest" "987" } }
            }
            """, @"C:\Steam");
        var metadata = Assert.IsType<GameInstallMetadata>(game!.Metadata);
        Assert.Equal("101", metadata.BuildId);
        Assert.Equal("102", metadata.TargetBuildId);
        Assert.Equal((long?)1000, metadata.DownloadBytes);
        Assert.Equal((long?)250, metadata.DownloadedBytes);
        Assert.Equal((int?)2, metadata.InstalledDepots);
        Assert.Equal("12", metadata.DlcDepotAppIds);
        Assert.True(metadata.UpdateKnown == true);
        Assert.NotNull(metadata.LastUpdated);
    }

    [Fact]
    public void InvalidOrUnavailableDownloadMeasurementsAreUnknown()
    {
        var game = GameLibraryService.ParseSteamManifest("""
            "AppState" { "appid" "42" "name" "Game" "StateFlags" "6" "BytesToDownload" "100" "BytesDownloaded" "101" }
            """, @"C:\Steam");
        Assert.Null(game!.Metadata!.DownloadBytes);
        Assert.Null(game.Metadata.DownloadedBytes);
        Assert.Null(game.Metadata.PlaytimeMinutes);
        Assert.Null(game.Metadata.DlcDepotAppIds);
    }

    [Fact]
    public void SteamPlaytimeUsesOnlyDeclaredAppMinutes()
    {
        var minutes = GameLibraryService.ParseSteamPlaytime("""
            "UserLocalConfigStore" { "Software" { "Valve" { "Steam" { "apps" {
                "42" { "Playtime" "125" }
                "43" { "Playtime" "0" }
                "44" { "Playtime" "-1" }
                "invalid" { "Playtime" "120" }
            } } } } }
            """);
        Assert.Equal(2, minutes.Count);
        Assert.Equal(125L, minutes["42"]);
        Assert.Equal(0L, minutes["43"]);
    }

    [Fact]
    public void EpicMetadataVersionDoesNotInventUpdateOrPlaytime()
    {
        var game = GameLibraryService.ParseEpicManifest("""
            {"DisplayName":"Game","AppName":"Artifact","AppVersionString":"1.2.3","InstallSize":300}
            """);
        Assert.Equal("1.2.3", game!.Metadata!.Version);
        Assert.Null(game.Metadata.UpdateKnown);
        Assert.Null(game.Metadata.PlaytimeMinutes);
    }

    [Fact]
    public void InventoryRejectsDriveRootAndHonorsCancellation()
    {
        var game = new GameEntry("Steam", "42", "Game", @"C:\", 0, null, false, null, null, null);
        var result = GameLibraryService.MeasureGameInventory(game, System.Threading.CancellationToken.None);
        Assert.False(result.Complete);
        Assert.Equal(0L, result.Files);
        Assert.Throws<OperationCanceledException>(() => GameLibraryService.MeasureGameInventory(game, new System.Threading.CancellationToken(true)));
    }

    private const string LibraryFolders = "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\"\n\t\t\"label\"\t\t\"\"\n\t\t\"apps\"\n\t\t{\n\t\t\t\"730\"\t\t\"123\"\n\t\t}\n\t}\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"D:\\\\SteamLibrary\"\n\t}\n}";

    [Fact]
    public void Vdf_ParsesNestedBlocksAndEscapes()
    {
        var root = GameLibraryService.ParseVdf(LibraryFolders);
        var folders = (System.Collections.Generic.Dictionary<string, object>)root["libraryfolders"];
        Assert.Equal(2, folders.Count);
        var first = (System.Collections.Generic.Dictionary<string, object>)folders["0"];
        Assert.Equal(@"C:\Program Files (x86)\Steam", first["path"]);
    }

    [Fact]
    public void Steam_LibraryPathsAreExtracted()
    {
        var paths = GameLibraryService.ParseSteamLibraryPaths(LibraryFolders);
        Assert.Equal(new[] { @"C:\Program Files (x86)\Steam", @"D:\SteamLibrary" }, paths);
    }

    private static string Acf(int flags, long toDownload = 0, string name = "Counter-Strike 2") =>
        "\"AppState\"\n{\n\t\"appid\"\t\t\"730\"\n\t\"name\"\t\t\"" + name + "\"\n\t\"StateFlags\"\t\t\"" + flags + "\"\n\t\"installdir\"\t\t\"Counter-Strike Global Offensive\"\n" +
        "\t\"LastPlayed\"\t\t\"1700000000\"\n\t\"SizeOnDisk\"\t\t\"36000000000\"\n\t\"BytesToDownload\"\t\t\"" + toDownload + "\"\n}";

    [Fact]
    public void Steam_ManifestFieldsAndLaunchUris()
    {
        var g = GameLibraryService.ParseSteamManifest(Acf(4), @"D:\SteamLibrary");
        Assert.NotNull(g);
        Assert.Equal("730", g!.Id);
        Assert.Equal("Counter-Strike 2", g.Name);
        Assert.Equal(36_000_000_000, g.SizeBytes);
        Assert.Equal(@"D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive", g.InstallDir.Replace('/', '\\'));
        Assert.Equal("steam://rungameid/730", g.LaunchTarget);
        Assert.Equal("steam://validate/730", g.VerifyTarget);
        Assert.NotNull(g.LastPlayed);
        Assert.False(g.UpdatePending);
    }

    [Theory]
    [InlineData(4, 0, false)]     // πλήρως εγκατεστημένο
    [InlineData(6, 0, true)]      // 4 + UpdateRequired(2)
    [InlineData(1026, 5000, true)]
    [InlineData(260, 0, true)]    // 4 + 0x100 (ενημέρωση σε εξέλιξη)
    [InlineData(4, 1234, false)]  // flags==4 ⇒ τα bytes εκκρεμούν από DLC/ρυθμίσεις - όχι εκκρεμής ενημέρωση
    public void Steam_UpdatePendingFollowsStateFlags(int flags, long bytes, bool expected) =>
        Assert.Equal(expected, GameLibraryService.ParseSteamManifest(Acf(flags, bytes), @"C:\S")!.UpdatePending);

    [Fact]
    public void Steam_RedistributablesAreNotGames() =>
        Assert.Null(GameLibraryService.ParseSteamManifest(Acf(4, 0, "Steamworks Common Redistributables"), @"C:\S"));

    [Fact]
    public void Steam_GarbageReturnsNull() =>
        Assert.Null(GameLibraryService.ParseSteamManifest("not vdf at all", @"C:\S"));

    [Fact]
    public void Epic_ManifestParsedWithLaunchUri()
    {
        const string json = "{\"DisplayName\":\"Fortnite\",\"AppName\":\"Fortnite\",\"InstallLocation\":\"C:\\\\Epic\\\\Fortnite\",\"InstallSize\":1000,\"CatalogNamespace\":\"fn\",\"CatalogItemId\":\"4fe7\"}";
        var g = GameLibraryService.ParseEpicManifest(json);
        Assert.NotNull(g);
        Assert.Equal("Fortnite", g!.Name);
        Assert.Equal(@"C:\Epic\Fortnite", g.InstallDir);
        Assert.Equal("com.epicgames.launcher://apps/fn%3A4fe7%3AFortnite?action=launch&silent=true", g.LaunchTarget);
    }

    [Fact]
    public void Epic_IncompleteOrInvalidManifestsAreSkipped()
    {
        Assert.Null(GameLibraryService.ParseEpicManifest("{\"DisplayName\":\"X\",\"AppName\":\"X\",\"bIsIncompleteInstall\":true}"));
        Assert.Null(GameLibraryService.ParseEpicManifest("{}"));
        Assert.Null(GameLibraryService.ParseEpicManifest("nope"));
    }
}

public class GamingTweaksServiceTests
{
    [Theory]
    [InlineData(GpuPreference.Auto, "GpuPreference=0;")]
    [InlineData(GpuPreference.PowerSaving, "GpuPreference=1;")]
    [InlineData(GpuPreference.HighPerformance, "GpuPreference=2;")]
    public void GpuPreference_RoundTrips(GpuPreference p, string text)
    {
        Assert.Equal(text, GamingTweaksService.BuildGpuPreferenceValue(p));
        Assert.Equal(p, GamingTweaksService.ParseGpuPreference(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("GpuPreference=9;")]
    [InlineData("Foo=1;")]
    public void GpuPreference_InvalidValuesGiveNull(string? text) => Assert.Null(GamingTweaksService.ParseGpuPreference(text));

    [Fact]
    public void GpuPreference_ToleratesOtherSettingsInTheSameValue() =>
        Assert.Equal(GpuPreference.HighPerformance, GamingTweaksService.ParseGpuPreference("SwapEffectUpgradeEnable=1;GpuPreference=2;"));

    [Fact]
    public void LayerFlags_AddKeepOthersAndRemove()
    {
        var v = GamingTweaksService.SetLayerFlag(null, "DISABLEDXMAXIMIZEDWINDOWEDMODE", true);
        Assert.Equal("~ DISABLEDXMAXIMIZEDWINDOWEDMODE", v);
        v = GamingTweaksService.SetLayerFlag("~ RUNASADMIN", "DISABLEDXMAXIMIZEDWINDOWEDMODE", true);
        Assert.True(GamingTweaksService.HasLayerFlag(v, "RUNASADMIN"));
        Assert.True(GamingTweaksService.HasLayerFlag(v, "DISABLEDXMAXIMIZEDWINDOWEDMODE"));
        v = GamingTweaksService.SetLayerFlag(v, "DISABLEDXMAXIMIZEDWINDOWEDMODE", false);
        Assert.Equal("~ RUNASADMIN", v);
        Assert.Null(GamingTweaksService.SetLayerFlag(v, "RUNASADMIN", false)); // τελευταίο flag => διαγραφή τιμής
    }

    [Fact]
    public void DxGlobal_ParseAndBuildPreserveOtherSettings()
    {
        var d = GamingTweaksService.ParseDxGlobal("VRROptimizeEnable=0;SwapEffectUpgradeEnable=1;");
        Assert.False(d["VRROptimizeEnable"]);
        Assert.True(d["SwapEffectUpgradeEnable"]);
        d["VRROptimizeEnable"] = true;
        Assert.Equal("VRROptimizeEnable=1;SwapEffectUpgradeEnable=1;", GamingTweaksService.BuildDxGlobal(d));
    }
}

public class MultimediaServicesTests
{
    [Fact]
    public void Privacy_InterpretDetectsInUseAndConvertsFiletime()
    {
        var ft = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();
        var (start, stop, inUse) = PrivacyAccessService.Interpret(ft, 0);
        Assert.True(inUse);
        Assert.Null(stop);
        Assert.Equal(new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc), start!.Value.ToUniversalTime());
        Assert.False(PrivacyAccessService.Interpret(ft, ft + 10_000_000).InUse);
        Assert.Null(PrivacyAccessService.Interpret(0, 0).Start);
    }

    [Theory]
    [InlineData("Microsoft.WindowsCamera_8wekyb3d8bbwe", "Microsoft.WindowsCamera")]
    [InlineData("C:#Program Files#Zoom#bin#Zoom.exe", "Zoom.exe")]
    [InlineData("Plain", "Plain")]
    public void Privacy_FriendlyName(string key, string expected) => Assert.Equal(expected, PrivacyAccessService.FriendlyName(key));

    [Fact]
    public void Codecs_InstalledMatchesPackagePrefixOnly()
    {
        var names = new[] { "Microsoft.HEVCVideoExtension_2.0.61931.0_x64__8wekyb3d8bbwe", "Microsoft.HEVCVideoExtensions2_1.0_x64__x" };
        Assert.True(MediaCodecService.IsInstalled(names, "Microsoft.HEVCVideoExtension"));
        Assert.False(MediaCodecService.IsInstalled(names, "Microsoft.AV1VideoExtension"));
        Assert.False(MediaCodecService.IsInstalled(new[] { "Microsoft.HEVCVideoExtensionsFoo_1_x" }, "Microsoft.HEVCVideoExtension"));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, false, null)]
    public void CodecPresenceRequiresCompleteCurrentUserEvidence(bool present, bool complete, bool? expected)
    {
        var names = present ? new[] { "Microsoft.AV1VideoExtension_1.0_x64__x" } : Array.Empty<string>();
        Assert.Equal(expected, MediaCodecService.PackagePresence(names, "Microsoft.AV1VideoExtension", complete));
    }

    [Fact]
    public void FontSuggestionsReuseReadOnlyCatalog()
    {
        Assert.Same(FontSuggestionService.SuggestedFonts, FontSuggestionService.SuggestedFonts);
        Assert.NotEmpty(FontSuggestionService.SuggestedFonts);
    }

    [Fact]
    public void Codecs_StoreLinkIsSearchUriWithEscapedQuery() =>
        Assert.Equal("ms-windows-store://search/?query=HEVC%20Video%20Extensions", MediaCodecService.StoreSearchUri(MediaCodecService.Extensions[0]));

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(4, false)]
    public void Audio_OnlyStateOneIsActive(int state, bool active) => Assert.Equal(active, AudioDeviceService.IsActiveState(state));

    [Theory]
    [InlineData(60, true)]
    [InlineData(59, true)]
    [InlineData(144, false)]
    public void Display_SixtyHzDetection(int hz, bool expected) => Assert.Equal(expected, DisplayInfoService.LooksLikeHighRefreshAtSixty(hz));
}
