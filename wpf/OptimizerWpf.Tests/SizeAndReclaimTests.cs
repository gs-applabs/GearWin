using System.IO;
using System.Runtime.InteropServices;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// B09/B10/F01: temporary fixtures only. The Recycle Bin and the network are never used.
public sealed class SizeAndReclaimTests : IDisposable
{
    private const int Unit = 64 * 1024;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gearwin-size-" + Guid.NewGuid().ToString("N"));

    public SizeAndReclaimTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, true);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkW(string link, string existing, IntPtr security);

    [Fact]
    public async Task HardLinkedDataCountsOnceAndListingReportsBothSizes()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "data")).FullName;
        var file = Path.Combine(folder, "a.bin");
        File.WriteAllBytes(file, new byte[4 * Unit]);
        Assert.True(CreateHardLinkW(Path.Combine(_root, "link.bin"), file, IntPtr.Zero));

        Assert.Equal(4L * Unit, DiskAnalysisService.GetFolderSizeBytes(_root));
        var snapshot = await DiskAnalysisService.DetailedDrilldownAsync(new[] { _root }, default);
        Assert.Equal(4L * Unit, snapshot.ObservedBytes);
        Assert.Equal(1L, snapshot.FileCount);
        Assert.Equal(0, snapshot.SkippedFolders);

        var entries = new List<DirectoryListing.Entry>();
        Assert.True(DirectoryListing.TryList(folder, entries));
        var entry = Assert.Single(entries);
        Assert.Equal("a.bin", entry.Name);
        Assert.Equal(4L * Unit, entry.Logical);
        Assert.NotEqual(0UL, entry.FileId);
        Assert.False(DirectoryListing.TryList(Path.Combine(_root, "missing"), entries));
    }

    [Fact]
    public async Task ReviewedCopyIsRecycledOnlyWhileTheKeptFileStillMatches()
    {
        var keep = Path.Combine(_root, "keep.bin");
        var copy = Path.Combine(_root, "copy.bin");
        var bytes = new byte[2 * Unit];
        new Random(7).NextBytes(bytes);
        File.WriteAllBytes(keep, bytes);
        File.WriteAllBytes(copy, bytes);
        var group = Assert.Single((await DuplicateFileService.ScanFolderDetailedAsync(_root)).Groups);
        var reviewed = DuplicateFileService.ReviewDestination(copy);
        Assert.Equal(DuplicateFileService.ReviewOutcome.Renamed,
            await DuplicateFileService.MoveForReviewAsync(group, keep, copy, reviewed));
        var sent = new List<string>();
        bool Send(string path) { sent.Add(path); File.Delete(path); return true; }

        Assert.False(await DuplicateFileService.RecycleReviewedAsync(group, keep, copy, keep, send: Send));
        var original = File.ReadAllBytes(keep);
        var stamp = File.GetLastWriteTimeUtc(keep);
        File.WriteAllBytes(keep, new byte[2 * Unit]);
        Assert.False(await DuplicateFileService.RecycleReviewedAsync(group, keep, copy, reviewed, send: Send));
        Assert.Empty(sent);
        File.WriteAllBytes(keep, original);
        File.SetLastWriteTimeUtc(keep, stamp);
        Assert.True(await DuplicateFileService.RecycleReviewedAsync(group, keep, copy, reviewed, send: Send));
        Assert.Equal(reviewed, Assert.Single(sent));
        Assert.True(File.Exists(keep));
    }

    [Fact]
    public void DownloadedToolNeedsAPublishedOrPinnedHash()
    {
        var bytes = new byte[] { 1, 2, 3 };
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        Assert.False(ViveToolService.IsVerifiedArchive(bytes, null));
        Assert.True(ViveToolService.IsVerifiedArchive(bytes, null, new[] { hash.ToLowerInvariant() }));
        Assert.True(ViveToolService.IsVerifiedArchive(bytes, "sha256:" + hash));
        Assert.False(ViveToolService.IsVerifiedArchive(bytes, "sha256:00", new[] { hash }));
        Assert.False(ViveToolService.IsVerifiedArchive(Array.Empty<byte>(), null, new[] { hash }));
        Assert.False(ViveToolService.IsVerifiedArchive(new byte[ViveToolService.MaxArchiveBytes + 1], null));
    }
}
