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
