using System.Text.Json;
using OptimizerWpf.Services;

// Deliberately read-only CLI. No IPC, shell invocation, elevation, installation,
// removal, or automatic acceptance of roots obtained from an untrusted receipt.
if (args.Length != 8 || args[0] != "verify")
{
    Console.Error.WriteLine("Usage: GearWin.ModHost verify <provider> <game-id> <game-root> <active-root> <disabled-root> <registry> <receipt-id>");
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
    Console.Error.WriteLine("Verification cancelled.");
    return 5;
}
catch (Exception ex)
{
    // Do not echo arbitrary receipt fields, file contents or untrusted paths.
    Console.Error.WriteLine("Verification unavailable: " + ex.GetType().Name);
    return 4;
}
