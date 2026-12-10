using System;
using System.IO;
using System.Threading.Tasks;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// ΝΕΟ - roadmap "Περισσότερα unit tests" (v4.3.5). Πραγματικό I/O test (όχι mock) - δημιουργεί ένα
// πραγματικό προσωρινό αρχείο και επαληθεύει ότι το ShredFileAsync πράγματι το αφαιρεί από το
// αρχικό του path, ίδιο πνεύμα με τα υπάρχοντα tests που προτιμούν πραγματική συμπεριφορά αντί για
// mocked OS calls όπου είναι εφικτό χωρίς μεγάλο refactor.
public class FileShredderServiceTests
{
    [Fact]
    public async Task ShredFileAsync_RemovesFile_WhenItExists()
    {
        var path = Path.Combine(Path.GetTempPath(), "shred_test_" + Guid.NewGuid().ToString("N") + ".txt");
        await File.WriteAllTextAsync(path, "sensitive content");

        var ok = await FileShredderService.ShredFileAsync(path, passes: 1);

        Assert.True(ok);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task ShredFileAsync_ReturnsFalse_WhenFileDoesNotExist()
    {
        var path = Path.Combine(Path.GetTempPath(), "shred_test_missing_" + Guid.NewGuid().ToString("N") + ".txt");
        var work = FileShredderService.ShredFileAsync(path);
        Assert.True(work.IsCompletedSuccessfully, "Missing target should never queue behind maintenance.");
        Assert.False(await work);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW",
        CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string link, string existing, IntPtr reserved);

    [Fact]
    public async Task ShredRejectsHardLinksWithoutChangingEitherName()
    {
        var path = Path.Combine(Path.GetTempPath(), "gw_hardlink_" + Guid.NewGuid().ToString("N"));
        var alias = path + ".alias";
        try
        {
            File.WriteAllText(path, "preserve contents");
            Assert.True(CreateHardLink(alias, path, IntPtr.Zero),
                "NTFS hardlink fixture must be available on the Windows runner.");
            Assert.False(await FileShredderService.ShredFileAsync(path));
            Assert.Equal("preserve contents", File.ReadAllText(path));
            Assert.Equal("preserve contents", File.ReadAllText(alias));
        }
        finally { File.Delete(alias); File.Delete(path); }
    }

    [Fact]
    public async Task ShredRejectsReadOnlyAndProtectedSuiteFiles()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gw_protected_" + Guid.NewGuid().ToString("N"));
        var suite = Path.Combine(dir, "GearWin");
        Directory.CreateDirectory(suite);
        var path = Path.Combine(dir, "readonly.txt");
        var protectedPath = Path.Combine(suite, "settings.txt");
        try
        {
            File.WriteAllText(path, "original");
            File.SetAttributes(path, FileAttributes.ReadOnly);
            File.WriteAllText(protectedPath, "settings");
            Assert.False(await FileShredderService.ShredFileAsync(path));
            Assert.False(await FileShredderService.ShredFileAsync(protectedPath));
            Assert.Equal("original", File.ReadAllText(path));
            Assert.Equal("settings", File.ReadAllText(protectedPath));
        }
        finally
        {
            if (File.Exists(path)) File.SetAttributes(path, FileAttributes.Normal);
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task DetailedShredDistinguishesRejectionAndConfirmedRemoval() =>
        await WithCoordinatorReport(DetailedShredBody());

    // A lease left behind by another test would otherwise hang the whole run without a trace.
    private static async Task WithCoordinatorReport(Task body)
    {
        if (await Task.WhenAny(body, Task.Delay(TimeSpan.FromSeconds(180))) != body)
            Assert.Fail("Timed out waiting for the maintenance lease. " + GearWinCore.DiagnosticState());
        await body;
    }

    private static async Task DetailedShredBody()
    {
        var path = Path.Combine(Path.GetTempPath(), "gw_shred_result_" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal(FileShredderService.ShredOutcome.Rejected, await FileShredderService.ShredDetailedAsync(path));
            File.WriteAllText(path, "fixture");
            Assert.Equal(FileShredderService.ShredOutcome.Rejected, await FileShredderService.ShredDetailedAsync(path, 0));
            Assert.Equal("fixture", File.ReadAllText(path));
            Assert.Equal(FileShredderService.ShredOutcome.Removed, await FileShredderService.ShredDetailedAsync(path));
            Assert.False(File.Exists(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task DuplicateReviewRenamesOnlyExplicitCopyAndPreservesBothContents()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gw_review_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var keep = Path.Combine(dir, "keep.txt");
        var target = Path.Combine(dir, "review.txt");
        try
        {
            File.WriteAllText(keep, "identical fixture");
            File.WriteAllText(target, "identical fixture");
            var group = Assert.Single((await DuplicateFileService.ScanFolderDetailedAsync(dir)).Groups);
            string destination = DuplicateFileService.ReviewDestination(target);
            Assert.True(MaintenancePaths.IsProtectedMaintenancePath(destination));
            Assert.Equal(DuplicateFileService.ReviewOutcome.Rejected,
                await DuplicateFileService.MoveForReviewAsync(group, keep, keep, destination));
            Assert.Equal(DuplicateFileService.ReviewOutcome.Renamed,
                await DuplicateFileService.MoveForReviewAsync(group, keep, target, destination));
            Assert.False(File.Exists(target));
            Assert.Equal("identical fixture", File.ReadAllText(keep));
            Assert.Equal("identical fixture", File.ReadAllText(destination));
            File.Move(destination, target);
            Assert.Equal("identical fixture", File.ReadAllText(target));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task DuplicateReviewRejectsStaleContentAndExistingDestination()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gw_review_stale_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var keep = Path.Combine(dir, "keep.txt");
        var target = Path.Combine(dir, "review.txt");
        try
        {
            File.WriteAllText(keep, "original");
            File.WriteAllText(target, "original");
            var group = Assert.Single((await DuplicateFileService.ScanFolderDetailedAsync(dir)).Groups);
            string destination = DuplicateFileService.ReviewDestination(target);
            File.WriteAllText(destination, "existing");
            Assert.Equal(DuplicateFileService.ReviewOutcome.Rejected,
                await DuplicateFileService.MoveForReviewAsync(group, keep, target, destination));
            Assert.Equal("existing", File.ReadAllText(destination));
            File.Delete(destination);
            File.WriteAllText(target, "modified");
            Assert.Equal(DuplicateFileService.ReviewOutcome.Rejected,
                await DuplicateFileService.MoveForReviewAsync(group, keep, target, destination));
            Assert.Equal("modified", File.ReadAllText(target));
            Assert.Equal("original", File.ReadAllText(keep));
            Assert.False(File.Exists(destination));
        }
        finally { Directory.Delete(dir, true); }
    }
}
