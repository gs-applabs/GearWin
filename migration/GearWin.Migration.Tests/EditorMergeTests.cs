using System.Text.Json;
using GearWin.Migration;
using Xunit;

namespace GearWin.Migration.Tests;

public class EditorMergeTests
{
    [Fact]
    public void AMergeKeepsOtherSettingsBacksUpAndCanBeUndone()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new Fixture("{ \"editor.fontSize\": 16, \"terminal.integrated.shell.windows\": \"x.exe\" }");
        const string original = "// mine\n{ \"workbench.colorTheme\": \"Dark\", \"editor.fontSize\": 12, }";
        File.WriteAllText(fixture.Settings, original);

        Assert.False(fixture.Import(previewOnly: false, merge: false).Complete);
        var preview = fixture.Import(previewOnly: true, merge: true);
        Assert.True(preview.Complete, preview.Message);
        Assert.True(preview.Merges);
        Assert.Equal(original, File.ReadAllText(fixture.Settings));

        var imported = fixture.Import(previewOnly: false, merge: true, expected: preview.PreviewSha256);
        Assert.True(imported.Complete, imported.Message);
        using (var merged = JsonDocument.Parse(File.ReadAllText(fixture.Settings)))
        {
            Assert.Equal(16, merged.RootElement.GetProperty("editor.fontSize").GetInt32());
            Assert.Equal("Dark", merged.RootElement.GetProperty("workbench.colorTheme").GetString());
            Assert.False(merged.RootElement.TryGetProperty("terminal.integrated.shell.windows", out _));
        }
        Assert.Equal(original, File.ReadAllText(imported.BackupPath!));

        Assert.Equal(EditorRestoreStatus.EditorOpen, EditorPreferences.Restore(() => fixture.Target, () => true));
        Assert.Equal(EditorRestoreStatus.Restored, EditorPreferences.Restore(() => fixture.Target, () => false));
        Assert.Equal(original, File.ReadAllText(fixture.Settings));
        Assert.Equal(EditorRestoreStatus.Nothing, EditorPreferences.Restore(() => fixture.Target, () => false));
    }

    [Fact]
    public void LaterEditsAreNeverUndone()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new Fixture("{ \"editor.tabSize\": 2 }");
        File.WriteAllText(fixture.Settings, "{}");
        Assert.True(fixture.Import(previewOnly: false, merge: true).Complete);
        File.WriteAllText(fixture.Settings, "{ \"editor.tabSize\": 8 }");
        Assert.Equal(EditorRestoreStatus.ChangedSince, EditorPreferences.Restore(() => fixture.Target, () => false));
        Assert.Contains("8", File.ReadAllText(fixture.Settings));
    }

    [Fact]
    public void AnImportIntoAnEmptyProfileIsUndoneByRemovingTheNewFile()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new Fixture("{ \"editor.tabSize\": 2 }");
        Assert.True(fixture.Import(previewOnly: false, merge: true).Complete);
        Assert.True(File.Exists(fixture.Settings));
        Assert.Equal(EditorRestoreStatus.Restored, EditorPreferences.Restore(() => fixture.Target, () => false));
        Assert.False(File.Exists(fixture.Settings));
        Assert.Empty(Directory.GetFiles(fixture.Target));
    }

    [Fact]
    public void AChangeBetweenPreviewAndImportIsRefused()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var fixture = new Fixture("{ \"editor.tabSize\": 2 }");
        File.WriteAllText(fixture.Settings, "{ \"a\": 1 }");
        var preview = fixture.Import(previewOnly: true, merge: true);
        File.WriteAllText(fixture.Settings, "{ \"a\": 2 }");
        Assert.False(fixture.Import(previewOnly: false, merge: true, expected: preview.PreviewSha256).Complete);
        Assert.Equal("{ \"a\": 2 }", File.ReadAllText(fixture.Settings));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "gearwin-editor-merge-" + Guid.NewGuid().ToString("N"));
        private readonly string _bundle;
        internal string Target { get; }
        internal string Settings => Path.Combine(Target, "settings.json");

        internal Fixture(string bundled)
        {
            var source = Path.Combine(_root, "source");
            Target = Path.Combine(_root, "target");
            Directory.CreateDirectory(source); Directory.CreateDirectory(Target);
            File.WriteAllText(Path.Combine(source, "settings.json"), bundled);
            var bundles = Path.Combine(_root, "bundles");
            Directory.CreateDirectory(bundles);
            var bundle = ProfileBundle.CopySelectedFolders(new[] { source }, bundles);
            Assert.True(bundle.Complete, bundle.Message);
            _bundle = bundle.OutputDirectory!;
        }

        internal EditorImportResult Import(bool previewOnly, bool merge, string? expected = null) =>
            EditorPreferences.Import(_bundle, "folder-01/settings.json", "vscode", () => Target, () => false,
                previewOnly, default, expected, merge);

        public void Dispose() => Directory.Delete(_root, true);
    }
}
