using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ModPackagePreflightTests
{
    private static MemoryStream Zip(params string[] names)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var name in names)
            {
                var entry = zip.CreateEntry(name);
                using var output = entry.Open();
                if (!name.EndsWith('/')) output.WriteByte(42);
            }
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void ReportsNewExistingAndBlockedWithoutExtracting()
    {
        using var stream = Zip("assets/", "assets/a.txt", "assets/b.txt", "assets/c.txt");
        var result = ModPackagePreflight.Inspect(stream, p => p switch
        {
            "assets/a.txt" => ModPackagePreflight.TargetState.New,
            "assets/b.txt" => ModPackagePreflight.TargetState.ExistingFile,
            _ => ModPackagePreflight.TargetState.Blocked
        });
        Assert.Equal(3, result.Files.Count);
        Assert.Equal(3L, result.Bytes);
        Assert.Equal(1, result.Conflicts);
        Assert.Equal(1, result.Blocked);
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("mods/../../outside.txt")]
    [InlineData("/absolute.txt")]
    [InlineData("C:/absolute.txt")]
    [InlineData("mods\\file.txt")]
    [InlineData("mods/file.txt:stream")]
    [InlineData("mods/CON.txt")]
    [InlineData("mods/file.txt.")]
    [InlineData("mods/file.txt ")]
    [InlineData("mods//file.txt")]
    public void RejectsUnsafeArchiveNames(string name)
    {
        Assert.Null(ModPackagePreflight.RelativePath(name, false));
        using var stream = Zip(name);
        Assert.Throws<InvalidDataException>(() =>
            ModPackagePreflight.Inspect(stream, _ => ModPackagePreflight.TargetState.New));
    }

    [Theory]
    [InlineData("Mods/a.txt", "mods/A.txt")]
    [InlineData("mods", "mods/a.txt")]
    [InlineData("mods/a.txt", "mods")]
    public void RejectsDuplicateAndFileDirectoryCollisions(string first, string second)
    {
        using var stream = Zip(first, second);
        Assert.Throws<InvalidDataException>(() =>
            ModPackagePreflight.Inspect(stream, _ => ModPackagePreflight.TargetState.New));
    }

    [Fact]
    public void RejectsLinkEntriesAndHonorsCancellation()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("mods/link");
            entry.ExternalAttributes = unchecked((int)0xA1FF0000);
            using var output = entry.Open();
            output.WriteByte(1);
        }
        stream.Position = 0;
        Assert.Throws<InvalidDataException>(() =>
            ModPackagePreflight.Inspect(stream, _ => ModPackagePreflight.TargetState.New));
        using var normal = Zip("safe.txt");
        Assert.Throws<OperationCanceledException>(() =>
            ModPackagePreflight.Inspect(normal, _ => ModPackagePreflight.TargetState.New, new CancellationToken(true)));
    }
}
