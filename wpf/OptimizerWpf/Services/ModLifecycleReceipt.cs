using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;

namespace OptimizerWpf.Services;

// Receipt is a local inventory claim, not authentication or proof of ownership.
// No destructive removal. A disabled package is retained outside the active mod root.
internal static class ModLifecycleReceipt
{
    internal const int MaxReceiptBytes = 8 * 1024 * 1024;
    internal sealed record Receipt(int Schema, string ProviderKey, string GameRoot, string ActiveRoot,
        string DisabledRoot, string PackageName, ModInstallTransaction.FileEvidence[] Files)
    {
        public ModVersionPolicy.DeclaredVersion? DeclaredVersion { get; init; }
    }
    internal enum Location { Active, Disabled, Missing, Conflict, Unavailable }
    internal sealed record Inspection(Location State, bool Matches, string Detail);

    internal static Receipt Create(GameEntry game, string activeRoot, string disabledRoot, string name,
        ModInstallTransaction.PackageEvidence evidence, ModVersionPolicy.DeclaredVersion? declaredVersion = null)
    {
        var key = GameLibraryService.FavoriteKey(game) ?? throw new InvalidDataException("Invalid provider identity.");
        var receipt = new Receipt(1, key, Path.TrimEndingDirectorySeparator(Path.GetFullPath(game.InstallDir)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(activeRoot)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(disabledRoot)), name, evidence.Files.ToArray()) { DeclaredVersion = declaredVersion };
        Validate(receipt);
        return receipt;
    }

    internal static void Validate(Receipt r)
    {
        if (r.Schema != 1 || (r.DeclaredVersion != null && !ModVersionPolicy.IsValid(r.DeclaredVersion)) || string.IsNullOrWhiteSpace(r.ProviderKey) || r.ProviderKey.Length > 270 ||
            r.ProviderKey.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(r.GameRoot) || string.IsNullOrWhiteSpace(r.ActiveRoot) ||
            string.IsNullOrWhiteSpace(r.DisabledRoot) ||
            !Path.IsPathFullyQualified(r.GameRoot) || !Path.IsPathFullyQualified(r.ActiveRoot) ||
            !Path.IsPathFullyQualified(r.DisabledRoot) ||
            string.IsNullOrWhiteSpace(r.PackageName) || r.PackageName.StartsWith('.') ||
            ModPackagePreflight.RelativePath(r.PackageName, false) != r.PackageName || r.PackageName.Contains('/') ||
            r.Files == null || r.Files.Length == 0 || r.Files.Length > ModPackagePreflight.MaxEntries)
            throw new InvalidDataException("Invalid mod receipt.");
        var game = Path.TrimEndingDirectorySeparator(Path.GetFullPath(r.GameRoot));
        var active = Path.TrimEndingDirectorySeparator(Path.GetFullPath(r.ActiveRoot));
        var disabled = Path.TrimEndingDirectorySeparator(Path.GetFullPath(r.DisabledRoot));
        if (!MaintenancePaths.IsWithin(game, active) || !MaintenancePaths.IsWithin(game, disabled) ||
            string.Equals(active, disabled, StringComparison.OrdinalIgnoreCase) ||
            MaintenancePaths.IsWithin(active, disabled) || MaintenancePaths.IsWithin(disabled, active) ||
            string.Equals(game, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(game)!), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Mod roots must be distinct, non-nested game subdirectories.");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var f in r.Files)
        {
            if (f == null || string.IsNullOrEmpty(f.RelativePath) ||
                ModPackagePreflight.RelativePath(f.RelativePath, false) != f.RelativePath ||
                !paths.Add(f.RelativePath) || f.Bytes < 0 || f.Bytes > ModPackagePreflight.MaxFileBytes ||
                f.Bytes > ModPackagePreflight.MaxTotalBytes - total || f.Sha256 == null ||
                f.Sha256.Length != 64 || !f.Sha256.All(Uri.IsHexDigit))
                throw new InvalidDataException("Invalid mod file receipt.");
            total += f.Bytes;
        }
        foreach (var path in paths)
        {
            var parts = path.Split('/');
            for (int i = 1; i < parts.Length; i++)
                if (paths.Contains(string.Join("/", parts.Take(i))))
                    throw new InvalidDataException("Receipt file/directory collision.");
        }
    }

    internal static byte[] Serialize(Receipt receipt)
    {
        Validate(receipt);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(receipt);
        if (bytes.Length > MaxReceiptBytes) throw new InvalidDataException("Receipt exceeds size limit.");
        return bytes;
    }

    internal static Receipt Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0 || bytes.Length > MaxReceiptBytes) throw new InvalidDataException("Receipt size invalid.");
        var receipt = JsonSerializer.Deserialize<Receipt>(bytes) ?? throw new InvalidDataException("Empty mod receipt.");
        Validate(receipt);
        return receipt;
    }

    // Persist only to a caller-approved ordinary local registry directory, outside
    // both loader-visible trees. CreateNew prevents overwriting an existing receipt.
    // The host must protect its own registry and obtain independent root approval.
    internal static string SaveNew(Receipt receipt, string approvedRegistry)
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser())
            throw new UnauthorizedAccessException("Receipt writes require a non-administrator Windows process.");
        var bytes = Serialize(receipt);
        if (!MaintenancePaths.IsOrdinaryLocalPath(approvedRegistry) || !Directory.Exists(approvedRegistry) ||
            SamePath(approvedRegistry, receipt.GameRoot) ||
            MaintenancePaths.IsWithin(receipt.GameRoot, approvedRegistry) ||
            MaintenancePaths.IsWithin(approvedRegistry, receipt.GameRoot))
            throw new IOException("Registry must be separate from game directory.");
        var file = Path.Combine(approvedRegistry, Guid.NewGuid().ToString("N") + ".json");
        if (MaintenancePaths.ClassifyLocalPath(file) != MaintenancePaths.PathStatus.Missing)
            throw new IOException("Receipt path unavailable.");
        using var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        output.Write(bytes);
        output.Flush(flushToDisk: true);
        return file;
    }

    internal static Receipt Read(string approvedRegistry, string file)
    {
        if (!MaintenancePaths.IsOrdinaryLocalPath(approvedRegistry) ||
            !MaintenancePaths.IsWithin(approvedRegistry, file) ||
            !SamePath(approvedRegistry, Path.GetDirectoryName(Path.GetFullPath(file))!) ||
            !string.Equals(Path.GetExtension(file), ".json", StringComparison.OrdinalIgnoreCase) ||
            !MaintenancePaths.IsOrdinaryLocalPath(file))
            throw new IOException("Receipt path unavailable.");
        using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length <= 0 || input.Length > MaxReceiptBytes) throw new InvalidDataException("Receipt size invalid.");
        var bytes = new byte[checked((int)input.Length)];
        input.ReadExactly(bytes);
        return Parse(bytes);
    }

    // Exact set of expected regular files; missing, additional or changed files
    // are a conflict. Bounded traversal without following reparse points.
    internal static bool VerifyTree(string directory, Receipt receipt, CancellationToken ct = default)
    {
        Validate(receipt);
        if (!MaintenancePaths.IsOrdinaryLocalPath(directory) || !Directory.Exists(directory)) return false;
        var expected = receipt.Files.ToDictionary(x => x.RelativePath, StringComparer.OrdinalIgnoreCase);
        var allowedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in expected.Keys)
        {
            var parts = path.Split('/');
            for (int i = 1; i < parts.Length; i++) allowedDirs.Add(string.Join("/", parts.Take(i)));
        }
        var pending = new Stack<string>();
        pending.Push(directory);
        int visited = 0;
        while (pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = pending.Pop();
            if (!MaintenancePaths.IsOrdinaryLocalPath(dir)) return false;
            foreach (var path in Directory.EnumerateFileSystemEntries(dir))
            {
                ct.ThrowIfCancellationRequested();
                if (++visited > ModPackagePreflight.MaxEntries * 33 ||
                    !MaintenancePaths.IsWithin(directory, path) ||
                    !MaintenancePaths.IsOrdinaryLocalPath(path)) return false;
                var relative = Path.GetRelativePath(directory, path).Replace('\\', '/');
                if (Directory.Exists(path))
                {
                    if (!allowedDirs.Contains(relative)) return false;
                    pending.Push(path);
                    continue;
                }
                if (!expected.Remove(relative, out var item)) return false;
                using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (input.Length != item.Bytes) return false;
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[65536];
                long total = 0;
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    int read = input.Read(buffer, 0, buffer.Length);
                    if (read == 0) break;
                    if (read > item.Bytes - total) return false;
                    hash.AppendData(buffer, 0, read);
                    total += read;
                }
                if (total != item.Bytes || !string.Equals(Convert.ToHexString(hash.GetHashAndReset()),
                    item.Sha256, StringComparison.OrdinalIgnoreCase)) return false;
            }
        }
        return expected.Count == 0;
    }

    internal static Inspection Inspect(GameEntry game, string approvedActive, string approvedDisabled,
        Receipt receipt, CancellationToken ct = default)
    {
        try
        {
            Validate(receipt);
            if (GameLibraryService.FavoriteKey(game) != receipt.ProviderKey ||
                !SamePath(game.InstallDir, receipt.GameRoot) || !SamePath(approvedActive, receipt.ActiveRoot) ||
                !SamePath(approvedDisabled, receipt.DisabledRoot) ||
                !MaintenancePaths.IsOrdinaryLocalPath(receipt.GameRoot) ||
                !MaintenancePaths.IsOrdinaryLocalPath(receipt.ActiveRoot) ||
                !MaintenancePaths.IsOrdinaryLocalPath(receipt.DisabledRoot) ||
                !Directory.Exists(receipt.ActiveRoot) || !Directory.Exists(receipt.DisabledRoot) ||
                MaintenancePaths.IsProtectedMaintenancePath(receipt.GameRoot) ||
                MaintenancePaths.IsProtectedMaintenancePath(receipt.ActiveRoot) ||
                MaintenancePaths.IsProtectedMaintenancePath(receipt.DisabledRoot))
                return new(Location.Unavailable, false, "Roots or identity not approved.");
            var active = Path.Combine(receipt.ActiveRoot, receipt.PackageName);
            var disabled = Path.Combine(receipt.DisabledRoot, receipt.PackageName);
            var a = MaintenancePaths.ClassifyLocalPath(active);
            var d = MaintenancePaths.ClassifyLocalPath(disabled);
            if (a == MaintenancePaths.PathStatus.Missing && d == MaintenancePaths.PathStatus.Missing)
                return new(Location.Missing, false, "Package missing.");
            if (a == MaintenancePaths.PathStatus.Ordinary && d == MaintenancePaths.PathStatus.Missing)
                return new(Location.Active, VerifyTree(active, receipt, ct), "Active location.");
            if (d == MaintenancePaths.PathStatus.Ordinary && a == MaintenancePaths.PathStatus.Missing)
                return new(Location.Disabled, VerifyTree(disabled, receipt, ct), "Disabled location.");
            return new(Location.Conflict, false, "Both locations exist or cannot be verified.");
        }
        catch (OperationCanceledException) { throw; }
        catch { return new(Location.Unavailable, false, "Receipt or filesystem unavailable."); }
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    // Cooperative exclusive lock for mutation commands in the same registry.
    // The host never deletes or overwrites the lock file and never trusts a
    // registry path from a receipt. It is not a defense against external writers.
    internal static FileStream AcquireRegistryLock(string approvedRegistry, string gameRoot)
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser())
            throw new UnauthorizedAccessException("Mod writes require a non-administrator Windows process.");
        if (!MaintenancePaths.IsOrdinaryLocalPath(approvedRegistry) || !Directory.Exists(approvedRegistry) ||
            !MaintenancePaths.IsOrdinaryLocalPath(gameRoot) || !Directory.Exists(gameRoot) ||
            SamePath(approvedRegistry, Path.GetPathRoot(approvedRegistry)!) ||
            SamePath(approvedRegistry, gameRoot) || MaintenancePaths.IsWithin(approvedRegistry, gameRoot) ||
            MaintenancePaths.IsWithin(gameRoot, approvedRegistry))
            throw new IOException("Registry must be separate from game directory.");
        var file = Path.Combine(approvedRegistry, ".gearwin-mod.lock");
        var state = MaintenancePaths.ClassifyLocalPath(file);
        if (state != MaintenancePaths.PathStatus.Missing &&
            (state != MaintenancePaths.PathStatus.Ordinary || !File.Exists(file)))
            throw new IOException("Registry lock unavailable.");
        return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    internal sealed record RegisteredInstall(string ReceiptPath, Inspection State);

    // Record before any publication so interruption leaves a recoverable missing
    // or active receipt. All three roots require independent host/user approval.
    internal static RegisteredInstall InstallRegistered(GameEntry game, string approvedActive, string approvedDisabled,
        string approvedRegistry, string name, string zipPath, CancellationToken ct = default,
        ModVersionPolicy.DeclaredVersion? declaredVersion = null, bool stageUpdate = false)
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser())
            throw new UnauthorizedAccessException("Mod writes require a non-administrator Windows process.");
        if (!MaintenancePaths.IsOrdinaryLocalPath(zipPath) ||
            !string.Equals(Path.GetExtension(zipPath), ".zip", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select an ordinary local ZIP.");
        ModInstallTransaction.PackageEvidence evidence;
        using (var input = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            evidence = ModInstallTransaction.ReadPayloads(input, ct: ct);
        var receipt = Create(game, approvedActive, approvedDisabled, name, evidence, declaredVersion);
        if (Inspect(game, approvedActive, approvedDisabled, receipt, ct).State != Location.Missing)
            throw new IOException("Package destination is not available.");
        ct.ThrowIfCancellationRequested();
        // Reject ambiguous existing receipts, including incomplete catalogs.
        // This is cooperative admission, not protection against external edits.
        using var registryLock = AcquireRegistryLock(approvedRegistry, game.InstallDir);
        ModSwitchJournal.RequireClear(approvedRegistry);
        var catalog = ModRegistryCatalog.ReadCatalog(game, approvedRegistry, ct);
        if (catalog.Partial || catalog.Rejected != 0 ||
            catalog.Rows.Any(row =>
                SamePath(Path.Combine(row.ActiveRoot, row.Package), Path.Combine(receipt.ActiveRoot, name)) ||
                SamePath(Path.Combine(row.ActiveRoot, row.Package), Path.Combine(receipt.DisabledRoot, name)) ||
                SamePath(Path.Combine(row.DisabledRoot, row.Package), Path.Combine(receipt.ActiveRoot, name)) ||
                SamePath(Path.Combine(row.DisabledRoot, row.Package), Path.Combine(receipt.DisabledRoot, name))))
            throw new IOException("Registry is incomplete or contains a conflicting destination.");
        // A staged candidate must be a newer declared version of exactly one
        // verified active package, in the same roots, with a different folder.
        // Never introduce a third registered version or a second active version.
        if (stageUpdate)
        {
            if (declaredVersion == null || !ModVersionPolicy.IsValid(declaredVersion))
                throw new InvalidDataException("Staging requires declared package ID and SemVer.");
            var matches = catalog.Rows.Where(x => x.DeclaredVersion?.PackageId == declaredVersion.PackageId).ToArray();
            if (matches.Length != 1 || matches[0].Duplicate || !Guid.TryParseExact(matches[0].ReceiptId, "N", out var previousId))
                throw new IOException("Exactly one unambiguous registered original is required.");
            var previous = Read(approvedRegistry, Path.Combine(approvedRegistry, previousId.ToString("N") + ".json"));
            if (!ModVersionSwitch.IsPair(previous, receipt) ||
                ModVersionPolicy.Assess(previous.DeclaredVersion!.PackageId, previous.DeclaredVersion.Version,
                    declaredVersion.PackageId, declaredVersion.Version) != ModVersionPolicy.Relation.UpdateAvailable)
                throw new InvalidDataException("Candidate must be a newer version in the same isolated layout.");
            var state = Inspect(game, approvedActive, approvedDisabled, previous, ct);
            if (!state.Matches || state.State != Location.Active)
                throw new IOException("Original version is not verified active.");
        }
        else if (declaredVersion != null && catalog.Rows.Any(x => x.DeclaredVersion?.PackageId == declaredVersion.PackageId))
            throw new IOException("A registered package with this ID already exists. Use stage update.");
        var receiptPath = SaveNew(receipt, approvedRegistry);
        ModInstallTransaction.InstallIsolated(game, approvedActive, name, zipPath,
            approvedDisabled, evidence, ct, publishDisabled: stageUpdate);
        return new(receiptPath, Inspect(game, approvedActive, approvedDisabled, receipt, CancellationToken.None));
    }

    // Non-admin host only. Explicit game/root approval is required for every move.
    // No directory is deleted, no existing destination replaced.
    internal static Inspection SetEnabled(GameEntry game, string approvedActive, string approvedDisabled,
        Receipt receipt, bool enabled, CancellationToken ct = default)
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser())
            throw new UnauthorizedAccessException("Mod moves require a non-administrator Windows process.");
        var before = Inspect(game, approvedActive, approvedDisabled, receipt, ct);
        if (!before.Matches) throw new IOException("Package does not match receipt.");
        var desired = enabled ? Location.Active : Location.Disabled;
        if (before.State == desired) return before;
        if (before.State != (enabled ? Location.Disabled : Location.Active))
            throw new IOException("Unexpected package location.");
        var source = Path.Combine(enabled ? receipt.DisabledRoot : receipt.ActiveRoot, receipt.PackageName);
        var target = Path.Combine(enabled ? receipt.ActiveRoot : receipt.DisabledRoot, receipt.PackageName);
        ct.ThrowIfCancellationRequested();
        if (!ModInstallTransaction.IsNonAdminWindowsUser() ||
            !MaintenancePaths.IsOrdinaryLocalPath(Path.GetDirectoryName(source)!) ||
            !MaintenancePaths.IsOrdinaryLocalPath(Path.GetDirectoryName(target)!) ||
            !MaintenancePaths.IsOrdinaryLocalPath(source) ||
            MaintenancePaths.ClassifyLocalPath(target) != MaintenancePaths.PathStatus.Missing)
            throw new IOException("Move target changed.");
        Directory.Move(source, target);
        // After publication report actual state; do not throw cancellation after a successful move.
        return Inspect(game, approvedActive, approvedDisabled, receipt, CancellationToken.None);
    }
}
