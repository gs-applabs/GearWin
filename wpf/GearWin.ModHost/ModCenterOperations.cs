using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;
using OptimizerWpf.Services;

namespace GearWin.ModHost;

// Shared GUI adapter for the existing non-admin engines. The caller must
// independently select roots and obtain interactive consent for mutations.
internal static class ModCenterOperations
{
    internal sealed record Request(string Action, string[] Values);
    internal sealed record Result(string State, bool Matches, string Reference);
    internal static ModDownloadQueue.Item CreateDownloadItem(string[] a)
    {
        if (a.Length != 8 || a.Any(v => string.IsNullOrWhiteSpace(v) || v.Length > 2048 || v.Any(char.IsControl)) ||
            !long.TryParse(a[3], NumberStyles.None, CultureInfo.InvariantCulture, out var bytes))
            throw new InvalidDataException("Invalid download descriptor.");
        var package = new ModDownloadPlan.Package(a[6], a[7], a[1], a[2], bytes, Array.Empty<ModDownloadPlan.Requirement>());
        return ModDownloadQueue.Validate(new(package, a[0], a[4], a[5]));
    }

    internal static async Task<Result> DownloadAsync(ModDownloadQueue.Item item,
        IProgress<ModPackageDownloader.Transfer>? progress, CancellationToken ct)
    {
        item = ModDownloadQueue.Validate(item);
        var path = await ModPackageDownloader.DownloadAsync(item.Package,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { item.Host },
            item.Cache, item.GameRoot, progress, ct);
        return new("VerifiedCache", true, Path.GetFileName(path));
    }

    internal static async Task<Result> ExecuteAsync(Request request, IProgress<ModPackageDownloader.Transfer>? progress,
        CancellationToken ct)
    {
        if (!ModInstallTransaction.IsNonAdminWindowsUser())
            throw new UnauthorizedAccessException("Non-admin process required.");
        var a = request.Values;
        int required = request.Action == "stage" ? 10 : request.Action is "download" or "install" or "switch" or "recover" ? 8 : 7;
        if ((a.Length != required && !(request.Action == "install" && a.Length == 10)) ||
            a.Take(required).Any(v => string.IsNullOrWhiteSpace(v) || v.Length > 2048 || v.Any(char.IsControl)))
            throw new InvalidDataException("Invalid input.");
        if (request.Action == "download")
        {
            return await DownloadAsync(CreateDownloadItem(a), progress, ct);
        }
        if (request.Action is not ("install" or "stage" or "verify" or "disable" or "restore" or "switch" or "recover"))
            throw new InvalidDataException("Unknown action.");
        var game = new GameEntry(a[0], a[1], "Game", a[2], 0, null, false, null, null, null);
        if (GameLibraryService.FavoriteKey(game) == null ||
            !a.Skip(2).Take(4).All(Path.IsPathFullyQualified))
            throw new InvalidDataException("Invalid game or roots.");
        var registry = Path.TrimEndingDirectorySeparator(Path.GetFullPath(a[5]));
        var gameRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(game.InstallDir));
        if (string.Equals(registry, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(registry)!), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(registry, gameRoot, StringComparison.OrdinalIgnoreCase) ||
            MaintenancePaths.IsWithin(registry, gameRoot) || MaintenancePaths.IsWithin(gameRoot, registry))
            throw new InvalidDataException("Registry must be separate from game.");
        ct.ThrowIfCancellationRequested();
        if (request.Action is "switch" or "recover")
        {
            var switched = request.Action == "switch"
                ? ModVersionSwitch.Switch(game, a[3], a[4], registry, a[6], a[7], ct)
                : ModVersionSwitch.Recover(game, a[3], a[4], registry, a[6], a[7], ct);
            string reference = switched.State is "RecoveredOldActive" or "PreviousVersionRestored" or "PreviousVersionRetained"
                ? a[6] : switched.State == "RecoveryRequired" ? a[6] + " / " + a[7] : a[7];
            return new(switched.State, switched.Matches, reference);
        }
        if (request.Action is "install" or "stage")
        {
            ModVersionPolicy.DeclaredVersion? declared = null;
            if (a.Length == 10 && (!string.IsNullOrWhiteSpace(a[8]) || !string.IsNullOrWhiteSpace(a[9])))
            {
                declared = new(a[8], a[9]);
                if (!ModVersionPolicy.IsValid(declared)) throw new InvalidDataException("Invalid declared version.");
            }
            var installed = ModLifecycleReceipt.InstallRegistered(game, a[3], a[4], registry, a[6], a[7], ct, declared, stageUpdate: request.Action == "stage");
            return new(installed.State.State.ToString(),
                installed.State.Matches && installed.State.State == (request.Action == "stage" ? ModLifecycleReceipt.Location.Disabled : ModLifecycleReceipt.Location.Active),
                Path.GetFileNameWithoutExtension(installed.ReceiptPath));
        }
        if (!Guid.TryParseExact(a[6], "N", out var id)) throw new InvalidDataException("Invalid receipt ID.");
        var receiptId = id.ToString("N");
        using var registryLock = request.Action == "verify" ? null : ModLifecycleReceipt.AcquireRegistryLock(registry, gameRoot);
        if (request.Action != "verify") ModSwitchJournal.RequireClear(registry);
        var receipt = ModLifecycleReceipt.Read(registry, Path.Combine(registry, receiptId + ".json"));
        var result = ModLifecycleReceipt.Inspect(game, a[3], a[4], receipt, ct);
        if (request.Action != "verify")
        {
            if (!result.Matches) throw new IOException("Package does not match receipt.");
            var catalog = ModRegistryCatalog.ReadCatalog(game, registry, ct);
            var row = catalog.Rows.SingleOrDefault(r => r.ReceiptId.Equals(receiptId, StringComparison.OrdinalIgnoreCase));
            if (catalog.Partial || catalog.Rejected != 0 || row == null || row.Duplicate)
                throw new IOException("Receipt catalog incomplete or ambiguous.");
            if (request.Action == "restore") ModVersionSwitch.RequireExclusiveActivation(game, a[3], a[4], registry, receiptId, receipt, catalog, ct);
            result = ModLifecycleReceipt.SetEnabled(game, a[3], a[4], receipt, request.Action == "restore", ct);
        }
        return new(result.State.ToString(), result.Matches, receiptId);
    }
}
