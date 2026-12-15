using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Text.Json;
using OptimizerWpf.Services;

// Experimental interactive lifecycle commands. No shell invocation, IPC,
// elevated writes, unattended approval or permanent deletion.
if (args.Length == 0 || (args.Length == 1 && args[0] == "--gui"))
    return GearWin.ModHost.ModCenterWindow.Run();
bool interactive = args.Length == 1 && args[0] == "--console";
if (interactive)
{
    if (Console.IsInputRedirected || Console.IsOutputRedirected || Console.IsErrorRedirected) return 2;
    if (!ModInstallTransaction.IsNonAdminWindowsUser())
    {
        Console.Error.WriteLine("Open GearWin.ModHost from a normal, non-administrator Windows session.");
        Console.WriteLine("Press Enter to exit.");
        Console.ReadLine();
        return 3;
    }
    var selected = ReadInteractiveCommand();
    if (selected == null) return 5;
    args = selected;
}
if (!(args.Length == 8 && args[0] is "verify" or "disable" or "restore") &&
    !(args.Length == 9 && args[0] is "download" or "install"))
{
    Console.Error.WriteLine("Usage: GearWin.ModHost verify <provider> <game-id> <game-root> <active-root> <disabled-root> <registry> <receipt-id>");
    Console.Error.WriteLine("Usage: GearWin.ModHost download <approved-host> <url> <sha256> <bytes> <cache> <game-root> <id> <version>");
    Console.Error.WriteLine("Usage: GearWin.ModHost install <provider> <game-id> <game-root> <active-root> <disabled-root> <registry> <package-name> <local-zip>");
    Console.Error.WriteLine("Usage: GearWin.ModHost disable|restore <provider> <game-id> <game-root> <active-root> <disabled-root> <registry> <receipt-id>");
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
    if (GameLibraryService.FavoriteKey(game) == null ||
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
    if (args[0] == "install")
    {
        if (!ConfirmMutation("INSTALL", game, args[4], args[5], registry, args[7], args[8]))
            return 5;
        var installed = ModLifecycleReceipt.InstallRegistered(game, args[4], args[5], registry,
            args[7], args[8], cancellation.Token);
        Console.WriteLine(JsonSerializer.Serialize(new { schema = 1, state = installed.State.State.ToString(),
            matches = installed.State.Matches, receiptId = Path.GetFileNameWithoutExtension(installed.ReceiptPath) }));
        return installed.State.Matches && installed.State.State == ModLifecycleReceipt.Location.Active ? 0 : 4;
    }
    if (!Guid.TryParseExact(args[7], "N", out var receiptId))
        throw new InvalidDataException("Invalid receipt ID.");
    var receiptFile = Path.Combine(registry, receiptId.ToString("N") + ".json");
    using var registryLock = args[0] == "verify" ? null : ModLifecycleReceipt.AcquireRegistryLock(registry, gameRoot);
    if (args[0] != "verify") ModSwitchJournal.RequireClear(registry);
    var receipt = ModLifecycleReceipt.Read(registry, receiptFile);
    ModLifecycleReceipt.Inspection inspection;
    if (args[0] == "verify")
        inspection = ModLifecycleReceipt.Inspect(game, args[4], args[5], receipt, cancellation.Token);
    else
    {
        var before = ModLifecycleReceipt.Inspect(game, args[4], args[5], receipt, cancellation.Token);
        if (!before.Matches) throw new IOException("Package does not match the receipt.");
        var catalog = ModRegistryCatalog.ReadCatalog(game, registry, cancellation.Token);
        var row = catalog.Rows.SingleOrDefault(r => r.ReceiptId.Equals(receiptId.ToString("N"), StringComparison.OrdinalIgnoreCase));
        if (catalog.Partial || catalog.Rejected != 0 || row == null || row.Duplicate)
            throw new IOException("Receipt catalog incomplete or ambiguous.");
        if (!ConfirmMutation(args[0].ToUpperInvariant(), game, args[4], args[5], registry, receipt.PackageName, null))
            return 5;
        if (args[0] == "restore") ModVersionSwitch.RequireExclusiveActivation(game, args[4], args[5], registry, receiptId.ToString("N"), receipt, catalog, cancellation.Token);
        inspection = ModLifecycleReceipt.SetEnabled(game, args[4], args[5], receipt, args[0] == "restore", cancellation.Token);
    }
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
finally
{
    if (interactive && !cancellation.IsCancellationRequested)
    {
        Console.WriteLine("Press Enter to close the ModHost.");
        Console.ReadLine();
    }
}

static string[]? ReadInteractiveCommand()
{
    Console.WriteLine("GearWin ModHost — experimental");
    Console.WriteLine("1  Verify receipt");
    Console.WriteLine("2  Download verified ZIP to cache");
    Console.WriteLine("3  Install isolated ZIP");
    Console.WriteLine("4  Disable registered mod");
    Console.WriteLine("5  Restore registered mod");
    Console.WriteLine("0  Exit");
    Console.Write("Select: ");
    string? action = Console.ReadLine() switch
    {
        "1" => "verify", "2" => "download", "3" => "install",
        "4" => "disable", "5" => "restore", _ => null
    };
    if (action == null) return null;
    string[] labels = action == "download"
        ? new[] { "Approved HTTPS host", "Package HTTPS URL", "Expected SHA-256", "Expected bytes",
            "Existing cache directory", "Game directory", "Package ID", "Package version" }
        : action == "install"
            ? new[] { "Provider (Steam/Epic/EA/GOG/Ubisoft/Xbox)", "Game ID", "Game directory",
                "Existing active mod directory", "Existing disabled mod directory", "Existing separate registry directory",
                "Package name", "Local ZIP path" }
            : new[] { "Provider (Steam/Epic/EA/GOG/Ubisoft/Xbox)", "Game ID", "Game directory",
                "Existing active mod directory", "Existing disabled mod directory", "Existing separate registry directory",
                "Receipt ID (32 hex characters)" };
    Console.WriteLine("Enter the requested values independently; no receipt-supplied paths are automatically approved.");
    var values = new List<string> { action };
    foreach (var label in labels)
    {
        Console.Write(label + " (blank cancels): ");
        var value = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(value) || value.Length > 2048 || value.Any(char.IsControl)) return null;
        values.Add(value.Trim());
    }
    return values.ToArray();
}

static bool ConfirmMutation(string action, GameEntry game, string active, string disabled, string registry,
    string package, string? zip)
{
    // Require a direct interactive console, never redirected approval.
    if (Console.IsInputRedirected || Console.IsOutputRedirected || Console.IsErrorRedirected) return false;
    static string Safe(string value) => new(value.Select(c => char.IsControl(c) ? '?' : c).ToArray());
    Console.Error.WriteLine("EXPERIMENTAL: close the game and its mod loader before continuing.");
    Console.Error.WriteLine("Confirm that the selected game supports isolated per-mod folders and never scans the disabled directory.");
    Console.Error.WriteLine("Game: " + Safe(game.Launcher + ":" + game.Id + " | " + game.InstallDir));
    Console.Error.WriteLine("Active: " + Safe(active));
    Console.Error.WriteLine("Disabled: " + Safe(disabled));
    Console.Error.WriteLine("Registry: " + Safe(registry));
    Console.Error.WriteLine("Package: " + Safe(package));
    if (zip != null) Console.Error.WriteLine("ZIP: " + Safe(zip));
    Console.Error.WriteLine("No existing game file will be intentionally overwritten. Mods may contain executable code.");
    Console.Error.Write("Type " + action + " to confirm these paths and conditions: ");
    return string.Equals(Console.ReadLine(), action, StringComparison.Ordinal);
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
