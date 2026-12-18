using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "polish 6.3.5 με automated tests" - inspect winget's update/balloon
// mechanism): καλύπτει το πραγματικό bug που βρέθηκε - ParseWingetTable διάβαζε τη στήλη "Source" του
// πίνακα του winget και μετά την πετούσε, αντικαθιστώντας ΠΑΝΤΑ με το literal "winget" (βλ.
// WingetService.cs's ScanAsync/ParseWingetTable) - γραμμές με πραγματική πηγή "msstore" χάνονταν στο
// ήδη σωστό "άνοιξε το Store, μην το μέτρησες ως αποτυχία" μονοπάτι (OptimizationView.xaml.cs) και
// κατέληγαν σε ένα plain "winget upgrade --id" που το ίδιο το winget μπορεί να αποτύχει/να ανοίξει
// μόνο του το Store γι' αυτή την πηγή πακέτων.
public class WingetServiceTests
{
        [Fact]
        public void StrictInstalledInventoryRequiresExplicitKnownSource()
        {
            string Row(string name, string id, string version, string source) =>
                name.PadRight(25) + id.PadRight(25) + version.PadRight(15) + source;
            var header = Row("Name", "Id", "Version", "Source");
            var sample = header + "\n" + new string('-', header.Length) + "\n" +
                Row("Example", "Vendor.App", "1.0", "winget") + "\n" +
                Row("Unknown", "Vendor.Other", "2.0", "");
            Assert.Single(WingetService.ParseWingetTable(sample, requireExplicitSource: true));
            var noSource = Row("Name", "Id", "Version", "").TrimEnd();
            Assert.Empty(WingetService.ParseWingetTable(noSource + "\n" + new string('-', noSource.Length) + "\n" +
                Row("Example", "Vendor.App", "1.0", ""), requireExplicitSource: true));
        }

    // Ίδια λογική στοίχισης στηλών με το πραγματικό winget upgrade output - κάθε στήλη με σταθερό
    // πλάτος ώστε οι θέσεις να είναι προβλέψιμες (το ParseWingetTable διαβάζει με βάση τη θέση
    // χαρακτήρα κάθε επικεφαλίδας μέσα στη γραμμή τίτλου, όχι διαχωριστικά tab/κόμμα).
    private static string Row(string name, string id, string version, string available, string? source = null)
    {
        var row = name.PadRight(28) + id.PadRight(32) + version.PadRight(16) + available.PadRight(16);
        return source == null ? row.TrimEnd() : row + source;
    }

    [Fact]
    public void ScopedOfferEvidenceDistinguishesEmptyMalformedAndComplete()
    {
        Assert.Null(WingetService.InterpretScopedWingetOffers("", 0, true));
        Assert.Null(WingetService.InterpretScopedWingetOffers("No applicable upgrade found.", 1, true));
        Assert.Empty(WingetService.InterpretScopedWingetOffers("No applicable upgrade found.", 0, true)!);
        var header = Row("Name", "Id", "Version", "Available", "Source");
        var data = Row("Example", "Vendor.App", "1.0", "2.0", "winget");
        var table = header + "\n" + new string('-', header.Length) + "\n" + data;
        Assert.Single(WingetService.InterpretScopedWingetOffers(table + "\n1 upgrade available.", 0, true)!);
        Assert.Null(WingetService.InterpretScopedWingetOffers(table + "\n2 upgrades available.", 0, true));
        Assert.Null(WingetService.InterpretScopedWingetOffers(table + "\n" + data, 0, true));
        Assert.Null(WingetService.InterpretScopedWingetOffers(header + "\n" + new string('-', header.Length) + "\n" +
            Row("Example", "Vendor.App", "1.0", "2.0", ""), 0, true));
    }

    [Fact]
    public void ScopedEvidenceRejectsDiscardedRowsAndContradictoryEmptyMarkers()
    {
        var header = Row("Name", "Id", "Version", "Available", "Source");
        var table = header + "\n" + new string('-', header.Length) + "\n" +
            Row("Example", "Vendor.App", "1.0", "2.0", "winget");
        Assert.Null(WingetService.InterpretScopedWingetOffers(table + "\n" + Row("Other", "Vendor.Other", "1.0", "2.0", "msstore"), 0, true));
        Assert.Null(WingetService.InterpretScopedWingetOffers(table + "\n" + Row("Other", "Vendor.Other", "1.0", "2.0", ""), 0, true));
        Assert.Null(WingetService.InterpretScopedWingetOffers(table + "\nNo applicable upgrade found.", 0, true));
        Assert.Null(WingetService.InterpretScopedWingetOffers(header + "\n" + new string('-', header.Length) + "\nNo applicable upgrade found.", 0, true));
        Assert.Single(WingetService.InterpretScopedWingetOffers(table, 0, true)!);
    }

    [Fact]
    public void ParseWingetTable_PreservesRealSourceColumn()
    {
        var header = Row("Name", "Id", "Version", "Available", "Source");
        var sep = new string('-', header.Length);
        var row1 = Row("7-Zip 23.01", "7zip.7zip", "23.00", "23.01", "winget");
        var row2 = Row("Discord", "Discord.Discord", "1.0.9", "1.0.9013", "msstore");
        var text = string.Join("\n", header, sep, row1, row2, "2 upgrades available.");

        var results = WingetService.ParseWingetTable(text);

        Assert.Equal(2, results.Count);
        Assert.Equal("7zip.7zip", results[0].Id);
        Assert.Equal("winget", results[0].Source);
        Assert.Equal("Discord.Discord", results[1].Id);
        // ΔΙΟΡΘΩΣΗ: πριν αυτό θα ήταν ΠΑΝΤΑ "winget", ανεξάρτητα από τι έλεγε ο πραγματικός πίνακας.
        Assert.Equal("msstore", results[1].Source);
    }

    [Fact]
    public void ParseWingetTable_MissingSourceColumnDefaultsToWinget()
    {
        // Παλιότερες/διαφορετικά ρυθμισμένες εκδόσεις winget μπορεί να μην έχουν καν στήλη Source -
        // το fallback πρέπει να παραμένει ασφαλές ("winget"), όχι κενό/null.
        var header = "Name".PadRight(28) + "Id".PadRight(32) + "Version".PadRight(16) + "Available";
        var sep = new string('-', header.Length);
        var row = "7-Zip 23.01".PadRight(28) + "7zip.7zip".PadRight(32) + "23.00".PadRight(16) + "23.01";
        var text = string.Join("\n", header, sep, row);

        var results = WingetService.ParseWingetTable(text);

        Assert.Single(results);
        Assert.Equal("winget", results[0].Source);
    }

    [Fact]
    public void ParseWingetTable_SkipsSeparatorAndSummaryLines()
    {
        var header = Row("Name", "Id", "Version", "Available", "Source");
        var sep = new string('-', header.Length);
        var row = Row("7-Zip 23.01", "7zip.7zip", "23.00", "23.01", "winget");
        var text = string.Join("\n", header, sep, row, "1 upgrades available.");

        var results = WingetService.ParseWingetTable(text);

        Assert.Single(results);
        Assert.All(results, r => Assert.False(string.IsNullOrWhiteSpace(r.Id)));
    }

    [Fact]
    public void ParseWingetTable_NoHeaderReturnsEmpty() =>
        Assert.Empty(WingetService.ParseWingetTable("No installed package found matching input criteria."));
    [Theory]
    [InlineData(true, 0, true, false)]
    [InlineData(true, 1, true, false)]
    [InlineData(true, -1, false, true)]
    [InlineData(true, 9009, false, true)]
    [InlineData(false, -1, false, false)]
    public void ProviderExitEvidenceIsNotAConfirmedEmptyScan(bool started, int code, bool accepted, bool incompleteExpected)
    {
        bool incomplete = false;
        Assert.Equal(accepted, WingetService.ProviderScanSucceeded(started, code, () => incomplete = true, 0, 1));
        Assert.Equal(incompleteExpected, incomplete);
    }

    [Theory]
    [InlineData("winget", "--all", false)]
    [InlineData("winget", "Vendor.App\\", false)]
    [InlineData("unknown", "example", false)]
    [InlineData("pip", "example", true)]
    [InlineData("winget", "Microsoft.PowerToys", true)]
    [InlineData("winget", @"ARP\Machine\X64\{123}", true)]
    [InlineData("msstore", "9NBLGGH4NNS1", true)]
    [InlineData("npm (global)", "@scope/package", true)]
    [InlineData("pip", "--upgrade", false)]
    [InlineData("winget", "example\"", false)]
    [InlineData("winget", " example", false)]
    [InlineData("npm", "example\n", false)]
    [InlineData("npm", "example&other", false)]
    [InlineData("windowsupdate", "------------------------------------|1", false)]
    [InlineData("windowsupdate", "01234567-89ab-cdef-0123-456789abcdef|1", true)]
    public void UpdateArgumentsMustHaveKnownSourceAndLiteralIdentity(string source, string id, bool expected) =>
        Assert.Equal(expected, WingetService.IsSafePackageId(id, source));

    [Theory]
    [InlineData("cargo", "?", false)]
    [InlineData("dotnet", "?", false)]
    [InlineData("pip", "1.0", false)]
    [InlineData("pip", "2.0", true)]
    public void InstalledOnlyRowsAreNotAvailableUpdates(string source, string target, bool expected) =>
        Assert.Equal(expected, WingetService.IsVerifiedProviderRow(new("example", "example", "1.0", target, source)));

    [Theory]
    [InlineData("1.0", " ? ", false)]
    [InlineData(" ? ", "2.0", false)]
    [InlineData("1.0", " Unknown ", false)]
    [InlineData("N/A", "2.0", false)]
    [InlineData("", "2.0", false)]
    [InlineData("1.0", "2.0\n", false)]
    [InlineData(" 1.0 ", "1.0", false)]
    [InlineData("1.0", " 2.0 ", true)]
    [InlineData("1.0", "2.0-beta.1", true)]
    public void ProviderVersionsMustBeActualEvidence(string current, string target, bool expected) =>
        Assert.Equal(expected, WingetService.IsVerifiedProviderRow(new("example", "example", current, target, "pip")));

    [Theory]
    [InlineData("npm")]
    [InlineData("pnpm")]
    [InlineData("cargo")]
    [InlineData("dotnet")]
    [InlineData("psmodule")]
    public async System.Threading.Tasks.Task UnverifiedScopeCannotStartMutation(string source)
    {
        var result = await WingetService.UpgradeDetailedAsync("example", source);
        Assert.False(result.Ok);
        Assert.NotNull(result.Reason);
    }

    [Theory]
    [InlineData("1.2.3", true)]
    [InlineData("1.2.3.4", true)]
    [InlineData("1.2.3-beta", false)]
    [InlineData("1.02.3", false)]
    [InlineData("?", false)]
    [InlineData("1.2", false)]
    public void PublicToolLookupUsesStableNumericVersions(string value, bool expected) =>
        Assert.Equal(expected, WingetService.IsStableToolVersion(value, out _));

    [Fact]
    public void ToolSearchRequiresExactlyOneMatchingPackage()
    {
        Assert.Equal("2.0.0", WingetService.ExactToolSearchVersion(
            "example-extra = \"9.0.0\"\nexample = \"2.0.0\" # Description", "example", "cargo"));
        Assert.Null(WingetService.ExactToolSearchVersion("example-extra = \"9.0.0\"", "example", "cargo"));
        Assert.Null(WingetService.ExactToolSearchVersion("example = \"2.0.0\"\nexample = \"3.0.0\"", "example", "cargo"));
        Assert.Equal("2.0.0", WingetService.ExactToolSearchVersion(
            "Package ID Latest Version Authors\nExample.Tool 2.0.0 Author", "example.tool", "dotnet"));
        Assert.Null(WingetService.ExactToolSearchVersion("example.tool 3.0.0-preview Author", "example.tool", "dotnet"));
    }

    [Fact]
    public void PrivateOriginsDoNotAuthorizePublicLookups()
    {
        const string cargo = """
            {"installs":{"example 1.0.0 (registry+https://github.com/rust-lang/crates.io-index)":{},
            "private 1.0.0 (registry+https://private.example/index)":{}}}
            """;
        Assert.True(WingetService.CargoHasPublicOrigin(cargo, "example", "1.0.0"));
        Assert.False(WingetService.CargoHasPublicOrigin(cargo, "example", "2.0.0"));
        Assert.False(WingetService.CargoHasPublicOrigin(cargo, "private", "1.0.0"));
        Assert.False(WingetService.CargoHasPublicOrigin("[]", "example", "1.0.0"));
        Assert.True(WingetService.DotnetHasPublicOrigin("""{"source":"https://api.nuget.org/v3/index.json"}"""));
        Assert.False(WingetService.DotnetHasPublicOrigin("""{"source":"https://private.example/v3/index.json"}"""));
        Assert.False(WingetService.DotnetHasPublicOrigin("{}"));
    }


    [Theory]
    [InlineData("example-module", true)]
    [InlineData("Example.Module", true)]
    [InlineData("example/module", false)]
    [InlineData("@scope", false)]
    [InlineData("example'bad", false)]
    public void GalleryModuleIdentityIsLiteral(string id, bool expected) =>
        Assert.Equal(expected, WingetService.IsSafePackageId(id, "psmodule"));

    [Fact]
    public void GalleryUpdateRequiresSelectedVersionAndCurrentUser()
    {
        var script = WingetService.BuildPsModuleUpdateScript("Example.Module", "2.0.0");
        Assert.Contains("https://www.powershellgallery.com/api/v2", script);
        Assert.Contains("$target = [version]'2.0.0'", script);
        Assert.Contains("-RequiredVersion ($target.ToString()) -Scope CurrentUser", script);
        Assert.Contains("GEARWIN_MODULE_VERIFIED", script);
        Assert.DoesNotContain("Set-PSRepository", script);
        Assert.Throws<System.ArgumentException>(() => WingetService.BuildPsModuleUpdateScript("Example.Module", "?"));
    }

    [Fact]
    public void GalleryInventoryDistinguishesEmptyAndMalformed()
    {
        bool incomplete = false;
        Assert.Empty(WingetService.ParsePsModuleUpdates("[]", () => incomplete = true));
        Assert.False(incomplete);
        Assert.Empty(WingetService.ParsePsModuleUpdates("[", () => incomplete = true));
        Assert.True(incomplete);
        incomplete = false;
        Assert.Single(WingetService.ParsePsModuleUpdates("""[{"Name":"Example.Module","Version":"1.0.0","Available":"2.0.0"}]""", () => incomplete = true));
        Assert.False(incomplete);
    }

    [Fact]
    public void GalleryMixedInventoryPreservesValidRowAndReportsIncomplete()
    {
        bool incomplete = false;
        const string input = """
            [{"Name":"Pester","Version":"5.0","Available":"5.1"},
             {"Name":"a/b","Version":"1.0","Available":"2.0"},
             {"Name":"Same","Version":"2.0","Available":"2.0"},
             {"Name":"Old","Version":"2.0","Available":"1.0"},
             {"Name":"Bad","Version":"preview","Available":"2.0"}, null, {}]
            """;
        var row = Assert.Single(WingetService.ParsePsModuleUpdates(input, () => incomplete = true));
        Assert.Equal("Pester", row.Id);
        Assert.Equal("psmodule", row.Source);
        Assert.True(incomplete);
    }

    [Theory]
    [InlineData("1.2.3", true)]
    [InlineData("?", false)]
    [InlineData("1.2.3-preview", false)]
    [InlineData("1.2;exit", false)]
    public void SelectedModuleTargetMustBeNumericVersion(string value, bool expected) =>
        Assert.Equal(expected, WingetService.TryModuleTarget(value, out _));

    [Fact]
    public async System.Threading.Tasks.Task MissingSelectedGalleryVersionCannotMutate()
    {
        var result = await WingetService.UpgradeDetailedAsync(new WingetUpdate("Example.Module", "Example.Module", "1.0.0", "?", "psmodule"), default);
        Assert.False(result.Ok);
    }

    [Theory]
    [InlineData("--all")]
    [InlineData("Vendor.App\\")]
    [InlineData("Vendor.App\"")]
    public async System.Threading.Tasks.Task InvalidPinNeverStartsProvider(string id) =>
        Assert.False(await WingetService.PinAsync(id));

    [Fact]
    public async System.Threading.Tasks.Task CanceledWindowsUpdateNeverEntersServicing()
    {
        using var cts = new System.Threading.CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<System.OperationCanceledException>(() =>
            WingetService.UpgradeDetailedAsync(new WingetUpdate("Test", "01234567-89ab-cdef-0123-456789abcdef|1", "1", "2", "windowsupdate"), cts.Token));
    }

    [Fact]
    public void WinGetUninstallStaysSourceRestricted()
    {
        var command = WingetService.GetUninstallCommandForSource("winget", "Microsoft.PowerToys");
        Assert.NotNull(command);
        Assert.Contains("--exact --source winget", command.Value.Arguments);
    }


    [Theory]
    [InlineData("cargo")]
    [InlineData("dotnet")]
    public async Task SelectedPublicToolRowDoesNotAuthorizeUnverifiedMutation(string source)
    {
        var result = await WingetService.UpgradeDetailedAsync(
            new WingetUpdate("example", "example", "1.0.0", "2.0.0", source), System.Threading.CancellationToken.None);
        Assert.False(result.Ok);
        Assert.NotNull(result.Reason);
    }

    [Theory]
    [InlineData("Vendor.App", "winget", true)]
    [InlineData("Vendor.App", null, true)]
    [InlineData("Vendor.App", "msstore", false)]
    [InlineData("-force", "winget", false)]
    [InlineData("Vendor.App\" --force", "winget", false)]
    [InlineData("Vendor.App\nOther", "winget", false)]
    public void MigrationInstallAcceptsOnlyLiteralCommunityPackageIds(string id, string? source, bool allowed)
    {
        var entry = new GearWin.Migration.ApplicationPlan("Example", GearWin.Migration.PlanStatus.CommandPreview,
            new GearWin.Migration.PackageCandidate(GearWin.Migration.PackageManager.Winget, id, source),
            new GearWin.Migration.CommandPreview("untrusted.exe", new[] { "--force" }), "Fixture");
        Assert.Equal(allowed, WingetService.IsMigrationInstallCandidate(entry));
        if (allowed)
        {
            var args = WingetService.MigrationInstallArguments(id);
            Assert.Contains("--no-upgrade", args);
            Assert.Contains("--source winget", args);
            Assert.DoesNotContain("--force", args);
            Assert.DoesNotContain("--accept-package-agreements", args);
        }
        Assert.False(WingetService.IsMigrationInstallCandidate(entry with { Status = GearWin.Migration.PlanStatus.Manual }));
    }

    [Fact]
    public void MigrationInstallDistinguishesAbsenceFromUnverifiedOutput()
    {
        var id = "Vendor.App";
        Assert.Equal(WingetService.MigrationPresence.Unknown, WingetService.InterpretMigrationPresence(id, "", 0, true));
        Assert.Equal(WingetService.MigrationPresence.Unknown, WingetService.InterpretMigrationPresence(id, "", -1, false));
        Assert.Equal(WingetService.MigrationPresence.Absent, WingetService.InterpretMigrationPresence(id, "", unchecked((int)0x8a150014u), true));
        var header = Row("Name", "Id", "Version", "Available", "Source");
        var good = header + "\n" + new string('-', header.Length) + "\n" + Row("Example", id, "1.0", "", "winget");
        Assert.Equal(WingetService.MigrationPresence.Present, WingetService.InterpretMigrationPresence(id, good, 0, true));
        Assert.Equal(WingetService.MigrationPresence.Unknown, WingetService.InterpretMigrationPresence(id, good + "\n" + Row("Example", id, "1.0", "", "winget"), 0, true));
    }
}
