using System;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests;

// ΝΕΟ - roadmap "Περισσότερα unit tests" (v4.3.5). Καλύπτει το "AI"-στυλ scoring (StorageResultRow's
// Score(), internal ειδικά για testability - ίδιο μοτίβο με το ήδη υπάρχον DriverService.IsDateNewer)
// που πρόσθεσε η v4.3.0 - ηλικία τελευταίας τροποποίησης + τύπος επέκτασης αρχείου, ρητά ΟΧΙ
// πραγματικό ML. Δοκιμάζεται το ΑΡΙΘΜΗΤΙΚΟ σκορ αντί για το μεταφρασμένο SafetyLabel, ώστε τα tests
// να μην εξαρτώνται από το καθολικό, mutable LanguageService.Current (που άλλα tests εναλλάσσουν).
public class StorageResultRowTests
{
    private static StorageResultRow Row(string path, int daysOld) =>
        new(path, 1.0, DateTime.Now.AddDays(-daysOld));

    [Fact]
    public void Score_OldTempFile_IsHigh()
    {
        // 400 μέρες (>=365 -> 55) + .tmp (+35) = 90
        Assert.Equal(90, Row(@"C:\Temp\old.tmp", 400).Score());
    }

    [Fact]
    public void Score_RecentExecutable_ClampsToZero()
    {
        // 1 μέρα (5) + .exe (-40) -> αρνητικό, clamp στο 0
        Assert.Equal(0, Row(@"C:\Program Files\app.exe", 1).Score());
    }

    [Fact]
    public void Score_OldExecutable_NeverReachesHighTier()
    {
        // Ακόμα κι αν είναι πολύ παλιό (>=365 -> 55), το .exe (-40) κρατά το σκορ στο 15 - ΠΟΤΕ
        // δεν φτάνει το όριο "Υψηλή" (>=65) για εκτελέσιμο αρχείο.
        Assert.Equal(15, Row(@"C:\Program Files\old.exe", 1000).Score());
        Assert.True(Row(@"C:\Program Files\old.exe", 1000).Score() < 65);
    }

    [Fact]
    public void Score_MidAgeUnknownExtension_IsBelowMediumThreshold()
    {
        // 90 μέρες (>=30 -> 20) χωρίς ειδική επέκταση -> 20, κάτω από το όριο "Μέτρια" (35)
        Assert.Equal(20, Row(@"C:\Users\test\notes.docx", 90).Score());
    }

    [Fact]
    public void Score_OldUnknownExtension_ReachesMediumTier()
    {
        // 200 μέρες (>=180 -> 40) χωρίς ειδική επέκταση -> 40, μέσα στο εύρος "Μέτρια" [35,65)
        var score = Row(@"C:\Users\test\report.pdf", 200).Score();
        Assert.InRange(score, 35, 64);
    }

    [Fact]
    public void SafetyColor_MatchesScoreTier()
    {
        Assert.Equal("#FF4CAF50", Row(@"C:\Temp\old.tmp", 400).SafetyColor);   // Υψηλή -> πράσινο
        Assert.Equal("#FF9E9E9E", Row(@"C:\Program Files\app.exe", 1).SafetyColor); // Χαμηλή -> γκρι
    }

    // A multiple of every common NTFS cluster size, so size on disk equals length.
    private const int Unit = 64 * 1024;

    [Fact]
    public void DiskCategoryExcludesNestedGameRootsAndPreservesSiblingPrefixes()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
        var game = System.IO.Path.Combine(root, "Steam", "games");
        var sibling = game + "2";
        System.IO.Directory.CreateDirectory(game);
        System.IO.Directory.CreateDirectory(sibling);
        try
        {
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(game, "game.bin"), new byte[2 * Unit]);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(sibling, "app.bin"), new byte[4 * Unit]);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(root, "root.bin"), new byte[Unit]);
            Assert.Equal(5L * Unit, OptimizerWpf.Services.DiskAnalysisService.GetFolderSizeBytes(root, new[] { game }));
            Assert.Equal(7L * Unit, OptimizerWpf.Services.DiskAnalysisService.GetFolderSizeBytes(root));
            Assert.Single(OptimizerWpf.Services.DiskAnalysisService.CanonicalRoots(new[] { game, root, sibling }));
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Fact]
    public async System.Threading.Tasks.Task DetailedDiskInventoryCountsRootFilesAndBoundsRetainedResults()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(root);
        try
        {
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(root, "root.txt"), new byte[100 * Unit]);
            for (int n = 1; n <= 20; n++)
            {
                var folder = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, "folder" + n));
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder.FullName, "data.bin"), new byte[n * Unit]);
            }
            var excluded = System.IO.Path.Combine(root, "folder20");
            var snapshot = await OptimizerWpf.Services.DiskAnalysisService.DetailedDrilldownAsync(
                new[] { root }, default, new[] { excluded }, 10);
            Assert.Equal(290L * Unit, snapshot.ObservedBytes);
            Assert.Equal(20L, snapshot.FileCount);
            Assert.Equal(19, snapshot.FolderCount);
            Assert.Equal(10, snapshot.Files.Count);
            Assert.Equal(10, snapshot.Folders.Count);
            Assert.Equal(100L * Unit, snapshot.Files[0].Bytes);
            Assert.Equal(19L * Unit, snapshot.Folders[0].Bytes);
            Assert.Contains(snapshot.Types, row => row.Name == ".txt" && row.Bytes == 100 * Unit);
            Assert.Contains(snapshot.Types, row => row.Name == ".bin" && row.Bytes == 190 * Unit);
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Fact]
    public async System.Threading.Tasks.Task MissingDiskScopeIsReportedButExplicitExclusionIsNotAnError()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var missing = System.IO.Path.Combine(root, "missing");
        System.IO.Directory.CreateDirectory(root);
        try
        {
            var unavailable = await OptimizerWpf.Services.DiskAnalysisService.DetailedDrilldownAsync(new[] { missing }, default);
            Assert.Equal(1, unavailable.SkippedFolders);
            Assert.Equal(0L, unavailable.FileCount);
            Assert.Equal(0L, unavailable.ObservedBytes);
            var excluded = await OptimizerWpf.Services.DiskAnalysisService.DetailedDrilldownAsync(new[] { missing }, default, new[] { missing });
            Assert.Equal(0, excluded.SkippedFolders);
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Fact]
    public void DiskCopyRequiresReadyCurrentVisiblePath()
    {
        var row = new OptimizerWpf.Services.DiskSubfolderSize("file", 1) { FullPath = @"C:\Data\file" };
        var type = new OptimizerWpf.Services.DiskSubfolderSize(".txt", 1);
        var visible = new[] { row, type };
        Assert.True(DiskDrilldownWindow.CanCopyVisiblePath(row, visible, true));
        Assert.False(DiskDrilldownWindow.CanCopyVisiblePath(row, visible, false));
        Assert.False(DiskDrilldownWindow.CanCopyVisiblePath(row with { }, visible, true));
        Assert.False(DiskDrilldownWindow.CanCopyVisiblePath(type, visible, true));
        Assert.False(DiskDrilldownWindow.CanCopyVisiblePath(null, visible, true));
    }

    [Fact]
    public void DiskExportPublishesCoverageAndNeverOverwritesAnExistingReport()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(root);
        try
        {
            var empty = Array.Empty<OptimizerWpf.Services.DiskSubfolderSize>();
            var snapshot = new OptimizerWpf.Services.DiskDrilldownSnapshot(empty, empty, empty, 100, 4, 2, 1)
                { SkippedFolders = 1 };
            var path = System.IO.Path.Combine(root, "report.json");
            var captured = new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
            OptimizerWpf.Services.DiskInventoryExport.Save(path, new[] { root }, Array.Empty<string>(), snapshot, captured, default);
            var original = System.IO.File.ReadAllText(path);
            using var doc = System.Text.Json.JsonDocument.Parse(original);
            Assert.Equal(1, doc.RootElement.GetProperty("skippedFolders").GetInt32());
            Assert.True(doc.RootElement.GetProperty("fileListCapped").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("folderListCapped").GetBoolean());
            Assert.Equal(captured, doc.RootElement.GetProperty("capturedAtUtc").GetDateTimeOffset());
            Assert.Throws<System.IO.IOException>(() =>
                OptimizerWpf.Services.DiskInventoryExport.Save(path, new[] { root }, Array.Empty<string>(), snapshot, captured, default));
            Assert.Equal(original, System.IO.File.ReadAllText(path));
            Assert.Single(System.IO.Directory.GetFiles(root));
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Fact]
    public void CancelledDiskExportCreatesNoReport()
    {
        var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(root);
        try
        {
            var empty = Array.Empty<OptimizerWpf.Services.DiskSubfolderSize>();
            var snapshot = new OptimizerWpf.Services.DiskDrilldownSnapshot(empty, empty, empty, 0, 0, 0, 10);
            Assert.Throws<OperationCanceledException>(() => OptimizerWpf.Services.DiskInventoryExport.Save(
                System.IO.Path.Combine(root, "report.json"), new[] { root }, Array.Empty<string>(), snapshot,
                DateTimeOffset.UtcNow, new System.Threading.CancellationToken(true)));
            Assert.Empty(System.IO.Directory.GetFiles(root));
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Fact]
    public void DiskNavigationCannotEscapeCurrentRootsOrEnterExcludedSubtrees()
    {
        var roots = new[] { @"C:\Data" };
        var excluded = new[] { @"C:\Data\Games" };
        Assert.True(DiskDrilldownWindow.IsChildScope(@"C:\Data\Photos", roots, excluded));
        Assert.False(DiskDrilldownWindow.IsChildScope(@"C:\Data", roots, excluded));
        Assert.False(DiskDrilldownWindow.IsChildScope(@"C:\Data2", roots, excluded));
        Assert.False(DiskDrilldownWindow.IsChildScope(@"C:\Data\Games\Steam", roots, excluded));
        Assert.False(DiskDrilldownWindow.IsChildScope(@"C:\Data\..\Windows", roots, excluded));
        Assert.True(DiskDrilldownWindow.IsChildScope(@"C:\Data\Games2", roots, excluded));
    }
}
