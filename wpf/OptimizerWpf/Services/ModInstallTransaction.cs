using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;

namespace OptimizerWpf.Services;

// Narrow transaction primitive for an explicitly approved, existing game-specific
// mod directory. Never run from the elevated GearWin UI. No overlays or overwrites.
// Publication is a same-volume directory rename; failed staging is retained for review.
internal static class ModInstallTransaction
{
    internal sealed record FileEvidence(string RelativePath, long Bytes, string Sha256);
    internal sealed record PackageEvidence(IReadOnlyList<FileEvidence> Files, long Bytes);
    internal sealed record InstallResult(string Directory, PackageEvidence Evidence);

    internal static bool IsNonAdminWindowsUser()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return !identity.IsSystem && !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    private static void RequireNonAdmin()
    {
        if (!IsNonAdminWindowsUser()) throw new UnauthorizedAccessException("Mod writes require a non-administrator Windows process.");
    }

    // Read every payload, enforce actual bytes as well as advertised lengths,
    // hash the bytes and optionally copy to caller-owned streams. Does not
    // authenticate publishers or establish game compatibility.
    internal static PackageEvidence ReadPayloads(Stream input, Func<string, Stream>? openOutput = null,
        CancellationToken ct = default)
    {
        if (!input.CanSeek) throw new InvalidDataException("A seekable ZIP is required.");
        input.Position = 0;
        var preview = ModPackagePreflight.Inspect(input, _ => ModPackagePreflight.TargetState.New, ct);
        var expected = preview.Files.ToDictionary(x => x.RelativePath, StringComparer.Ordinal);
        input.Position = 0;
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        var files = new List<FileEvidence>();
        var buffer = new byte[65536];
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();
            if (entry.FullName.EndsWith('/')) continue;
            var name = ModPackagePreflight.RelativePath(entry.FullName, false)
                ?? throw new InvalidDataException("Unsafe archive path.");
            if (!expected.Remove(name, out var row) || entry.Length != row.Bytes)
                throw new InvalidDataException("Archive changed during inspection.");
            using var data = entry.Open();
            using var output = openOutput?.Invoke(name);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long bytes = 0;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                int read = data.Read(buffer, 0, buffer.Length);
                if (read == 0) break;
                if (read > row.Bytes - bytes || read > ModPackagePreflight.MaxTotalBytes - total)
                    throw new InvalidDataException("Expanded payload exceeds declared bounds.");
                hash.AppendData(buffer, 0, read);
                output?.Write(buffer, 0, read);
                bytes += read;
                total += read;
            }
            if (bytes != row.Bytes) throw new InvalidDataException("Payload length mismatch.");
            files.Add(new(name, bytes, Convert.ToHexString(hash.GetHashAndReset())));
        }
        if (expected.Count != 0 || total != preview.Bytes) throw new InvalidDataException("Incomplete package.");
        ct.ThrowIfCancellationRequested();
        return new(files.AsReadOnly(), total);
    }

    // Caller must obtain explicit approval of the game-specific mod directory.
    // This primitive is intentionally not exposed in the elevated WPF process.
    internal static InstallResult InstallIsolated(GameEntry game, string approvedModRoot, string packageName,
        string zipPath, string approvedStagingRoot, PackageEvidence expectedEvidence, CancellationToken ct = default,
        bool publishDisabled = false)
    {
        RequireNonAdmin();
        ct.ThrowIfCancellationRequested();
        if (GameLibraryService.FavoriteKey(game) == null ||
            !MaintenancePaths.IsOrdinaryLocalPath(game.InstallDir) || !Directory.Exists(game.InstallDir) ||
            !MaintenancePaths.IsOrdinaryLocalPath(approvedModRoot) || !Directory.Exists(approvedModRoot) ||
            !MaintenancePaths.IsWithin(game.InstallDir, approvedModRoot) ||
            MaintenancePaths.IsProtectedMaintenancePath(approvedModRoot))
            throw new InvalidDataException("Unapproved or unavailable mod directory.");
        if (ModPackagePreflight.RelativePath(packageName, false) != packageName || packageName.Contains('/') ||
            packageName.StartsWith('.') || !MaintenancePaths.IsOrdinaryLocalPath(zipPath) ||
            !string.Equals(Path.GetExtension(zipPath), ".zip", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid package name or source.");
        var gameRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(game.InstallDir));
        if (string.Equals(gameRoot, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(gameRoot)!),
            StringComparison.OrdinalIgnoreCase) || MaintenancePaths.IsProtectedMaintenancePath(gameRoot))
            throw new InvalidDataException("Game root excluded.");
        var root = Path.GetFullPath(approvedModRoot);
        var stagingRoot = Path.GetFullPath(approvedStagingRoot);
        if (!MaintenancePaths.IsOrdinaryLocalPath(stagingRoot) || !Directory.Exists(stagingRoot) ||
            !MaintenancePaths.IsWithin(gameRoot, stagingRoot) || MaintenancePaths.IsProtectedMaintenancePath(stagingRoot) ||
            string.Equals(Path.TrimEndingDirectorySeparator(root), Path.TrimEndingDirectorySeparator(stagingRoot), StringComparison.OrdinalIgnoreCase) ||
            MaintenancePaths.IsWithin(root, stagingRoot) || MaintenancePaths.IsWithin(stagingRoot, root))
            throw new InvalidDataException("Staging must be an approved separate game subdirectory.");
        var destination = Path.Combine(publishDisabled ? stagingRoot : root, packageName);
        if (MaintenancePaths.ClassifyLocalPath(destination) != MaintenancePaths.PathStatus.Missing)
            throw new IOException("Destination is not empty or cannot be verified.");
        using var input = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        // Full read-only validation before creating any files.
        var evidence = ReadPayloads(input, ct: ct);
        if (evidence.Bytes != expectedEvidence.Bytes || !evidence.Files.SequenceEqual(expectedEvidence.Files))
            throw new InvalidDataException("Package does not match the recorded preflight.");
        input.Position = 0;
        var stage = Path.Combine(stagingRoot, ".gearwin-stage-" + Guid.NewGuid().ToString("N"));
        if (MaintenancePaths.ClassifyLocalPath(stage) != MaintenancePaths.PathStatus.Missing)
            throw new IOException("Staging directory unavailable.");
        Directory.CreateDirectory(stage);
        if (!MaintenancePaths.IsOrdinaryLocalPath(stage)) throw new IOException("Staging directory changed.");
        var copied = ReadPayloads(input, relative =>
        {
            var target = Path.GetFullPath(Path.Combine(stage, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!MaintenancePaths.IsWithin(stage, target)) throw new IOException("Invalid staging target.");
            var current = stage;
            foreach (var component in relative.Split('/').SkipLast(1))
            {
                current = Path.Combine(current, component);
                if (MaintenancePaths.ClassifyLocalPath(current) == MaintenancePaths.PathStatus.Missing)
                    Directory.CreateDirectory(current);
                if (!MaintenancePaths.IsOrdinaryLocalPath(current) || !Directory.Exists(current))
                    throw new IOException("Staging parent unavailable.");
            }
            if (!MaintenancePaths.IsOrdinaryLocalPath(stage) ||
                MaintenancePaths.ClassifyLocalPath(target) != MaintenancePaths.PathStatus.Missing)
                throw new IOException("Staging target unavailable.");
            return new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }, ct);
        if (!copied.Files.SequenceEqual(evidence.Files))
            throw new InvalidDataException("Package changed during staging.");
        // Re-read the staged files themselves, not just the input bytes that
        // were written. A mismatch prevents publication.
        var receipt = ModLifecycleReceipt.Create(game, root, stagingRoot, packageName, evidence);
        if (!ModLifecycleReceipt.VerifyTree(stage, receipt, ct))
            throw new InvalidDataException("Staged files do not match recorded hashes.");
        ct.ThrowIfCancellationRequested();
        RequireNonAdmin();
        if (!MaintenancePaths.IsOrdinaryLocalPath(root) || !MaintenancePaths.IsOrdinaryLocalPath(stagingRoot) || !MaintenancePaths.IsOrdinaryLocalPath(stage) ||
            MaintenancePaths.ClassifyLocalPath(destination) != MaintenancePaths.PathStatus.Missing)
            throw new IOException("Publication target changed.");
        Directory.Move(stage, destination);
        return new(destination, copied);
    }
}
