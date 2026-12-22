using System.Globalization;
using System.Text.Json;
using GearWin.Migration;

try
{
    switch (args)
    {
        case ["preflight", string from, string to]:
            var check = FileTransfer.Inspect(from, to);
            WriteJson(check);
            return check.Ready ? 0 : 3;
        case ["copy-files", string source, string destination, "--confirm-copy"]:
            using (var cancellation = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
                Console.CancelKeyPress += handler;
                try
                {
                    var copy = FileTransfer.CopyToNewFolder(source, destination, ct: cancellation.Token);
                    WriteJson(copy);
                    return copy.Complete ? 0 : 3;
                }
                catch (OperationCanceledException) { return 3; }
                finally { Console.CancelKeyPress -= handler; }
            }
        case ["recover-archive", string archivePath, string recoveryFolder, "--confirm-copy"]:
            using (var cancellation = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
                Console.CancelKeyPress += handler;
                try
                {
                    var recovered = ArchiveRecovery.ExtractToNewFolder(archivePath, recoveryFolder, cancellation.Token);
                    WriteJson(recovered);
                    return recovered.Complete ? 0 : 3;
                }
                finally { Console.CancelKeyPress -= handler; }
            }
        case ["copy-profile", string profileDestination, "--confirm-copy", .. var folders]:
            using (var cancellation = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
                Console.CancelKeyPress += handler;
                try
                {
                    var bundle = ProfileBundle.CopySelectedFolders(folders, profileDestination, cancellation.Token);
                    WriteJson(bundle);
                    return bundle.Complete ? 0 : 3;
                }
                finally { Console.CancelKeyPress -= handler; }
            }
        case ["verify-profile", string profilePath]:
            using (var cancellation = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
                Console.CancelKeyPress += handler;
                try
                {
                    var verified = ProfileIntegrity.Verify(profilePath, cancellation.Token);
                    WriteJson(verified);
                    return verified.Complete ? 0 : 3;
                }
                finally { Console.CancelKeyPress -= handler; }
            }
        case ["rehearse-profile", string rehearsalSource, string rehearsalTarget]:
            using (var cancellation = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
                Console.CancelKeyPress += handler;
                try
                {
                    var rehearsal = ProfileBundle.Rehearse(rehearsalSource, rehearsalTarget, cancellation.Token);
                    WriteJson(rehearsal);
                    return rehearsal.Ready ? 0 : 3;
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return 3; }
                finally { Console.CancelKeyPress -= handler; }
            }
        case ["stage-profile", string profileSource, string profileTarget, "--confirm-copy"]:
            using (var cancellation = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
                Console.CancelKeyPress += handler;
                try
                {
                    var staged = ProfileBundle.StageVerifiedBundle(profileSource, profileTarget, cancellation.Token);
                    WriteJson(staged);
                    return staged.Complete ? 0 : 3;
                }
                finally { Console.CancelKeyPress -= handler; }
            }
        case ["proton-list", string library]:
            WriteJson(ProtonSaves.List(library));
            return 0;
        case ["proton-saves", string recoveredSaves, string steamLibrary, string appId, string gameFolder, .. var confirm]
            when uint.TryParse(appId, NumberStyles.None, CultureInfo.InvariantCulture, out var application) &&
                 (confirm.Length == 0 || confirm is ["--confirm-copy"]):
            var saves = ProtonSaves.Transfer(recoveredSaves, steamLibrary, application, gameFolder, copy: confirm.Length == 1);
            WriteJson(saves);
            return saves.Ready ? 0 : 3;
        case ["editor-restore", string restoreEditor, "--confirm-restore"]:
            var restored = EditorPreferences.Restore(restoreEditor);
            WriteJson(new { Status = restored.ToString() });
            return restored == EditorRestoreStatus.Restored ? 0 : 3;
        case ["editor-preview", string editorBundle, string relativeSettings, string editorId, .. var previewFlags]
            when previewFlags is [] or ["--merge"]:
            var editorPreview = EditorPreferences.Import(editorBundle, relativeSettings, editorId, mergeExisting: previewFlags.Length == 1);
            WriteJson(editorPreview);
            return editorPreview.Complete ? 0 : 3;
        case ["editor-import", string importBundle, string importSettings, string importEditor, "--confirm-import", .. var importFlags]
            when importFlags is [] or ["--merge"]:
            using (var cancellation = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
                Console.CancelKeyPress += handler;
                try
                {
                    var imported = EditorPreferences.Import(importBundle, importSettings, importEditor, previewOnly: false, ct: cancellation.Token,
                        mergeExisting: importFlags.Length == 1);
                    WriteJson(imported);
                    return imported.Complete ? 0 : 3;
                }
                finally { Console.CancelKeyPress -= handler; }
            }
        case ["health"] or ["health", "--html"] or ["health", "--smart-stdin"] or ["health", "--smart-stdin", "--html"] or
             ["health", "--smart-device", _] or ["health", "--smart-device", _, "--html"]:
            using (var cancellation = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
                Console.CancelKeyPress += handler;
                try
                {
                    var imported = args.Contains("--smart-stdin", StringComparer.Ordinal)
                        ? LinuxSmartEvidence.Parse(await LinuxSmartEvidence.ReadBoundedAsync(Console.In, cancellation.Token)) : null;
                    var live = args.Length >= 3 && args[1] == "--smart-device"
                        ? await LinuxSmartReader.ReadAsync(args[2], cancellation.Token) : null;
                    var observation = (await LinuxHealthDiagnostics.CaptureAsync(cancellation.Token)) with { ImportedSmart = imported, LiveSmart = live };
                    if (args.Contains("--html", StringComparer.Ordinal)) Console.WriteLine(LinuxHealthReport.Render(observation));
                    else WriteJson(observation);
                    return live != null && live.Status != "ReportReturned" ? 3 : 0;
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return 3; }
                finally { Console.CancelKeyPress -= handler; }
            }
        case ["linux-system"]:
            using (var cancellation = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
                Console.CancelKeyPress += handler;
                try { WriteJson(await PackageVerifier.ReviewLinuxSystemAsync(cancellation.Token)); return 0; }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return 3; }
                finally { Console.CancelKeyPress -= handler; }
            }
        case ["linux-packages"]:
            using (var cancellation = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
                Console.CancelKeyPress += handler;
                try { WriteJson(await PackageVerifier.ReviewLinuxAsync(cancellation.Token)); return 0; }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return 3; }
                finally { Console.CancelKeyPress -= handler; }
            }
        case ["inspect"]:
            WriteJson(new ProfileDocument(PackagePlanner.SchemaVersion, PackageDiscovery.InspectHost()));
            return 0;
        case ["inventory", .. var selected]:
            var inventory = ApplicationDiscovery.InspectHost();
            if (OperatingSystem.IsWindows())
            {
                try
                {
                    var packaged = await WindowsPackagedInventory.ScanAsync();
                    inventory = ApplicationDiscovery.AddPackagedApps(inventory,
                        packaged.Apps.Select(a => (a.Name, a.PackageFullName, a.IsStore)), packaged.Incomplete);
                }
                catch (Exception ex) when (ex is IOException or TimeoutException or System.ComponentModel.Win32Exception or JsonException or UnauthorizedAccessException)
                {
                    inventory = inventory with { Warnings = inventory.Warnings.Concat(new[] { "Packaged application inventory unavailable." }).ToArray() };
                }
            }
            if (selected.Length > 0)
            {
                if (!OperatingSystem.IsWindows())
                    throw new ArgumentException("Inventory options are available on Windows only.");
                var rest = selected.ToList();
                if (rest.Remove("--machine"))
                    inventory = ApplicationDiscovery.AddMachinePackages(inventory, await WindowsPackagedInventory.ScanMachineAsync());
                int folder = rest.IndexOf("--portable-folder");
                if (folder >= 0)
                {
                    if (folder + 1 >= rest.Count) throw new ArgumentException("--portable-folder needs a folder.");
                    inventory = ApplicationDiscovery.AddDiscoveredExecutables(inventory, PortableDiscovery.Scan(Path.GetFullPath(rest[folder + 1])));
                    rest.RemoveRange(folder, 2);
                }
                if (rest.Count > 0)
                {
                    if (rest[0] != "--selected-exe" || rest.Count < 2 || rest.Count > 101)
                        throw new ArgumentException("Use inventory [--machine] [--portable-folder <folder>] [--selected-exe <file.exe> ...] (maximum 100).");
                    if (rest.Skip(1).Any(p => !File.Exists(p)))
                        throw new ArgumentException("Each selected executable must exist.");
                    inventory = ApplicationDiscovery.AddSelectedExecutables(inventory, rest.Skip(1).Select(p => Path.GetFileName(p)));
                }
            }
            WriteJson(inventory);
            return 0;
        case ["plan", string manifestPath, .. var options]:
            await WritePlanAsync(manifestPath, options);
            return 0;
        case ["--help"] or ["-h"]:
            PrintUsage(Console.Out);
            return 0;
        default:
            PrintUsage(Console.Error);
            return 2;
    }
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
{
    foreach (char character in error.Message)
    {
        if (char.IsControl(character) || char.GetUnicodeCategory(character) == UnicodeCategory.Format)
            Console.Error.Write($"\\u{(int)character:x4}");
        else
            Console.Error.Write(character);
    }
    Console.Error.WriteLine();
    return 2;
}

void WriteJson<T>(T value) => Console.WriteLine(MigrationDocuments.SerializeFile(value));

async Task WritePlanAsync(string manifestPath, string[] options)
{
    string? targetPath = null;
    string? inventoryPath = null;
    string? destinationInventoryPath = null;
    bool verify = false;
    for (int i = 0; i < options.Length; i++)
    {
        if (options[i] == "--verify" && !verify)
        {
            verify = true;
            continue;
        }
        if (options[i] is not ("--target" or "--inventory" or "--destination-inventory"))
            throw new ArgumentException($"Unknown or duplicate option {options[i]}.");
        if (i + 1 == options.Length || options[i + 1].StartsWith("--", StringComparison.Ordinal))
            throw new ArgumentException($"Expected a file path after {options[i]}.");
        switch (options[i])
        {
            case "--target" when targetPath is null: targetPath = options[++i]; break;
            case "--inventory" when inventoryPath is null: inventoryPath = options[++i]; break;
            case "--destination-inventory" when destinationInventoryPath is null: destinationInventoryPath = options[++i]; break;
            default: throw new ArgumentException($"Unknown or duplicate option {options[i]}.");
        }
    }

    if (verify && targetPath is not null)
        throw new ArgumentException("Run --verify on the destination and omit --target to query that computer's local metadata.");

    PackageProfile target;
    if (targetPath is null)
        target = PackageDiscovery.InspectHost();
    else target = MigrationDocuments.ReadTarget(targetPath);
    var manifest = MigrationDocuments.Read<PackageManifest>(manifestPath);
    var inventory = inventoryPath is null ? null : MigrationDocuments.Read<ApplicationInventory>(inventoryPath);
    var destination = destinationInventoryPath is null ? null : MigrationDocuments.Read<ApplicationInventory>(destinationInventoryPath);
    var document = MigrationDocuments.CreatePlan(target, manifest, inventory, destination);
    if (verify)
        document = document with { Applications = await PackageVerifier.VerifyAsync(document.Applications) };
    WriteJson(document);
}

static void PrintUsage(TextWriter output)
{
    output.WriteLine("GearWin Migration — package inventory and installation preview");
    output.WriteLine("  inspect");
    output.WriteLine("  linux-packages (Linux only; desktop inventory and local package update evidence)");
    output.WriteLine("  linux-system (Linux only; process, startup, loaded-module and service review)");
    output.WriteLine("  health [--smart-stdin | --smart-device <whole-device-name>] [--html] (Linux only; explicit SMART observation)");
    output.WriteLine("  inventory [--machine] [--portable-folder <folder>] [--selected-exe <file.exe> ...] (Windows only; names only; --machine needs administrator rights)");
    output.WriteLine("  preflight <source-folder> <destination-folder>");
    output.WriteLine("  copy-files <source-folder> <destination-folder> --confirm-copy (Windows or Linux x64 with statx; new folder only)");
    output.WriteLine("  recover-archive <archive.zip> <destination-folder> --confirm-copy (new folder; no live settings changed)");
    output.WriteLine("  proton-list <steamapps-folder> (Steam applications that have a Proton prefix)");
    output.WriteLine("  proton-saves <recovered-folder> <steamapps-folder> <app-id> <\"My Games/Name\"> [--confirm-copy] (adds missing save files only)");
    output.WriteLine("  copy-profile <destination-folder> --confirm-copy <source-folder> ... (1–16 explicit folders)");
    output.WriteLine("  verify-profile <profile-folder> (schema 2)");
    output.WriteLine("  rehearse-profile <profile-folder> <destination-folder> (read-only integrity and destination checks)");
    output.WriteLine("  stage-profile <profile-folder> <destination-folder> --confirm-copy");
    output.WriteLine("  editor-preview <profile-folder> <relative-settings.json> <vscode|vscode-insiders|vscodium|cursor> [--merge]");
    output.WriteLine("  editor-import <profile-folder> <relative-settings.json> <editor> --confirm-import [--merge] (without --merge: new settings file only)");
    output.WriteLine("  editor-restore <editor> --confirm-restore (undo the last import while the file is unchanged)");
    output.WriteLine("  plan <manifest.json> [--target <profile.json> | --verify] [--inventory <inventory.json>] [--destination-inventory <destination.json>]");
}

