using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace GearWin.Migration;

public sealed record EditorImportResult(bool Complete, string? OutputPath, int Imported, int Skipped, string Message, string? PreviewSha256 = null);

// First application-specific import: strictly allowlisted, inert editor preferences.
// No tasks, terminal commands, extensions, credentials, executable paths, or
// arbitrary settings. Never merges or overwrites an existing live file.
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

    private static string Target(string editor)
    {
        if (editor is not ("vscode" or "vscodium")) throw new ArgumentException("Supported editors: vscode, vscodium.");
        string root = OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
            : OperatingSystem.IsLinux() && LinuxTransferFile.Supported
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config")
                : throw new IOException("Unsupported platform.");
        if (!Path.IsPathFullyQualified(root)) throw new IOException("User configuration directory unavailable.");
        return Path.Combine(root, editor == "vscode" ? "Code" : "VSCodium", "User");
    }

    private static bool EditorRunning(string editor)
    {
        string[] names = editor == "vscode" ? new[] { "Code", "code", "code-insiders" } : new[] { "VSCodium", "codium" };
        foreach (var name in names)
        {
            var processes = Process.GetProcessesByName(name);
            try { if (processes.Length != 0) return true; }
            finally { foreach (var process in processes) process.Dispose(); }
        }
        return false;
    }

    public static EditorImportResult Import(string bundle, string relativeSettingsPath, string editor,
        bool previewOnly = true, CancellationToken ct = default, string? expectedPreviewSha256 = null)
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
            string target = Target(editor);
            output = Path.Combine(target, "settings.json");
            byte[] result = JsonSerializer.SerializeToUtf8Bytes(values, new JsonSerializerOptions { WriteIndented = true });
            string previewSha = Convert.ToHexString(SHA256.HashData(result));
            if (previewOnly) return new(true, output, imported, skipped,
                "Preview only; no settings written. Import requires a closed editor, existing ordinary User directory and absent settings.json.", previewSha);
            if (expectedPreviewSha256 != null && !string.Equals(expectedPreviewSha256, previewSha, StringComparison.Ordinal))
                throw new IOException("Approved preferences changed; preview again.");
            if (!Directory.Exists(target) || !FileTransfer.HasUnredirectedAncestors(target) || EditorRunning(editor))
                throw new IOException("Close the editor and select an installed editor with an ordinary User directory.");
            if (File.Exists(output) || Directory.Exists(output)) throw new IOException("Existing settings are never overwritten.");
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
            if (!FileTransfer.HasUnredirectedAncestors(target) || EditorRunning(editor))
                throw new IOException("Editor or destination changed before publication.");
            File.Move(temporary, output, overwrite: false);
            temporary = null;
            return new(true, output, imported, skipped, "Supported editor preferences imported into a previously absent settings file.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        { return new(false, temporary, imported, skipped, "Import canceled; any staging file is incomplete."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or JsonException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        { return new(false, temporary, imported, skipped, "Import incomplete: " + ex.Message); }
    }
}
