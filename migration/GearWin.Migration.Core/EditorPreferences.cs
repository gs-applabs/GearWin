using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace GearWin.Migration;

public sealed record EditorImportResult(bool Complete, string? OutputPath, int Imported, int Skipped, string Message, string? PreviewSha256 = null,
    bool Merges = false, string? BackupPath = null);

public enum EditorRestoreStatus { Restored, Nothing, ChangedSince, EditorOpen, Failed }

// First application-specific import: strictly allowlisted, inert editor preferences.
// No tasks, terminal commands, extensions, credentials, executable paths, or
// arbitrary settings are imported. An existing settings file is changed only when a
// merge is requested: its other values are kept, the original is backed up, and the
// merge can be undone while the file is unchanged.
public static class EditorPreferences
{
    private static readonly HashSet<string> BooleanKeys = new(StringComparer.Ordinal)
    {
        "editor.minimap.enabled", "editor.insertSpaces",
        "editor.detectIndentation", "editor.smoothScrolling",
        "editor.bracketPairColorization.enabled",
        "editor.guides.indentation", "editor.guides.bracketPairs",
        "files.trimTrailingWhitespace", "files.insertFinalNewline", "workbench.editor.enablePreview"
    };
    private static bool IsAllowed(string key, JsonElement v)
    {
        if (BooleanKeys.Contains(key))
            return v.ValueKind is JsonValueKind.True or JsonValueKind.False;
        if (key is "editor.fontSize" or "editor.lineHeight" or "editor.tabSize" or "editor.wordWrapColumn")
        {
            if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int n)) return false;
            return key switch { "editor.fontSize" => n is >= 6 and <= 72,
                "editor.lineHeight" => n is >= 0 and <= 120, "editor.tabSize" => n is >= 1 and <= 16,
                _ => n is >= 20 and <= 500 };
        }
        if (v.ValueKind != JsonValueKind.String) return false;
        string? value = v.GetString();
        return key switch
        {
            "editor.wordWrap" => value is "off" or "on" or "wordWrapColumn" or "bounded",
            "editor.lineNumbers" => value is "off" or "on" or "relative" or "interval",
            "editor.renderWhitespace" => value is "none" or "boundary" or "selection" or "trailing" or "all",
            "editor.cursorStyle" => value is "line" or "block" or "underline" or "line-thin" or "block-outline" or "underline-thin",
            "files.eol" => value is "\n" or "\r\n" or "auto",
            _ => false
        };
    }

    private const string CreatedMarker = "settings.json.gearwin-created-";
    private const string BackupMarker = "settings.json.gearwin-before-";
    private const int MaxSettingsBytes = 1024 * 1024;

    public static IReadOnlyList<string> SupportedEditors { get; } = new[] { "vscode", "vscode-insiders", "vscodium", "cursor" };

    private static string FolderName(string editor) => editor switch
    {
        "vscode" => "Code", "vscode-insiders" => "Code - Insiders", "vscodium" => "VSCodium", "cursor" => "Cursor",
        _ => throw new ArgumentException("Supported editors: " + string.Join(", ", SupportedEditors) + ".")
    };

    private static string Target(string editor)
    {
        var folder = FolderName(editor);
        string root = OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
            : OperatingSystem.IsLinux() && LinuxTransferFile.Supported
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config")
                : throw new IOException("Unsupported platform.");
        if (!Path.IsPathFullyQualified(root)) throw new IOException("User configuration directory unavailable.");
        return Path.Combine(root, folder, "User");
    }

    private static bool EditorRunning(string editor)
    {
        string[] names = editor switch
        {
            "vscode" => new[] { "Code", "code" }, "vscode-insiders" => new[] { "Code - Insiders", "code-insiders" },
            "vscodium" => new[] { "VSCodium", "codium" }, _ => new[] { "Cursor", "cursor" }
        };
        foreach (var name in names)
        {
            var processes = Process.GetProcessesByName(name);
            try { if (processes.Length != 0) return true; }
            finally { foreach (var process in processes) process.Dispose(); }
        }
        return false;
    }

    public static EditorImportResult Import(string bundle, string relativeSettingsPath, string editor,
        bool previewOnly = true, CancellationToken ct = default, string? expectedPreviewSha256 = null, bool mergeExisting = false)
        => Import(bundle, relativeSettingsPath, editor, () => Target(editor), () => EditorRunning(editor),
            previewOnly, ct, expectedPreviewSha256, mergeExisting);

    internal static EditorImportResult Import(string bundle, string relativeSettingsPath, string editor,
        Func<string> targetDirectory, Func<bool> running, bool previewOnly = true, CancellationToken ct = default,
        string? expectedPreviewSha256 = null, bool mergeExisting = false)
    {
        string? output = null;
        string? temporary = null;
        int imported = 0, skipped = 0;
        try
        {
            ct.ThrowIfCancellationRequested();
            var parts = ArchiveRecovery.SafeSegments(relativeSettingsPath);
            if (parts.Length < 2 || parts[^1] != "settings.json")
                throw new ArgumentException("Select the relative settings.json path from the verified bundle.");
            var manifest = ProfileIntegrity.Read(bundle);
            var entry = manifest.Entries.SingleOrDefault(e => e.Path == relativeSettingsPath && !e.Directory);
            if (entry == null || entry.Bytes is <= 0 or > 1024 * 1024)
                throw new IOException("Settings file missing or outside supported size.");
            ProfileIntegrity.VerifyAgainst(bundle, manifest, ct);
            string source = parts.Aggregate(bundle, Path.Combine);
            if (!FileTransfer.HasUnredirectedAncestors(Path.GetDirectoryName(source)!))
                throw new IOException("Settings source redirected.");
            byte[] data = new byte[(int)entry.Bytes];
            using (var stream = TransferFileAccess.OpenRegularRead(source))
            {
                stream.ReadExactly(data);
                if (stream.ReadByte() != -1 || !string.Equals(Convert.ToHexString(SHA256.HashData(data)), entry.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Settings contents changed.");
            }
            using var json = JsonDocument.Parse(data, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (json.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Settings must be a JSON object.");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var values = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var prop in json.RootElement.EnumerateObject())
            {
                ct.ThrowIfCancellationRequested();
                if (!seen.Add(prop.Name)) throw new InvalidDataException("Duplicate editor preference.");
                if (IsAllowed(prop.Name, prop.Value)) values.Add(prop.Name, prop.Value);
                else skipped++;
            }
            imported = values.Count;
            if (imported == 0) throw new InvalidDataException("No supported preferences found.");
            FolderName(editor);
            string target = targetDirectory();
            output = Path.Combine(target, "settings.json");
            byte[]? existing = mergeExisting && File.Exists(output) ? ReadSettings(output) : null;
            byte[] result = existing == null
                ? JsonSerializer.SerializeToUtf8Bytes(values, new JsonSerializerOptions { WriteIndented = true })
                : Merge(existing, values);
            string previewSha = Convert.ToHexString(SHA256.HashData(result));
            if (previewOnly) return new(true, output, imported, skipped, existing == null
                ? "Preview only; no settings written. Import requires a closed editor, existing ordinary User directory and absent settings.json."
                : "Preview only; no settings written. The existing settings.json would be merged and backed up; its comments are not kept.",
                previewSha, existing != null);
            if (expectedPreviewSha256 != null && !string.Equals(expectedPreviewSha256, previewSha, StringComparison.Ordinal))
                throw new IOException("Approved preferences changed; preview again.");
            if (!Directory.Exists(target) || !FileTransfer.HasUnredirectedAncestors(target) || running())
                throw new IOException("Close the editor and select an installed editor with an ordinary User directory.");
            if (Directory.Exists(output) || (existing == null && File.Exists(output)))
                throw new IOException("Existing settings are never overwritten.");
            temporary = Path.Combine(target, ".gearwin-" + Guid.NewGuid().ToString("N") + ".incomplete");
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(result); stream.Flush(flushToDisk: true); }
            using (var readback = TransferFileAccess.OpenRegularRead(temporary))
            {
                byte[] observed = new byte[result.Length];
                readback.ReadExactly(observed);
                if (readback.ReadByte() != -1 || !observed.AsSpan().SequenceEqual(result)) throw new IOException("Settings readback failed.");
            }
            ct.ThrowIfCancellationRequested();
            if (!FileTransfer.HasUnredirectedAncestors(target) || running())
                throw new IOException("Editor or destination changed before publication.");
            // The name carries the hash of what is written, so an undo never discards later edits.
            var stamp = previewSha + "-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", System.Globalization.CultureInfo.InvariantCulture);
            string backup;
            if (existing == null)
            {
                File.Move(temporary, output, overwrite: false);
                temporary = null;
                backup = Path.Combine(target, CreatedMarker + stamp);
                new FileStream(backup, FileMode.CreateNew, FileAccess.Write, FileShare.None).Dispose();
                return new(true, output, imported, skipped, "Supported editor preferences imported into a previously absent settings file.",
                    BackupPath: backup);
            }
            if (!ReadSettings(output).AsSpan().SequenceEqual(existing)) throw new IOException("Existing settings changed during the merge.");
            backup = Path.Combine(target, BackupMarker + stamp);
            File.Replace(temporary, output, backup);
            temporary = null;
            return new(true, output, imported, skipped, "Supported editor preferences merged; the previous settings file was backed up.",
                Merges: true, BackupPath: backup);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        { return new(false, temporary, imported, skipped, "Import canceled; any staging file is incomplete."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or JsonException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        { return new(false, temporary, imported, skipped, "Import incomplete: " + ex.Message); }
    }

    private static byte[] ReadSettings(string path)
    {
        using var stream = TransferFileAccess.OpenRegularRead(path);
        if (stream.Length > MaxSettingsBytes) throw new IOException("Existing settings file is too large.");
        var data = new byte[(int)stream.Length];
        stream.ReadExactly(data);
        return data;
    }

    // Existing values keep their order; imported values replace or follow them.
    private static byte[] Merge(byte[] existing, IReadOnlyDictionary<string, JsonElement> imported)
    {
        var text = existing.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) ? existing.AsMemory(3) : existing.AsMemory();
        using var current = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (current.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Existing settings must be a JSON object.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            foreach (var property in current.RootElement.EnumerateObject())
            {
                if (!seen.Add(property.Name)) throw new InvalidDataException("Existing settings repeat a preference.");
                writer.WritePropertyName(property.Name);
                (imported.TryGetValue(property.Name, out var replacement) ? replacement : property.Value).WriteTo(writer);
            }
            foreach (var (name, value) in imported)
                if (!seen.Contains(name)) { writer.WritePropertyName(name); value.WriteTo(writer); }
            writer.WriteEndObject();
        }
        return buffer.ToArray();
    }

    public static EditorRestoreStatus Restore(string editor) => Restore(() => Target(editor), () => EditorRunning(editor));

    // Undoes the last import only while the settings file is exactly what that import wrote.
    internal static EditorRestoreStatus Restore(Func<string> targetDirectory, Func<bool> running)
    {
        try
        {
            var target = targetDirectory();
            if (!Directory.Exists(target) || !FileTransfer.HasUnredirectedAncestors(target)) return EditorRestoreStatus.Nothing;
            var markers = Directory.EnumerateFiles(target, "settings.json.gearwin-*")
                .Select(path => (Path: path, Name: Path.GetFileName(path)))
                .Where(m => m.Name.StartsWith(CreatedMarker, StringComparison.Ordinal) || m.Name.StartsWith(BackupMarker, StringComparison.Ordinal))
                .OrderByDescending(m => m.Name[(m.Name.LastIndexOf('-') + 1)..], StringComparer.Ordinal).ToList();
            if (markers.Count == 0) return EditorRestoreStatus.Nothing;
            if (running()) return EditorRestoreStatus.EditorOpen;
            var latest = markers[0];
            var settings = Path.Combine(target, "settings.json");
            if (!File.Exists(settings)) return EditorRestoreStatus.ChangedSince;
            bool created = latest.Name.StartsWith(CreatedMarker, StringComparison.Ordinal);
            var written = latest.Name[(created ? CreatedMarker : BackupMarker).Length..].Split('-')[0];
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(ReadSettings(settings))), written, StringComparison.OrdinalIgnoreCase))
                return EditorRestoreStatus.ChangedSince;
            if (created) { File.Delete(settings); File.Delete(latest.Path); }
            else File.Replace(latest.Path, settings, null);
            return EditorRestoreStatus.Restored;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        { return EditorRestoreStatus.Failed; }
    }
}
