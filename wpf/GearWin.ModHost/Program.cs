using System.Text.Json;
using OptimizerWpf.Services;

// Explicit non-admin verification and cache download only. No installation,
// removal, shell invocation, IPC or automatic approval of receipt roots.
if (!(args.Length == 8 && args[0] == "verify") && !(args.Length == 9 && args[0] == "download"))
{
    Console.Error.WriteLine("Usage: GearWin.ModHost verify <provider> <game-id> <game-root> <active-root> <disabled-root> <registry> <receipt-id>");
    Console.Error.WriteLine("Usage: GearWin.ModHost download <approved-host> <url> <sha256> <bytes> <cache> <game-root> <id> <version>");
    return 2;
}
if (!ModInstallTransaction.IsNonAdminWindowsUser())
{
    Console.Error.WriteLine("An ordinary non-administrator Windows process is required.");
    return 3;
}
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
try
{
    if (args[0] == "download")
    {
        if (!long.TryParse(args[4], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var bytes))
            throw new InvalidDataException("Invalid package size.");
        var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { args[1] };
        var package = new ModDownloadPlan.Package(args[7], args[8], args[2], args[3], bytes,
            Array.Empty<ModDownloadPlan.Requirement>());
        var path = await ModPackageDownloader.DownloadAsync(package, hosts, args[5], args[6],
            new TransferReporter(), cancellation.Token);
        Console.WriteLine(JsonSerializer.Serialize(new { schema = 1, state = "VerifiedCache", file = Path.GetFileName(path) }));
        return 0;
    }
    var game = new GameEntry(args[1], args[2], "Game", args[3], 0, null, false, null, null, null);
    if (GameLibraryService.FavoriteKey(game) == null || !Guid.TryParseExact(args[7], "N", out var receiptId) ||
        !Path.IsPathFullyQualified(game.InstallDir) || !Path.IsPathFullyQualified(args[4]) ||
        !Path.IsPathFullyQualified(args[5]) || !Path.IsPathFullyQualified(args[6]))
        throw new InvalidDataException("Invalid independently supplied identity or roots.");
    var registry = Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[6]));
    var gameRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(game.InstallDir));
    if (string.Equals(registry, Path.TrimEndingDirectorySeparator(Path.GetPathRoot(registry)!), StringComparison.OrdinalIgnoreCase) ||
        string.Equals(registry, gameRoot, StringComparison.OrdinalIgnoreCase) ||
        MaintenancePaths.IsWithin(registry, gameRoot) || MaintenancePaths.IsWithin(gameRoot, registry))
        throw new InvalidDataException("Receipt registry must be separate from the game.");
    cancellation.Token.ThrowIfCancellationRequested();
    var receipt = ModLifecycleReceipt.Read(registry, Path.Combine(registry, receiptId.ToString("N") + ".json"));
    var inspection = ModLifecycleReceipt.Inspect(game, args[4], args[5], receipt, cancellation.Token);
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        schema = 1,
        state = inspection.State.ToString(),
        matches = inspection.Matches
    }));
    return inspection.Matches ? 0 : 4;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Operation cancelled.");
    return 5;
}
catch (Exception ex)
{
    // Do not echo arbitrary receipt fields, file contents or untrusted paths.
    Console.Error.WriteLine("Operation unavailable: " + ex.GetType().Name);
    return 4;
}

sealed class TransferReporter : IProgress<ModPackageDownloader.Transfer>
{
    private int _last = -1;
    public void Report(ModPackageDownloader.Transfer value)
    {
        int percent = (int)(100L * value.Received / value.Total);
        if (percent == _last) return;
        _last = percent;
        Console.Error.WriteLine(JsonSerializer.Serialize(new { schema = 1, received = value.Received, total = value.Total }));
    }
}
