using System.Text.Json;

namespace GearWin.Migration;

public sealed record ProfileFolderResult(string Label, string Folder, long Files, long Bytes);
public sealed record ProfileBundleResult(bool Complete, string? OutputDirectory, IReadOnlyList<ProfileFolderResult> Folders, string Message);

// Both results describe observations, not proof of write permission or a
// successful restore. The existing staging provider must verify again.
public sealed record ProfileRehearsal(ProfileVerification SourceIntegrity, TransferCheck? DestinationCheck, bool CountsMatch)
{
    public bool Ready => SourceIntegrity.Complete && DestinationCheck?.Ready == true && CountsMatch;
    public bool DestinationWritten => false;
}

// User-selected directories only: never sweep AppData, registry, credential stores
// or install applications by default. A bundle is portable staging, not a live profile.
public static class ProfileBundle
{
    public static ProfileBundleResult CopySelectedFolders(IReadOnlyList<string> sources, string destination, CancellationToken ct = default)
    {
        string? stage = null;
        var completed = new List<ProfileFolderResult>();
        try
        {
            ct.ThrowIfCancellationRequested();
            if (sources.Count is < 1 or > 16 || !Path.IsPathFullyQualified(destination) ||
                sources.Any(s => !Path.IsPathFullyQualified(s)))
                throw new ArgumentException("Select 1–16 absolute source folders and an existing destination.");
            destination = Path.GetFullPath(destination);
            var roots = sources.Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p))).ToArray();
            for (int i = 0; i < roots.Length; i++)
            {
                if (Path.GetPathRoot(roots[i]) == roots[i] ||
                    roots.Take(i).Any(p => FileTransfer.Under(p, roots[i]) || FileTransfer.Under(roots[i], p)))
                    throw new IOException("Whole volumes, duplicate or overlapping source folders are not supported.");
            }
            long total = 0;
            long fileTotal = 0;
            var estimates = new List<TransferCheck>();
            foreach (var root in roots)
            {
                var check = FileTransfer.Inspect(root, destination, ct: ct);
                if (!check.Ready) throw new IOException("Folder preflight failed: " + check.Message);
                total = checked(total + check.ByteCount);
                fileTotal = checked(fileTotal + check.FileCount);
                if (fileTotal > 100000) throw new IOException("Combined source file limit exceeded.");
                estimates.Add(check);
            }
            if (total > FileTransfer.AvailableBytes(destination)) throw new IOException("Combined bundle exceeds available space.");
            if (!FileTransfer.HasUnredirectedAncestors(destination)) throw new IOException("Destination redirected.");
            string final = Path.Combine(destination, "GearWin-profile-" + Guid.NewGuid().ToString("N"));
            string candidate = final + ".incomplete";
            if (Directory.Exists(candidate) || File.Exists(candidate)) throw new IOException("Unexpected existing staging folder.");
            Directory.CreateDirectory(candidate);
            stage = candidate;
            for (int i = 0; i < roots.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                var result = FileTransfer.CopyToNewFolder(roots[i], stage, ct: ct);
                if (!result.Complete || result.OutputDirectory == null) throw new IOException(result.Message);
                if (result.CopiedFiles != estimates[i].FileCount || result.CopiedBytes != estimates[i].ByteCount)
                    throw new IOException("Selected source changed since initial bundle preflight.");
                string folder = "folder-" + (i + 1).ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
                if (!FileTransfer.HasUnredirectedAncestors(stage) || !FileTransfer.HasUnredirectedAncestors(result.OutputDirectory))
                    throw new IOException("Staged folder redirected.");
                Directory.Move(result.OutputDirectory, Path.Combine(stage, folder));
                completed.Add(new(Path.GetFileName(roots[i]), folder, result.CopiedFiles, result.CopiedBytes));
            }
            ct.ThrowIfCancellationRequested();
            string manifest = Path.Combine(stage, ProfileIntegrity.ManifestName);
            var document = ProfileIntegrity.Create(stage, completed, ct);
            var json = JsonSerializer.SerializeToUtf8Bytes(document, new JsonSerializerOptions { WriteIndented = true });
            if (json.Length > 64 * 1024 * 1024) throw new IOException("Bundle manifest exceeds the supported size.");
            using (var stream = new FileStream(manifest, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(json); stream.Flush(flushToDisk: true); }
            if (!File.ReadAllBytes(manifest).AsSpan().SequenceEqual(json)) throw new IOException("Bundle manifest readback failed.");
            ct.ThrowIfCancellationRequested();
            if (!FileTransfer.HasUnredirectedAncestors(stage)) throw new IOException("Bundle redirected before publication.");
            Directory.Move(stage, final);
            return new(true, final, completed, "Selected folders copied and verified. Review manually before importing settings on another computer.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        { return new(false, stage, completed, "Canceled; any staging bundle is incomplete."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OverflowException or System.Security.SecurityException)
        { return new(false, stage, completed, "Bundle incomplete: " + ex.Message); }
    }

    // Read-only rehearsal: existing source integrity and destination transfer
    // policy, no new copy or restore engine. The transfer count includes the
    // manifest; the profile payload count does not.
    public static ProfileRehearsal Rehearse(string source, string destination, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var integrity = ProfileIntegrity.Verify(source, ct);
        ct.ThrowIfCancellationRequested();
        if (!integrity.Complete) return new(integrity, null, false);
        var target = FileTransfer.Inspect(source, destination, ct: ct);
        ct.ThrowIfCancellationRequested();
        bool countsMatch = target.Ready && target.FileCount == integrity.Files + 1 &&
            target.ByteCount >= integrity.Bytes;
        return new(integrity, target, countsMatch);
    }

    // Re-stage a previously verified bundle on the destination computer. Never
    // write to live application folders or trust paths supplied by the manifest.
    public static ProfileBundleResult StageVerifiedBundle(string source, string destination, CancellationToken ct = default)
    {
        string? stage = null;
        var completed = Array.Empty<ProfileFolderResult>();
        try
        {
            ct.ThrowIfCancellationRequested();
            var expected = ProfileIntegrity.Read(source);
            ProfileIntegrity.VerifyAgainst(source, expected, ct);
            var preflight = FileTransfer.Inspect(source, destination, ct: ct);
            if (!preflight.Ready) throw new IOException(preflight.Message);
            destination = Path.GetFullPath(destination);
            string final = Path.Combine(destination, "GearWin-import-" + Guid.NewGuid().ToString("N"));
            string candidate = final + ".incomplete";
            if (Directory.Exists(candidate) || File.Exists(candidate) || !FileTransfer.HasUnredirectedAncestors(destination))
                throw new IOException("Invalid staging destination.");
            Directory.CreateDirectory(candidate);
            stage = candidate;
            var copied = FileTransfer.CopyToNewFolder(source, stage, ct: ct);
            if (!copied.Complete || copied.OutputDirectory == null) throw new IOException(copied.Message);
            var observed = ProfileIntegrity.Read(copied.OutputDirectory);
            if (JsonSerializer.Serialize(observed) != JsonSerializer.Serialize(expected))
                throw new IOException("Copied manifest differs from the verified source manifest.");
            ProfileIntegrity.VerifyAgainst(copied.OutputDirectory, expected, ct);
            completed = expected.Folders.ToArray();
            ct.ThrowIfCancellationRequested();
            if (!FileTransfer.HasUnredirectedAncestors(stage) || !FileTransfer.HasUnredirectedAncestors(copied.OutputDirectory))
                throw new IOException("Import staging directory redirected.");
            Directory.Move(copied.OutputDirectory, Path.Combine(stage, "profile"));
            Directory.Move(stage, final);
            return new(true, Path.Combine(final, "profile"), completed,
                "Verified profile staged in a new folder. No live application settings were changed.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        { return new(false, stage, completed, "Canceled; any staging folder is incomplete."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or JsonException or OverflowException or System.Security.SecurityException)
        { return new(false, stage, completed, "Profile staging incomplete: " + ex.Message); }
    }

}
