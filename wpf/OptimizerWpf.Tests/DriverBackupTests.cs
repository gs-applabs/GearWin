using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// H08: synthetic driver folders only; PnPUtil is never started.
public sealed class DriverBackupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gearwin-drv-" + Guid.NewGuid().ToString("N"));

    public DriverBackupTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "oem1"));
        File.WriteAllText(Path.Combine(_root, "oem1", "a.inf"), "[Version]");
        File.WriteAllText(Path.Combine(_root, "oem1", "a.sys"), "binary");
    }

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void UnchangedExportVerifiesAndAnyChangeIsRefused()
    {
        Assert.Equal(DriverBackupManifest.Check.Absent, DriverBackupManifest.Verify(_root));
        DriverBackupManifest.Write(_root);
        Assert.Equal(DriverBackupManifest.Check.Valid, DriverBackupManifest.Verify(_root));
        var extra = Path.Combine(_root, "oem1", "extra.inf");
        File.WriteAllText(extra, "[Version]");
        Assert.Equal(DriverBackupManifest.Check.Altered, DriverBackupManifest.Verify(_root));
        File.Delete(extra);
        File.WriteAllText(Path.Combine(_root, "oem1", "a.sys"), "binarY");
        Assert.Equal(DriverBackupManifest.Check.Altered, DriverBackupManifest.Verify(_root));
        File.Delete(Path.Combine(_root, "oem1", "a.sys"));
        Assert.Equal(DriverBackupManifest.Check.Altered, DriverBackupManifest.Verify(_root));
    }

    [Fact]
    public void OtherArchitectureAndBrokenManifestAreRefused()
    {
        DriverBackupManifest.Write(_root);
        var path = Path.Combine(_root, DriverBackupManifest.FileName);
        var text = File.ReadAllText(path);
        File.WriteAllText(path, System.Text.RegularExpressions.Regex.Replace(text, "\"Architecture\":\"[^\"]+\"", "\"Architecture\":\"Fixture\""));
        Assert.Equal(DriverBackupManifest.Check.WrongArchitecture, DriverBackupManifest.Verify(_root));
        File.WriteAllText(path, "{broken");
        Assert.Equal(DriverBackupManifest.Check.Altered, DriverBackupManifest.Verify(_root));
    }

    [Theory]
    [InlineData("Architecture", "null")]
    [InlineData("Windows", "null")]
    [InlineData("Sha256", "null")]
    [InlineData("Path", "null")]
    [InlineData("Sha256", "\"bad\"")]
    [InlineData("Length", "-1")]
    public void MalformedManifestFieldsAreRefused(string field, string replacement)
    {
        DriverBackupManifest.Write(_root);
        var path = Path.Combine(_root, DriverBackupManifest.FileName);
        var json = File.ReadAllText(path);
        var pattern = "\\\"" + field + "\\\":(?:\\\"[^\\\"]*\\\"|-?[0-9]+)";
        var changed = new System.Text.RegularExpressions.Regex(pattern).Replace(json, "\"" + field + "\":" + replacement, 1);
        Assert.NotEqual(json, changed);
        File.WriteAllText(path, changed);
        Assert.Equal(DriverBackupManifest.Check.Altered, DriverBackupManifest.Verify(_root));
    }

    [Fact]
    public void NullEntryIsRefused()
    {
        var path = Path.Combine(_root, DriverBackupManifest.FileName);
        var json = System.Text.Json.JsonSerializer.Serialize(new
        {
            Schema = 1,
            Architecture = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),
            Windows = Environment.OSVersion.Version.ToString(),
            Files = new object?[] { null }
        });
        File.WriteAllText(path, json);
        Assert.Equal(DriverBackupManifest.Check.Altered, DriverBackupManifest.Verify(_root));
    }

    [Fact]
    public void RestoreReviewRejectsChangedContentEvenWhenLegacyInfNamesAreUnchanged()
    {
        var before = DriverService.InspectDriverRestore(_root)!;
        Assert.NotNull(before);
        Assert.Equal(DriverBackupManifest.Check.Absent, before.Manifest);
        Assert.Single(before.InfPaths);
        Assert.True(before.Matches(DriverService.InspectDriverRestore(_root)));
        File.WriteAllText(Path.Combine(_root, "oem1", "a.sys"), "binarY");
        Assert.False(before.Matches(DriverService.InspectDriverRestore(_root)));
    }

    [Fact]
    public void ManifestReviewRejectsChangedPackageAndManifestReplacement()
    {
        DriverBackupManifest.Write(_root);
        var before = DriverService.InspectDriverRestore(_root)!;
        Assert.Equal(DriverBackupManifest.Check.Valid, before.Manifest);
        Assert.Null(before.LegacyContentDigest);
        File.WriteAllText(Path.Combine(_root, "oem1", "a.sys"), "changed");
        Assert.Null(DriverService.InspectDriverRestore(_root));
        File.Delete(Path.Combine(_root, DriverBackupManifest.FileName));
        DriverBackupManifest.Write(_root);
        Assert.False(before.Matches(DriverService.InspectDriverRestore(_root)));
    }

    [Fact]
    public void LegacyContentDigestDoesNotChangeWhenStagingAddsManifest()
    {
        var digest = DriverBackupManifest.ContentDigest(_root);
        DriverBackupManifest.Write(_root);
        Assert.Equal(digest, DriverBackupManifest.ContentDigest(_root));
    }

    [Fact]
    public void OneUpToDateOrFailingPackageDoesNotHideTheOthers()
    {
        var mixed = DriverService.Tally(new[] { 259, 0, 3010, 5 });
        Assert.Equal((2, 1, 1, true, false), (mixed.Applied, mixed.Unchanged, mixed.Failed, mixed.RestartRequired, mixed.Success));
        var current = DriverService.Tally(new[] { 259, 259 });
        Assert.True(current.Success);
        Assert.False(current.RestartRequired);
        Assert.False(DriverService.Tally(Array.Empty<int>()).Success);
    }
}
