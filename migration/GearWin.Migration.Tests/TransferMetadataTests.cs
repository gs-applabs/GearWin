using System;
using System.IO;
using GearWin.Migration;
using Xunit;

namespace GearWin.Migration.Tests;

public sealed class TransferMetadataTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gearwin-meta-" + Guid.NewGuid().ToString("N"));

    public TransferMetadataTests() => Directory.CreateDirectory(Path.Combine(_root, "from", "inner"));

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void CopyKeepsFileAndFolderTimesAndReportsUncopiedStreams()
    {
        if (!OperatingSystem.IsWindows()) return;
        var source = Path.Combine(_root, "from");
        var file = Path.Combine(source, "inner", "a.txt");
        File.WriteAllText(file, "alpha");
        var stamp = new DateTime(2019, 3, 4, 5, 6, 8, DateTimeKind.Utc);
        File.WriteAllText(file + ":note", "stream");
        File.SetLastWriteTimeUtc(file, stamp);
        File.SetCreationTimeUtc(file, stamp.AddDays(-1));
        Directory.SetLastWriteTimeUtc(Path.Combine(source, "inner"), stamp);
        Directory.SetLastWriteTimeUtc(source, stamp);
        var target = Path.Combine(_root, "to");
        Directory.CreateDirectory(target);

        var result = FileTransfer.CopyToNewFolder(source, target);

        Assert.True(result.Complete, result.Message);
        var copy = Path.Combine(result.OutputDirectory!, "inner", "a.txt");
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(copy));
        Assert.Equal(stamp.AddDays(-1), File.GetCreationTimeUtc(copy));
        Assert.Equal(stamp, Directory.GetLastWriteTimeUtc(Path.Combine(result.OutputDirectory!, "inner")));
        Assert.Equal(stamp, Directory.GetLastWriteTimeUtc(result.OutputDirectory!));
        Assert.Contains("1 files have alternate data streams", result.Message);
        Assert.False(File.Exists(copy + ":note"));
    }
}
