using System.Diagnostics;
using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// F02: disposable temporary files and junctions only.
public sealed class ShredRaceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gearwin-shred-" + Guid.NewGuid().ToString("N"));

    public ShredRaceTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        var junction = Path.Combine(_root, "work");
        if (Directory.Exists(junction) && (File.GetAttributes(junction) & FileAttributes.ReparsePoint) != 0)
            Directory.Delete(junction);
        Directory.Delete(_root, true);
    }

    [Fact]
    public async Task FailureDuringOverwriteIsReportedAsPossiblyChangedAndKeepsTheFile()
    {
        var path = Path.Combine(_root, "big.bin");
        File.WriteAllBytes(path, new byte[300_000]);
        var outcome = await FileShredderService.ShredDetailedAsync(path,
            afterWrite: written => throw new IOException("injected after " + written));
        Assert.Equal(FileShredderService.ShredOutcome.ContentsPossiblyChanged, outcome);
        Assert.True(File.Exists(path));
        Assert.Equal(300_000, new FileInfo(path).Length);
    }

    [Fact]
    public async Task ParentSwappedForJunctionAfterSelectionLeavesTheOtherFileUntouched()
    {
        var work = Directory.CreateDirectory(Path.Combine(_root, "work")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(_root, "other")).FullName;
        var selected = Path.Combine(work, "a.bin");
        var victim = Path.Combine(other, "a.bin");
        File.WriteAllText(selected, "selected");
        File.WriteAllText(victim, "keep me!");
        var outcome = await FileShredderService.ShredDetailedAsync(selected, beforeOpen: () =>
        {
            Directory.Move(work, Path.Combine(_root, "moved"));
            var start = new ProcessStartInfo(SystemExecutables.System32("cmd.exe")) { CreateNoWindow = true, UseShellExecute = false };
            foreach (var argument in new[] { "/c", "mklink", "/J", work, other }) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        });
        Assert.Equal(FileShredderService.ShredOutcome.Rejected, outcome);
        Assert.Equal("keep me!", File.ReadAllText(victim));
        Assert.Equal("selected", File.ReadAllText(Path.Combine(_root, "moved", "a.bin")));
    }
}
