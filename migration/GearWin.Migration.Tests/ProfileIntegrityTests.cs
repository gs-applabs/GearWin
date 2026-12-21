using System.IO.Compression;
using System.Runtime.InteropServices;
using GearWin.Migration;

namespace GearWin.Migration.Tests;

public sealed class ProfileIntegrityTests
{
    private static bool Supported => OperatingSystem.IsWindows() ||
        OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64;

    [Fact]
    public void ProfileRoundtripVerifiesAllEntriesAndStagesWithoutOverwriting()
    {
        if (!Supported) return;
        var root = Path.Combine(Path.GetTempPath(), "gearwin-profile-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string source = Path.Combine(root, "settings");
            string saves = Path.Combine(root, "saves");
            string destination = Path.Combine(root, "destination");
            string receive = Path.Combine(root, "receive");
            Directory.CreateDirectory(Path.Combine(source, "empty"));
            Directory.CreateDirectory(saves);
            Directory.CreateDirectory(destination);
            Directory.CreateDirectory(receive);
            File.WriteAllText(Path.Combine(source, "settings.txt"), "settings");
            File.WriteAllText(Path.Combine(saves, "save.dat"), "save");
            File.WriteAllText(Path.Combine(receive, "keep.txt"), "untouched");
            var exported = ProfileBundle.CopySelectedFolders(new[] { source, saves }, destination);
            Assert.True(exported.Complete, exported.Message);
            var verified = ProfileIntegrity.Verify(exported.OutputDirectory!);
            Assert.True(verified.Complete, verified.Message);
            Assert.Equal(2L, verified.Files);
            var rehearsal = ProfileBundle.Rehearse(exported.OutputDirectory!, receive);
            Assert.True(rehearsal.Ready);
            Assert.False(rehearsal.DestinationWritten);
            Assert.Equal(2L, rehearsal.SourceIntegrity.Files);
            Assert.Equal(3L, rehearsal.DestinationCheck!.FileCount);
            Assert.Single(Directory.GetFileSystemEntries(receive));
            Assert.False(ProfileBundle.Rehearse(exported.OutputDirectory!, exported.OutputDirectory!).Ready);
            Assert.Single(Directory.GetFileSystemEntries(receive));
            var imported = ProfileBundle.StageVerifiedBundle(exported.OutputDirectory!, receive);
            Assert.True(imported.Complete, imported.Message);
            Assert.True(ProfileIntegrity.Verify(imported.OutputDirectory!).Complete);
            Assert.Equal("untouched", File.ReadAllText(Path.Combine(receive, "keep.txt")));
            Assert.True(Directory.Exists(Path.Combine(imported.OutputDirectory!, "folder-01", "empty")));
            Assert.Equal("save", File.ReadAllText(Path.Combine(imported.OutputDirectory!, "folder-02", "save.dat")));
            File.WriteAllText(Path.Combine(exported.OutputDirectory!, "folder-01", "settings.txt"), "changed!");
            Assert.False(ProfileIntegrity.Verify(exported.OutputDirectory!).Complete);
            var rejected = ProfileBundle.Rehearse(exported.OutputDirectory!, receive);
            Assert.False(rejected.Ready);
            Assert.Null(rejected.DestinationCheck);
            Assert.False(ProfileBundle.StageVerifiedBundle(exported.OutputDirectory!, receive).Complete);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void CancelledRehearsalDoesNotInspectOrWriteDestination()
    {
        Assert.Throws<OperationCanceledException>(() =>
            ProfileBundle.Rehearse("invalid-source", "invalid-destination", new CancellationToken(true)));
    }

    [Fact]
    public void ExtraFileAndMissingEmptyDirectoryInvalidateBundle()
    {
        if (!Supported) return;
        var root = Path.Combine(Path.GetTempPath(), "gearwin-profile-extra-" + Guid.NewGuid().ToString("N"));
        try
        {
            var source = Path.Combine(root, "source");
            var destination = Path.Combine(root, "destination");
            Directory.CreateDirectory(Path.Combine(source, "empty"));
            Directory.CreateDirectory(destination);
            var result = ProfileBundle.CopySelectedFolders(new[] { source }, destination);
            Assert.True(result.Complete, result.Message);
            var extra = Path.Combine(result.OutputDirectory!, "folder-01", "extra");
            File.WriteAllText(extra, "");
            Assert.False(ProfileIntegrity.Verify(result.OutputDirectory!).Complete);
            File.Delete(extra);
            Assert.True(ProfileIntegrity.Verify(result.OutputDirectory!).Complete);
            Directory.Delete(Path.Combine(result.OutputDirectory!, "folder-01", "empty"));
            Assert.False(ProfileIntegrity.Verify(result.OutputDirectory!).Complete);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("CON.txt")]
    [InlineData("folder/file.txt:stream")]
    [InlineData("folder/../file")]
    public void ArchiveRejectsUnsafeEntriesBeforeCreatingOutput(string entry)
    {
        if (!Supported) return;
        var root = Path.Combine(Path.GetTempPath(), "gearwin-archive-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var destination = Path.Combine(root, "destination");
            Directory.CreateDirectory(destination);
            var zip = Path.Combine(root, "test.zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(archive.CreateEntry(entry).Open()))
                writer.Write("data");
            var result = ArchiveRecovery.ExtractToNewFolder(zip, destination);
            Assert.False(result.Complete);
            Assert.Empty(Directory.GetFileSystemEntries(destination));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void EditorPreferencePreviewFiltersCommandsAndRejectsChangedBundle()
    {
        if (!Supported) return;
        var root = Path.Combine(Path.GetTempPath(), "gearwin-editor-preview-" + Guid.NewGuid().ToString("N"));
        try
        {
            var source = Path.Combine(root, "source");
            var destination = Path.Combine(root, "destination");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(destination);
            File.WriteAllText(Path.Combine(source, "settings.json"), """
            {
                // User editor preferences
                "editor.fontSize": 16,
                "editor.wordWrap": "on",
                "editor.tabSize": 999,
                "terminal.integrated.profiles.windows": { "custom": { "path": "example.exe" } },
                "workbench.colorCustomizations": {},
            }
            """);
            var bundle = ProfileBundle.CopySelectedFolders(new[] { source }, destination);
            Assert.True(bundle.Complete, bundle.Message);
            var preview = EditorPreferences.Import(bundle.OutputDirectory!, "folder-01/settings.json", "vscode");
            Assert.True(preview.Complete, preview.Message);
            Assert.Equal(2, preview.Imported);
            Assert.Equal(3, preview.Skipped);
            Assert.NotNull(preview.PreviewSha256);
            // Reject before touching the actual user's editor directory.
            var changedApproval = EditorPreferences.Import(bundle.OutputDirectory!, "folder-01/settings.json", "vscode",
                previewOnly: false, expectedPreviewSha256: new string('0', 64));
            Assert.False(changedApproval.Complete);
            Assert.Contains("preview again", changedApproval.Message);
            File.WriteAllText(Path.Combine(bundle.OutputDirectory!, "folder-01", "settings.json"), "{}");
            Assert.False(EditorPreferences.Import(bundle.OutputDirectory!, "folder-01/settings.json", "vscode").Complete);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

}
