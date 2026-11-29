using System.Security.Cryptography;
using System.Text.Json;

namespace GearWin.Migration;

public sealed record ProfileEntry(string Path, bool Directory, long Bytes, string? Sha256);
public sealed record ProfileManifest(int Schema, string Scope, IReadOnlyList<ProfileFolderResult> Folders, IReadOnlyList<ProfileEntry> Entries);
public sealed record ProfileVerification(bool Complete, long Files, long Bytes, string Message);

// Integrity metadata, not an authenticated signature. Verify the entire tree,
// including unexpected extra files, before allowing a profile to be staged.
public static class ProfileIntegrity
{
    internal const string ManifestName = "gearwin-profile.json";
    private const int MaxEntries = 100000;
    private const int MaxManifestBytes = 64 * 1024 * 1024;
    private const string Scope = "Selected folder contents only; no automatic import or live settings changes.";

    internal static IReadOnlyList<ProfileEntry> Snapshot(string root, CancellationToken ct)
    {
        if (!Path.IsPathFullyQualified(root) || !FileTransfer.HasUnredirectedAncestors(root))
            throw new IOException("Invalid or redirected profile root.");
        var entries = new List<ProfileEntry>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(root);
        var buffer = new byte[128 * 1024];
        while (pending.TryPop(out string? dir))
        {
            ct.ThrowIfCancellationRequested();
            if (!FileTransfer.HasUnredirectedAncestors(dir)) throw new IOException("Profile directory redirected.");
            foreach (var path in Directory.EnumerateFileSystemEntries(dir))
            {
                ct.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
                if (relative == ManifestName) continue;
                ArchiveRecovery.SafeSegments(relative);
                if (!paths.Add(relative) || paths.Count > MaxEntries) throw new IOException("Duplicate or excessive profile paths.");
                var attrs = File.GetAttributes(path);
                bool directory = (attrs & FileAttributes.Directory) != 0;
                if ((attrs & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0 ||
                    (OperatingSystem.IsLinux() && !LinuxTransferFile.IsExpectedType(path, directory)))
                    throw new IOException("Profile contains linked or unsupported entries.");
                if (directory)
                {
                    entries.Add(new(relative, true, 0, null));
                    pending.Push(path);
                    continue;
                }
                var info = new FileInfo(path);
                long length = info.Length;
                DateTime modified = info.LastWriteTimeUtc;
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                using var input = OperatingSystem.IsLinux() ? LinuxTransferFile.OpenRegularRead(path) :
                    new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                long read = 0;
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) != 0)
                {
                    ct.ThrowIfCancellationRequested();
                    read = checked(read + n);
                    if (read > length) throw new IOException("Profile file grew during verification.");
                    hash.AppendData(buffer, 0, n);
                }
                info.Refresh();
                if (read != length || info.Length != length || info.LastWriteTimeUtc != modified)
                    throw new IOException("Profile file changed during verification.");
                entries.Add(new(relative, false, read, Convert.ToHexString(hash.GetHashAndReset())));
            }
        }
        return entries.OrderBy(e => e.Path, StringComparer.Ordinal).ToArray();
    }

    internal static ProfileManifest Create(string root, IReadOnlyList<ProfileFolderResult> folders, CancellationToken ct)
    {
        var document = new ProfileManifest(2, Scope, folders, Snapshot(root, ct));
        Validate(document);
        return document;
    }

    private static void Validate(ProfileManifest document)
    {
        if (document.Schema != 2 || document.Scope != Scope || document.Folders is null ||
            document.Folders.Count is < 1 or > 16 || document.Entries is null || document.Entries.Count > MaxEntries)
            throw new InvalidDataException("Unsupported or incomplete profile manifest.");
        var roots = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < document.Folders.Count; i++)
        {
            var f = document.Folders[i];
            if (f is null || f.Folder != "folder-" + (i + 1).ToString("D2", System.Globalization.CultureInfo.InvariantCulture) ||
                string.IsNullOrWhiteSpace(f.Label) || f.Label.Length > 255 || f.Label.Any(char.IsControl) ||
                f.Files < 0 || f.Bytes < 0 || !roots.Add(f.Folder))
                throw new InvalidDataException("Invalid profile folder record.");
        }
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in document.Entries)
        {
            if (e is null || string.IsNullOrEmpty(e.Path)) throw new InvalidDataException("Missing profile path.");
            var segments = ArchiveRecovery.SafeSegments(e.Path);
            if (!roots.Contains(segments[0]) || !unique.Add(e.Path) || e.Bytes < 0 ||
                (e.Directory ? e.Bytes != 0 || e.Sha256 != null :
                    e.Sha256 is not { Length: 64 } || !e.Sha256.All(Uri.IsHexDigit)))
                throw new InvalidDataException("Invalid profile entry.");
        }
        foreach (var f in document.Folders)
        {
            if (!document.Entries.Any(e => e.Path == f.Folder && e.Directory))
                throw new InvalidDataException("Missing profile folder.");
            var children = document.Entries.Where(e => !e.Directory && e.Path.StartsWith(f.Folder + "/", StringComparison.Ordinal));
            if (children.LongCount() != f.Files || children.Sum(e => e.Bytes) != f.Bytes)
                throw new InvalidDataException("Profile totals differ from manifest.");
        }
    }

    internal static ProfileManifest Read(string root)
    {
        if (!Path.IsPathFullyQualified(root) || !FileTransfer.HasUnredirectedAncestors(root) ||
            Path.GetFileName(Path.TrimEndingDirectorySeparator(root)).EndsWith(".incomplete", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Select a complete ordinary profile folder.");
        string path = Path.Combine(root, ManifestName);
        if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) != 0)
            throw new IOException("Profile manifest is not a regular file.");
        using var stream = OperatingSystem.IsLinux() ? LinuxTransferFile.OpenRegularRead(path) :
            new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is <= 0 or > MaxManifestBytes) throw new InvalidDataException("Profile manifest size outside limits.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new IOException("Profile manifest changed.");
        using var json = JsonDocument.Parse(bytes);
        RejectDuplicates(json.RootElement);
        var manifest = JsonSerializer.Deserialize<ProfileManifest>(bytes) ?? throw new InvalidDataException("Missing profile manifest.");
        Validate(manifest);
        return manifest;
    }

    private static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate manifest property.");
                RejectDuplicates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var child in element.EnumerateArray()) RejectDuplicates(child);
    }

    internal static void VerifyAgainst(string root, ProfileManifest expected, CancellationToken ct)
    {
        var actual = Snapshot(root, ct);
        if (!actual.SequenceEqual(expected.Entries.OrderBy(e => e.Path, StringComparer.Ordinal)))
            throw new InvalidDataException("Profile contents differ from the manifest (missing, added or changed entries).");
    }

    public static ProfileVerification Verify(string root, CancellationToken ct = default)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            var expected = Read(root);
            VerifyAgainst(root, expected, ct);
            if (JsonSerializer.Serialize(Read(root)) != JsonSerializer.Serialize(expected))
                throw new IOException("Manifest changed during verification.");
            return new(true, expected.Folders.Sum(f => f.Files), expected.Folders.Sum(f => f.Bytes),
                "Profile contents match the manifest. The manifest is not an authenticated signature.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        { return new(false, 0, 0, "Verification canceled."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or JsonException or OverflowException or System.Security.SecurityException)
        { return new(false, 0, 0, "Profile verification incomplete: " + ex.Message); }
    }
}
