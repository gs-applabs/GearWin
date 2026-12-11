using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    public record WingetUpdate(string Name, string Id, string CurrentVersion, string AvailableVersion, string Source)
    {
        public bool ReviewOnly { get; init; }
        public bool IsOptionalWindowsUpdate { get; init; }
    }
    internal sealed record UpdateScanEvidence(IReadOnlyList<WingetUpdate> Rows, bool AppSourcesConfirmed, bool WindowsConfirmed)
    {
        internal WingetComComparison? ComComparison { get; init; }
        internal int? WindowsRequiredCount { get; init; }
    }

    // Πλήρης C# port του Optimizer.ps1's Complete-WingetListLoad/Get-UpgradeCommandForSource
    // (~11112-11760): πέρα από το βασικό "winget upgrade", σαρώνει ΚΑΙ το επίσημο Microsoft Store CLI
    // ("store updates") ΚΑΙ 10 επιπλέον package managers (pip/npm/pnpm/chocolatey/scoop/gem/cargo/
    // dotnet/psmodule/composer) - κάθε provider ανεξάρτητος (best-effort, ένας που λείπει/αποτυγχάνει
    // δεν εμποδίζει τους υπόλοιπους), με συγχώνευση/αφαίρεση διπλότυπων ίδια με το ps1 original.
    public static class WingetService
    {
        // 6.9.1: ακύρωση σάρωσης - το token ορίζεται από την οθόνη ενημερώσεων· κάθε εξωτερικό εργαλείο (winget/pip/npm/git...) σκοτώνεται (δέντρο διεργασιών)
        // όταν ακυρωθεί και οι πάροχοι ελέγχουν το token μεταξύ τους.
        private static readonly AsyncLocal<CancellationToken> LegacyScanToken = new();
        private static readonly AsyncLocal<CancellationToken> ActiveScanToken = new();
        // Compatibility with existing UI/test callers; token flows only with its own async operation.
        public static CancellationToken ScanToken { get => LegacyScanToken.Value; set => LegacyScanToken.Value = value; }

        public static Task<IReadOnlyList<WingetUpdate>> ScanAsync() =>
            ScanCoordinatedAsync(ScanToken, true, CorePriority.User);

        internal static async Task<IReadOnlyList<WingetUpdate>> ScanCoordinatedAsync(CancellationToken ct, bool includeWindows, CorePriority priority) =>
            (await ScanWithEvidenceAsync(ct, includeWindows, priority)).Rows;

        internal static Task<UpdateScanEvidence> ScanWithEvidenceAsync(CancellationToken ct, bool includeWindows, CorePriority priority) =>
            GearWinCore.RunAsync(CoreWork.UpdateScan, () => ScanCoreAsync(ct, includeWindows), priority, ct);

        // A bounded, read-only audit of the actual CLI, not an alternate installer.
        internal static Task<IReadOnlyList<WingetUpdate>?> ReadWingetCliEvidenceAsync(CancellationToken ct) =>
            GearWinCore.RunAsync(CoreWork.UpdateScan, async () =>
            {
                var prior = ActiveScanToken.Value;
                try
                {
                    ActiveScanToken.Value = ct;
                    return await ReadScopedWingetOffersWithinLeaseAsync(ct);
                }
                finally { ActiveScanToken.Value = prior; }
            }, CorePriority.User, ct);

        // A successful process is not sufficient evidence of a complete table.
        // Never reinterpret a missing/blank source cell as an explicit identity.
        internal static IReadOnlyList<WingetUpdate>? InterpretScopedWingetOffers(string output, int exitCode, bool started)
        {
            if (!started || exitCode != 0) return null;
            var clean = Regex.Replace(output, @"\x1B\[[0-9;?]*[a-zA-Z]", "").Replace('\r', '\n');
            var rows = ParseWingetTable(clean, requireExplicitSource: true, scopedSource: "winget");
            // A permissive parse exposes rows discarded because their source is absent or foreign.
            // Do not certify a partial table even when the CLI omits a total line.
            if (ParseWingetTable(clean).Count != rows.Count) return null;
            var explicitEmpty = Regex.IsMatch(clean, @"(?im)^\s*(No applicable upgrade found\.?|No available upgrade found\.?|0 upgrades? available\.?)\s*$");
            if (rows.Any(row => row.Source != "winget" || !IsSafePackageId(row.Id, row.Source) ||
                string.IsNullOrWhiteSpace(row.CurrentVersion) || !IsExactWingetVersion(row.AvailableVersion) ||
                row.Id.Contains('…') || row.CurrentVersion.Contains('…') || row.AvailableVersion.Contains('…'))) return null;
            if (rows.Select(row => row.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Count) return null;
            var totals = Regex.Matches(clean, @"(?im)^\s*(\d+) upgrades? available\.?\s*$");
            if (totals.Count > 1 || (totals.Count == 1 &&
                (!int.TryParse(totals[0].Groups[1].Value, out int count) || count != rows.Count))) return null;
            if (rows.Count > 0) return explicitEmpty ? null : rows;
            // An empty marker must not mask a malformed table.
            if (Regex.IsMatch(clean, @"(?im)^\s*Name\s+Id\s+Version")) return null;
            return explicitEmpty ? Array.Empty<WingetUpdate>() : null;
        }

        private static async Task<IReadOnlyList<WingetUpdate>?> ReadScopedWingetOffersWithinLeaseAsync(CancellationToken ct)
        {
            IReadOnlyList<WingetUpdate>? confirmedEmpty = null;
            foreach (var verb in new[] { "list --upgrade-available", "upgrade" })
            {
                ct.ThrowIfCancellationRequested();
                var result = await RunToolAsync("winget.exe",
                    verb + " --source winget --accept-source-agreements --disable-interactivity",
                    TimeSpan.FromSeconds(90), closeInput: true);
                var rows = InterpretScopedWingetOffers(result.Output, result.ExitCode, result.Started);
                if (Environment.GetEnvironmentVariable("GEARWIN_LIVE_WINGET_AUDIT") == "1")
                {
                    var diagnostic = new string(result.Output.Take(5000).Select(c =>
                        char.IsControl(c) && c is not ('\r' or '\n' or '\t') ? ' ' : c).ToArray());
                    Console.WriteLine($"WinGet CLI audit {verb}: started={result.Started}, code={result.ExitCode}, chars={result.Output.Length}, parsed={rows?.Count.ToString() ?? "unknown"}\n{diagnostic}");
                }
                if (rows is { Count: > 0 }) return rows;
                if (rows != null) confirmedEmpty = rows;
            }
            return confirmedEmpty;
        }

        private static async Task<UpdateScanEvidence> ScanCoreAsync(CancellationToken ct, bool includeWindows)
        {
            ActiveScanToken.Value = ct;
            ct.ThrowIfCancellationRequested();
            var results = new List<WingetUpdate>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool appConfirmed = true, windowsConfirmed = !includeWindows;
            int? windowsRequiredCount = null;

            // Windows Update (μηχανισμός WMT 6.7, βλ. WindowsUpdateService): ανεξάρτητο από το winget - πριν, οι ενημερώσεις
            // Windows δεν εμφανίζονταν ΠΟΥΘΕΝΑ στη λίστα (μόνο ένας αριθμός στην Αρχική από το background check).
            if (includeWindows) foreach (var wu in await ScanWindowsUpdatesAsync((ok, count) => { windowsConfirmed = ok; windowsRequiredCount = count; }))
                if (seenIds.Add($"windowsupdate:{wu.Id}")) results.Add(wu);

            var (wingetOutput, wingetExitCode, wingetStarted) = await RunToolAsync("winget.exe",
                "upgrade --include-unknown --accept-source-agreements --disable-interactivity");
            // A missing WinGet must not suppress the independent Store and other providers.
            if (wingetStarted && wingetExitCode == 0)
            {
                var parsed = ParseWingetTable(wingetOutput, requireExplicitSource: true);
                if (parsed.Count != ParseWingetTable(wingetOutput).Count) appConfirmed = false;
                foreach (var u in parsed)
                {
                    if (!IsSafePackageId(u.Id, u.Source)) { appConfirmed = false; continue; }
                    if (seenIds.Add($"{u.Source}:{u.Id}")) results.Add(u);
                }
            }
            else appConfirmed = false;

            // Recover a missing winget-source table through a source-scoped read-only query.
            // Do not turn a failed aggregate scan into a complete result.
            if (!results.Any(row => row.Source == "winget"))
            {
                var scoped = await ReadScopedWingetOffersWithinLeaseAsync(ct);
                if (scoped == null) appConfirmed = false;
                else foreach (var row in scoped)
                    if (seenIds.Add($"{row.Source}:{row.Id}")) results.Add(row);
            }

            // The official optional COM-backed module is read-only here. CLI remains
            // authoritative for actionable targets and pins; disagreement is evidence,
            // not permission to install an unverified version.
            WingetComComparison? comparison = null;
            // App-only retries must retain the same hybrid reconciliation semantics as full scans.
            {
                var com = await WingetComInventory.ReadAsync(ct);
                if (com != null)
                {
                    comparison = WingetComInventory.Compare(results, com);
                    results = WingetComInventory.Reconcile(results, com).ToList();
                    foreach (var row in results) seenIds.Add($"{row.Source}:{row.Id}");
                    if (comparison.Conflicts > 0 || comparison.ComOnly > 0) appConfirmed = false;
                    Trace.TraceInformation($"WinGet COM comparison: matched={comparison.Matched}, cliOnly={comparison.CliOnly}, comOnly={comparison.ComOnly}, conflicts={comparison.Conflicts}");
                }
            }

            // Microsoft Store CLI ("store updates") - αντικατέστησε το παλιό "winget upgrade --source
            // msstore" στο ps1 (v1.9.6): τεκμηριωμένα πιο αξιόπιστο, το ΙΔΙΟ εργαλείο που χρησιμοποιεί
            // το Store εσωτερικά.
            ActiveScanToken.Value.ThrowIfCancellationRequested();
            foreach (var u in AdditionalStoreRows(results, await ScanMsStoreAsync(() => appConfirmed = false)))
            {
                if (seenIds.Add($"{u.Source}:{u.Id}")) results.Add(u);
            }

            // 10 επιπλέον package managers - καθένας best-effort, ανεξάρτητος.
            var otherScans = new (string Source, Func<Action, Task<List<WingetUpdate>>>)[]
            {
                ("pip", ScanPipAsync),
                ("npm", ScanNpmAsync),
                ("pnpm", ScanPnpmAsync),
                ("chocolatey", ScanChocolateyAsync),
                ("scoop", ScanScoopAsync),
                ("gem", ScanGemAsync),
                ("cargo", ScanCargoAsync),
                ("dotnet", ScanDotnetToolsAsync),
                ("psmodule", ScanPsModuleAsync),
                ("composer", ScanComposerAsync),
            };
            foreach (var (providerName, scan) in otherScans)
            {
                ActiveScanToken.Value.ThrowIfCancellationRequested();
                List<WingetUpdate> found;
                try { found = await scan(() => appConfirmed = false); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { appConfirmed = false; CrashLogService.Write("Update scan provider '" + providerName + "' failed", ex); continue; }   // 6.9.1: όχι πια σιωπηλά
                foreach (var u in found)
                {
                    if (!IsVerifiedProviderRow(u)) { appConfirmed = false; continue; }
                    if (seenIds.Add($"{u.Source}:{u.Id}")) results.Add(u);
                }
            }

            // 6.9.0: repos git στους φακέλους που δήλωσε ο χρήστης (μόνο fast-forward pull στην ενημέρωση)
            try
            {
                var roots = AppSettingsService.Current.GitRepoRoots;
                if (roots.Count > 0)
                    foreach (var u in await GitRepoUpdateService.ScanAsync(roots, ct, () => appConfirmed = false))
                        if (seenIds.Add($"git:{u.Id}")) results.Add(u);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { appConfirmed = false; System.Diagnostics.Debug.WriteLine("git repo scan failed: " + ex.Message); }
            ct.ThrowIfCancellationRequested();
            return new UpdateScanEvidence(results, appConfirmed, windowsConfirmed) { ComComparison = comparison, WindowsRequiredCount = windowsRequiredCount };
        }

        private static async Task<List<WingetUpdate>> ScanWindowsUpdatesAsync(Action<bool, int?> report)
        {
            var list = new List<WingetUpdate>();
            try
            {
                var scan = await WindowsUpdateService.ScanWithinLeaseAsync(ActiveScanToken.Value);
                report(scan.Success, scan.Success ? scan.Updates.Count(u => !u.IsOptional) : null);
                if (!scan.Success) return list;
                foreach (var u in scan.Updates)
                {
                    var name = u.IsOptional ? $"[{LanguageService.T("WU_Optional")}] {u.Title}" : u.Title;
                    if (!string.IsNullOrEmpty(u.KbArticleId) && !name.Contains(u.KbArticleId, StringComparison.OrdinalIgnoreCase)) name += $" ({u.KbArticleId})";
                    var kind = u.IsOptional ? LanguageService.T("WU_Optional")
                        : u.Severity != null ? $"{LanguageService.T("WU_Security")}: {u.Severity}"
                        : LanguageService.T("WU_Important");
                    list.Add(new WingetUpdate(name, u.RowId, string.IsNullOrEmpty(u.Category) ? "Windows Update" : u.Category.Split(',')[0].Trim(), kind, "windowsupdate") { IsOptionalWindowsUpdate = u.IsOptional });
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { report(false, null); }
            return list;
        }

        // Port του $global:btnCheckMsStore του ps1 (~11240): το "store updates" CLI ΔΕΝ πιάνει πάντα
        // ΟΛΕΣ τις εκκρεμείς ενημερώσεις Metro/UWP εφαρμογών (επιβεβαιωμένο, τεκμηριωμένο όριο -
        // παραμένει "Preview" tool). Αυτό ενεργοποιεί ΠΡΑΓΜΑΤΙΚΗ σάρωση μέσω του επίσημου
        // MDM_EnterpriseModernAppManagement_AppManagement01 CIM provider (το ΙΔΙΟ μηχανισμό που
        // χρησιμοποιεί το ίδιο το Store όταν ο χρήστης πατά "Check for updates" εκεί) και ανοίγει τη
        // σελίδα Downloads & Updates του Store για επιβεβαίωση/εγκατάσταση - η σάρωση ΔΕΝ επιστρέφει
        // λίστα (μόνο ενεργοποιεί σάρωση στο παρασκήνιο), τα αποτελέσματα εμφανίζονται ΜΕΣΑ στο Store.
        public static void TriggerMsStoreUpdateScanAndOpen()
        {
            TriggerMsStoreUpdateScan();
            ShellLauncher.Open("ms-windows-store://downloadsandupdates");
        }

        // Μόνο το MDM UpdateScanMethod (Invoke-WmtStoreAppUpdateScan του WMT) - χωρίς άνοιγμα Store.
        public static void TriggerMsStoreUpdateScan()
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\cimv2\mdm\dmmap",
                    "SELECT * FROM MDM_EnterpriseModernAppManagement_AppManagement01");
                foreach (ManagementObject obj in searcher.Get())
                {
                    obj.InvokeMethod("UpdateScanMethod", null);
                    break;
                }
            }
            catch
            {
                // Ίδια ανοχή με το ps1 original - αν ο MDM provider δεν είναι διαθέσιμος σε αυτό το
                // build Windows, απλά παραλείπεται το ενεργό trigger.
            }
        }

        // Ορίζεται όταν μια ενημέρωση Windows ολοκληρώθηκε αλλά απαιτεί επανεκκίνηση - το UI το δείχνει στη σύνοψη.
        public static bool RestartRequiredAfterUpdates { get; set; }

        // Για την προγραμματισμένη νυχτερινή ενημέρωση (AutoUpdateService): μόνο πηγές winget, σιωπηλά, χωρίς αλληλεπίδραση. Το winget
        // σέβεται τα pins (winget pin) και παραλείπει πακέτα χωρίς γνωστή έκδοση (χωρίς --include-unknown) - ασφαλές για μη επιβλεπόμενη εκτέλεση.
        public static Task<(bool Started, int ExitCode, string Output)> UpgradeAllSilentAsync() =>
            GearWinCore.RunAsync(CoreWork.SoftwareChange, UpgradeAllCoreAsync, CorePriority.Background);

        // Store UI requires an interactive session; unattended upgrades must not select it.
        internal const string NightlyWingetArguments = "upgrade --all --source winget --silent --accept-source-agreements --accept-package-agreements --disable-interactivity";

        private static async Task<(bool Started, int ExitCode, string Output)> UpgradeAllCoreAsync()
        {
            var (output, exitCode, started) = await RunToolAsync("winget.exe",
                NightlyWingetArguments, TimeSpan.FromMinutes(90));
            return (started, exitCode, output);
        }

        public static async Task<bool> UpgradeAsync(string id, string source) => (await UpgradeDetailedAsync(id, source)).Ok;

        // Όπως το WMT 6.7 (Winget failure logs / ErrorCodes): επιστρέφει ΚΑΙ τον πραγματικό λόγο αποτυχίας
        // από τον exit code (HRESULT του winget), ώστε το UI να λέει π.χ. "άλλη τεχνολογία εγκατάστασης"
        // αντί για μια αόριστη αποτυχία.
        public static Task<(bool Ok, string? Reason)> UpgradeDetailedAsync(string id, string source) =>
            UpgradeDetailedCoreAsync(id, source, null, CancellationToken.None);

        internal static Task<(bool Ok, string? Reason)> UpgradeDetailedAsync(WingetUpdate update, CancellationToken ct) =>
            update.ReviewOnly ? Task.FromResult<(bool Ok, string? Reason)>((false, LanguageService.T("Mig_ResultUnconfirmed"))) :
                UpgradeDetailedCoreAsync(update.Id, update.Source, update.AvailableVersion, ct);

        private static async Task<(bool Ok, string? Reason)> UpgradeDetailedCoreAsync(string id, string source, string? selectedVersion, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (!IsSafePackageId(id, source)) return (false, LanguageService.T("Pkg_UnsafeId"));
            if (string.Equals(source, "msstore", StringComparison.OrdinalIgnoreCase))
            {
                // Legacy entry point has no reliable display title. Never treat a URI launch as success.
                var outcome = await UpgradeStoreAsync(new WingetUpdate("", id, "", "", "msstore"),
                    ct, allowUiFallback: false);
                return (outcome is StoreUpdateOutcome.Updated or StoreUpdateOutcome.AlreadyCurrent,
                    outcome is StoreUpdateOutcome.Updated or StoreUpdateOutcome.AlreadyCurrent ? null : "Store update not verified: " + outcome);
            }
            if (source == "windowsupdate")
            {
                var (ok, reboot, error) = await WindowsUpdateService.InstallCoordinatedAsync(id, CorePriority.User, ct);
                if (reboot) RestartRequiredAfterUpdates = true;
                return (ok, ok ? null : error);
            }
            if (source is "npm" or "pnpm" or "cargo" or "dotnet" || (source == "psmodule" && !TryModuleTarget(selectedVersion, out _)))
                return (false, ProviderOutput.ManualCommand(source, id) is { } manual
                    ? string.Format(LanguageService.T("Prov_Manual"), manual) : LanguageService.T("Prov_Unavailable"));
            using var lease = await GearWinCore.EnterAsync(CoreWork.SoftwareChange, ct: ct);
            ct.ThrowIfCancellationRequested();
            if (source == "psmodule") return await UpgradePsModuleWithinLeaseAsync(id, selectedVersion!);
            if (source == GitRepoUpdateService.Source) return await GitRepoUpdateService.PullAsync(id, ct);
            if (source == "winget" && selectedVersion != null)
                return await UpgradeExactWingetWithinLeaseAsync(id, selectedVersion, ct);
            var (fileName, arguments) = GetUpgradeCommandForSource(source, id);
            var (_, exitCode, started) = await RunToolAsync(fileName, arguments, TimeSpan.FromMinutes(5), userAction: true);
            if (!started) return (false, null);
            return exitCode == 0 ? (true, null) : (false, DescribeRunFailure(exitCode));
        }

        internal static bool IsExactWingetVersion(string? version) =>
            version != null && version.Length <= 128 &&
            Regex.IsMatch(version, @"\A[A-Za-z0-9][A-Za-z0-9._+~:-]*\z") &&
            !string.Equals(version, "Unknown", StringComparison.OrdinalIgnoreCase);

        internal static bool VerifyWingetVersion(string id, string version, string output, int exitCode, bool started)
        {
            if (!started || exitCode != 0 || !IsExactWingetVersion(version)) return false;
            var rows = ParseWingetTable(output, requireExplicitSource: true, scopedSource: "winget");
            return rows.Count == 1 && string.Equals(rows[0].Id, id, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(rows[0].CurrentVersion, version, StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<(bool Ok, string? Reason)> UpgradeExactWingetWithinLeaseAsync(string id, string version, CancellationToken ct)
        {
            if (!IsExactWingetVersion(version)) return (false, LanguageService.T("Mig_ResultUnconfirmed"));
            string list = $"list --id \"{id}\" --exact --source winget --accept-source-agreements --disable-interactivity";
            ct.ThrowIfCancellationRequested();
            var before = await RunToolAsync("winget.exe", list, TimeSpan.FromSeconds(60), closeInput: true);
            if (VerifyWingetVersion(id, version, before.Output, before.ExitCode, before.Started)) return (true, null);
            if (InterpretMigrationPresence(id, before.Output, before.ExitCode, before.Started) != MigrationPresence.Present)
                return (false, LanguageService.T("Mig_ResultUnconfirmed"));
            // Confirm the same target is still advertised; never downgrade a newer install.
            var rows = ParseWingetTable(before.Output, requireExplicitSource: true, scopedSource: "winget");
            if (rows.Count != 1 || !string.Equals(rows[0].AvailableVersion, version, StringComparison.OrdinalIgnoreCase))
                return (false, LanguageService.T("Mig_ResultUnconfirmed"));
            ct.ThrowIfCancellationRequested();
            var (fileName, arguments) = GetUpgradeCommandForSource("winget", id);
            var result = await RunToolAsync(fileName, arguments + $" --version \"{version}\"", TimeSpan.FromMinutes(5), userAction: true);
            if (!result.Started || result.ExitCode != 0) return (false, DescribeRunFailure(result.ExitCode));
            var after = await RunToolAsync("winget.exe", list, TimeSpan.FromSeconds(60), closeInput: true);
            return VerifyWingetVersion(id, version, after.Output, after.ExitCode, after.Started)
                ? (true, null) : (false, LanguageService.T("Mig_ResultUnconfirmed"));
        }

        // ΑΣΦΑΛΕΙΑ: τα ids των npm/pnpm/scoop/gem/composer/pip/cargo/dotnet/choco προέρχονται από την ΕΞΟΔΟ εξωτερικών
        // εργαλείων (όνομα πακέτου που ελέγχει ο συγγραφέας του πακέτου) και μπαίνουν σε γραμμή εντολών μέσω
        // `cmd.exe /c ...` ΜΕ ΥΨΗΛΑ ΔΙΚΑΙΩΜΑΤΑ - ένα id όπως `x" & calc & "` θα εκτελούσε αυθαίρετο κώδικα ως Administrator.
        // Άρα: αυστηρό whitelist (γράμματα, ψηφία, . _ - @ / + ~) για κάθε πηγή που περνά από cmd. Για winget/msstore
        // (κλήση χωρίς shell, ids όπως "ARP\Machine\X64\{GUID}" ή με κενά) αρκεί να μην υπάρχουν εισαγωγικά/χαρακτήρες ελέγχου.
        public static bool IsSafePackageId(string? id, string source)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length > 200 || id != id.Trim() || id.StartsWith("-")) return false;
            if (source == "windowsupdate") // "UpdateID|Revision" όπως το επιστρέφει το WUA
                return Regex.IsMatch(id, @"\A[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\|[0-9]{1,6}\z");
            if (source == GitRepoUpdateService.Source) return GitRepoUpdateService.IsSafeRepoPath(id);
            if (source is "winget" or "msstore")
                return !id.EndsWith("\\") && !id.Any(c => c == '"' || char.IsControl(c));
            if (source == "psmodule") return Regex.IsMatch(id, @"\A[A-Za-z0-9][A-Za-z0-9._-]*\z");
            if (source is not ("pip" or "npm" or "npm (global)" or "pnpm" or "pnpm (global)" or "chocolatey" or "scoop" or "gem" or "cargo" or "dotnet" or "psmodule" or "composer")) return false;
            return Regex.IsMatch(id, @"\A[A-Za-z0-9._@/+~\-]+\z");
        }

        // Not a process exit code: the user did not agree to run an unprotected tool as administrator.
        internal const int NotApprovedExit = int.MinValue + 1;

        private static string? DescribeRunFailure(int exitCode) =>
            exitCode == NotApprovedExit ? LanguageService.T("Tool_NotApproved") : DescribeExitCode(exitCode);

        // Υποσύνολο του $ErrorCodes του WMT 6.7 (winget AppInstallerErrors.h + συνήθεις MSI/Windows κωδικοί).
        public static string? DescribeExitCode(int exitCode)
        {
            var hex = "0x" + unchecked((uint)exitCode).ToString("x");
            return hex switch
            {
                "0x8a150001" => "WinGet internal error",
                "0x8a150002" => "Invalid WinGet arguments",
                "0x8a150003" => "WinGet command failed",
                "0x8a150004" => "Opening manifest failed",
                "0x8a150005" => "Cancelled",
                "0x8a150006" => "Running installer failed",
                "0x8a150008" => "Downloading installer failed",
                "0x8a15000b" => "WinGet source information is corrupt",
                "0x8a150010" => "No applicable installer for this system",
                "0x8a150011" => "Installer hash does not match the manifest",
                "0x8a150014" => "No packages found",
                "0x8a15008e" => "Different install technology than the current installation (uninstall and reinstall the app)",
                "0x80070005" => "Access denied",
                "0x80072ee7" => "DNS lookup failed",
                "0x80072f8f" => "SSL certificate error",
                "0x80073d02" => "Resources currently in use (close the app and retry)",
                _ => exitCode switch
                {
                    1602 => "Cancelled by user",
                    1603 => "Fatal MSI error",
                    1618 => "Another installation is in progress",
                    3010 => "Reboot required",
                    _ => null,
                },
            };
        }

        // ΝΕΟ - roadmap "νεότερες δυνατότητες winget στο UI" (pin/export/import). Το "winget pin"
        // αποτρέπει το ΙΔΙΟ το winget από το να προτείνει/εφαρμόζει μελλοντικές αναβαθμίσεις για ένα
        // συγκεκριμένο πακέτο (χρήσιμο για εφαρμογές που ο χρήστης θέλει σκόπιμα σε παλαιότερη
        // έκδοση, π.χ. συμβατότητα). Λειτουργεί ΜΟΝΟ για πακέτα από την πηγή winget (--id).
        public static async Task<bool> PinAsync(string id)
        {
            if (!IsSafePackageId(id, "winget")) return false;
            using var lease = await GearWinCore.EnterAsync(CoreWork.SoftwareChange);
            var (_, exitCode, started) = await RunToolAsync("winget.exe", $"pin add --id \"{id}\" --exact --source winget --accept-source-agreements --disable-interactivity", TimeSpan.FromSeconds(30));
            return started && exitCode == 0;
        }

        // "winget export" γράφει ΟΛΑ τα εγκατεστημένα πακέτα winget (ID + έκδοση + πηγή) σε ένα JSON -
        // μαζί με το ImportAsync παρακάτω, επιτρέπει "αντιγραφή λίστας εφαρμογών" σε νέο υπολογιστή,
        // ίδιο πνεύμα με το ήδη υπάρχον Named Profiles/tweak export αλλά για ΕΓΚΑΤΕΣΤΗΜΕΝΕΣ εφαρμογές
        // αντί για ρυθμίσεις.
        public static async Task<bool> ExportAsync(string filePath)
        {
            var (_, exitCode, started) = await RunToolAsync("winget.exe", $"export -o \"{filePath}\" --accept-source-agreements", TimeSpan.FromSeconds(60));
            return started && exitCode == 0;
        }

        // "winget import" εγκαθιστά/επαναφέρει όλα τα πακέτα ενός τέτοιου αρχείου - πολλαπλές
        // εγκαταστάσεις στη σειρά, οπότε ΠΟΛΥ μεγαλύτερο timeout από τα υπόλοιπα εργαλεία εδώ.
        public static async Task<bool> ImportAsync(string filePath)
        {
            using var lease = await GearWinCore.EnterAsync(CoreWork.SoftwareChange);
            var (_, exitCode, started) = await RunToolAsync("winget.exe",
                $"import -i \"{filePath}\" --accept-package-agreements --accept-source-agreements --ignore-versions", TimeSpan.FromMinutes(20));
            return started && exitCode == 0;
        }

        // Ίδια αντιστοίχιση με το Get-UpgradeCommandForSource του ps1 - τα script-wrapper εργαλεία
        // (npm/pnpm/scoop/gem/composer) περνάνε από cmd.exe /c, ΟΧΙ απευθείας exe (Process.Start με
        // UseShellExecute=false δεν ψάχνει .cmd/.ps1 wrappers στο PATH όπως κάνει ένα πραγματικό shell).
        // 6.8.0: απεγκατάσταση πακέτου από τη λίστα (winget, pip, npm/pnpm global, choco, scoop, gem, cargo, dotnet tool). null = δεν υποστηρίζεται
        // (π.χ. Windows Update, Microsoft Store). Ο id ελέγχεται ΠΡΙΝ με IsSafePackageId (ίδιο whitelist με τις αναβαθμίσεις).
        public static (string FileName, string Arguments)? GetUninstallCommandForSource(string source, string id) => source switch
        {
            "winget" => ("winget.exe", $"uninstall --id \"{id}\" --exact --source winget --silent --accept-source-agreements --disable-interactivity"),
            "pip" => ("python.exe", $"-m pip --disable-pip-version-check --no-input uninstall -y \"{id}\""),
            "npm (global)" => ("cmd.exe", $"/c npm uninstall -g \"{id}\""),
            "pnpm (global)" => ("cmd.exe", $"/c pnpm remove -g \"{id}\""),
            "chocolatey" => ("choco.exe", $"uninstall \"{id}\" -y"),
            "scoop" => ("cmd.exe", $"/c scoop uninstall \"{id}\""),
            "gem" => ("cmd.exe", $"/c gem uninstall \"{id}\" -x -a"),
            "cargo" => ("cargo.exe", $"uninstall \"{id}\""),
            "dotnet" => ("dotnet.exe", $"tool uninstall --global \"{id}\""),
            _ => null,
        };

        // 6.9.0: εγκατάσταση του SDI core (Snappy Driver Installer Origin) για τον ενημερωτή οδηγών - σταθερό id, ποτέ από είσοδο χρήστη.
        public const string SdioPackageId = "GlennDelahoy.SnappyDriverInstallerOrigin";

        public static async Task<(bool Ok, string? Reason)> InstallSdioAsync()
        {
            using var lease = await GearWinCore.EnterAsync(CoreWork.SoftwareChange);
            var (_, exitCode, started) = await RunToolAsync("winget.exe",
                "install --id " + SdioPackageId + " --exact --source winget --silent --accept-source-agreements --accept-package-agreements --disable-interactivity", TimeSpan.FromMinutes(10));
            if (!started) return (false, null);
            return exitCode == 0 ? (true, null) : (false, DescribeExitCode(exitCode));
        }

        public static async Task<(bool Ok, string? Reason)> UninstallAsync(string id, string source)
        {
            if (!IsSafePackageId(id, source)) return (false, LanguageService.T("Pkg_UnsafeId"));
            var cmd = GetUninstallCommandForSource(source, id);
            if (cmd == null) return (false, null);
            using var lease = await GearWinCore.EnterAsync(CoreWork.SoftwareChange);
            var (_, exitCode, started) = await RunToolAsync(cmd.Value.FileName, cmd.Value.Arguments, TimeSpan.FromMinutes(5), userAction: true);
            if (!started) return (false, null);
            return exitCode == 0 ? (true, null) : (false, DescribeRunFailure(exitCode));
        }

        private static (string FileName, string Arguments) GetUpgradeCommandForSource(string source, string id) => source switch
        {
            "winget" => ("winget.exe", $"upgrade --id \"{id}\" --exact --source winget --silent --accept-source-agreements --accept-package-agreements --disable-interactivity"),
            "msstore" => throw new InvalidOperationException("Use the verified Store update path."),
            "pip" => ("python.exe", $"-m pip --disable-pip-version-check --no-input install --upgrade \"{id}\""),
            "npm (global)" => ("cmd.exe", $"/c npm install -g \"{id}@latest\""),
            "npm" => ("cmd.exe", $"/c npm update \"{id}\""),
            "pnpm (global)" => ("cmd.exe", $"/c pnpm update -g \"{id}\""),
            "pnpm" => ("cmd.exe", $"/c pnpm update \"{id}\""),
            "chocolatey" => ("choco.exe", $"upgrade \"{id}\" -y"),
            "scoop" => ("cmd.exe", $"/c scoop update \"{id}\""),
            "gem" => ("cmd.exe", $"/c gem update \"{id}\""),
            "cargo" => ("cargo.exe", $"install \"{id}\" --force"),
            "dotnet" => ("dotnet.exe", $"tool update --global \"{id}\""),
            "composer" => ("cmd.exe", $"/c composer global update \"{id}\""),
            _ => throw new InvalidOperationException("Unsupported update provider."),
        };

        // Store CLI rows currently use the title as a synthetic ID. Only a
        // distinct, syntactically valid Store product ID may drive WinGet.
        internal static bool HasStoreProductId(WingetUpdate update) =>
            string.Equals(update.Source, "msstore", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(update.Id, update.Name, StringComparison.OrdinalIgnoreCase) &&
            Regex.IsMatch(update.Id, @"\A[A-Za-z0-9]{12,14}\z", RegexOptions.CultureInvariant);

        internal static IEnumerable<WingetUpdate> AdditionalStoreRows(IEnumerable<WingetUpdate> existing, IEnumerable<WingetUpdate> discovered)
        {
            var existingStore = existing.Where(u => string.Equals(u.Source, "msstore", StringComparison.OrdinalIgnoreCase)).ToArray();
            var names = existingStore.Select(u => u.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var ids = existingStore.Where(HasStoreProductId).Select(u => u.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // Preserve distinct explicit product IDs, even with the same title.
            // Suppress title-only duplicates only after explicit IDs are retained.
            foreach (var row in discovered.OrderByDescending(HasStoreProductId))
            {
                if (HasStoreProductId(row))
                {
                    if (!ids.Add(row.Id)) continue;
                    names.Add(row.Name.Trim());
                    yield return row;
                }
                else if (names.Add(row.Name.Trim())) yield return row;
            }
        }

        internal static string StoreUpgradeArguments(WingetUpdate update)
        {
            if (!HasStoreProductId(update)) throw new ArgumentException("Expected an exact Store product ID.");
            return $"upgrade --id \"{update.Id}\" --exact --source msstore --include-unknown --silent --accept-source-agreements --accept-package-agreements --disable-interactivity";
        }

        internal static bool StoreVersionAtLeast(string? installed, string? expected) =>
            Version.TryParse(installed, out var current) && Version.TryParse(expected, out var target) && current >= target;

        internal static bool StoreVersionAdvanced(string? before, string? after) =>
            Version.TryParse(before, out var oldVersion) && Version.TryParse(after, out var newVersion) && newVersion > oldVersion;

        internal static bool StoreReadbackConfirmsUpdate(string? before, string? after, string? expected) =>
            Version.TryParse(expected, out _) ? StoreVersionAtLeast(after, expected) : StoreVersionAdvanced(before, after);

        // A display title from store.exe is not a product ID. Use the existing
        // WinGet installed-inventory provider to resolve exactly one matching
        // installed Store product. Never use a search result for an uninstalled app.
        internal static bool SafeStoreLookupTitle(string title) =>
            !string.IsNullOrWhiteSpace(title) && title.Length <= 200 &&
            !title.Any(c => c == '"' || c == '\\' || char.IsControl(c) ||
                char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format);

        internal static WingetUpdate? ResolveInstalledStoreRow(WingetUpdate requested, string output)
        {
            if (!SafeStoreLookupTitle(requested.Name)) return null;
            var rows = ParseWingetTable(output, requireExplicitSource: true, scopedSource: "msstore").Where(row =>
                string.Equals(row.Name.Trim(), requested.Name.Trim(), StringComparison.OrdinalIgnoreCase) &&
                HasStoreProductId(row)).Take(2).ToArray();
            return rows.Length == 1
                ? requested with { Id = rows[0].Id, CurrentVersion = rows[0].CurrentVersion }
                : null;
        }

        // A successful installed inventory with ambiguous identity is not a
        // reason to guess using another provider or an interactive title.
        private static async Task<(WingetUpdate? Row, bool Ambiguous)> ResolveStoreProductAsync(WingetUpdate update)
        {
            if (!SafeStoreLookupTitle(update.Name)) return (null, true);
            var (output, exitCode, started) = await RunToolAsync("winget.exe",
                $"list --name \"{update.Name.Trim()}\" --exact --source msstore --accept-source-agreements --disable-interactivity",
                TimeSpan.FromSeconds(30));
            if (started && exitCode == 0)
            {
                var candidates = ParseWingetTable(output, requireExplicitSource: true, scopedSource: "msstore");
                if (HasAmbiguousStoreTitle(update.Name, candidates)) return (null, true);
                var resolved = ResolveInstalledStoreRow(update, output);
                if (resolved != null) return (resolved, false);
            }
            var storeCli = StoreCliAlias();
            if (storeCli == null) return (null, false);
            var native = await RunToolAsync(storeCli, "installed", TimeSpan.FromSeconds(30), closeInput: true);
            if (!native.Started || native.ExitCode != 0) return (null, false);
            if (HasAmbiguousStoreTitle(update.Name, ParseNativeStoreTable(native.Output, updates: false)))
                return (null, true);
            return (ResolveNativeInstalledStoreRow(update, native.Output), false);
        }

        internal static bool HasAmbiguousStoreTitle(string title, IEnumerable<WingetUpdate> rows) =>
            rows.Where(r => string.Equals(r.Name.Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase))
                .Take(2).Count() > 1;

        // Microsoft WinGet returnCodes.md: only pre-install selection failures.
        // Never retry on policy, security, generic errors, timeout, or accepted
        // work. A separately verified exact installed version must be unchanged.
        internal static bool CanUseStoreFallbackAfterWinGet(int exitCode, string? before, string? after) =>
            unchecked((uint)exitCode) is 0x8A150014 or 0x8A15002B &&
            Version.TryParse(before, out var previous) && Version.TryParse(after, out var current) &&
            previous == current;

        internal static WingetUpdate? ResolveNativeInstalledStoreRow(WingetUpdate requested, string output)
        {
            if (!SafeStoreLookupTitle(requested.Name)) return null;
            var rows = ParseNativeStoreTable(output, updates: false).Where(row => HasStoreProductId(row) &&
                string.Equals(row.Name.Trim(), requested.Name.Trim(), StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            return rows.Length == 1 ? requested with { Id = rows[0].Id, CurrentVersion = rows[0].CurrentVersion } : null;
        }

        internal static string? ReadExactStoreVersion(string output, string productId)
        {
            var matches = ParseWingetTable(output, requireExplicitSource: true, scopedSource: "msstore").Where(row => HasStoreProductId(row) && row.Source == "msstore" && string.Equals(row.Id, productId, StringComparison.OrdinalIgnoreCase))
                .Take(2).ToArray();
            return matches.Length == 1 && Version.TryParse(matches[0].CurrentVersion, out _) ? matches[0].CurrentVersion : null;
        }

        // Microsoft Windows Developer Blog, 2026-02-11: store update <product-id>.
        // The Preview CLI's apply switch is capability-checked on the local build.
        // Never use a bulk update, title guess, or install as a substitute.
        private static string? StoreCliAlias()
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!Path.IsPathFullyQualified(local)) return null;
            var path = Path.Combine(local, "Microsoft", "WindowsApps", "store.exe");
            try
            {
                return File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ? path : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        }

        internal static string? NativeStoreUpdateArguments(WingetUpdate update, string help) =>
            HasStoreProductId(update) &&
            Regex.IsMatch(help, @"(?<![\w-])--apply(?![\w-])", RegexOptions.CultureInvariant)
                ? $"update {update.Id} --apply" : null;

        private static async Task<string?> ReadStoreVersionAsync(string id, string? storeCli)
        {
            var (output, exitCode, started) = await RunToolAsync("winget.exe",
                $"list --id \"{id}\" --exact --source msstore --accept-source-agreements --disable-interactivity",
                TimeSpan.FromSeconds(30));
            var version = started && exitCode == 0 ? ReadExactStoreVersion(output, id) : null;
            if (version != null || storeCli == null) return version;
            var installed = await RunToolAsync(storeCli, "installed", TimeSpan.FromSeconds(30), closeInput: true);
            return installed.Started && installed.ExitCode == 0 ? ReadExactNativeStoreVersion(installed.Output, id) : null;
        }

        internal static string? ReadExactNativeStoreVersion(string output, string productId)
        {
            var matches = ParseNativeStoreTable(output, updates: false).Where(row => HasStoreProductId(row) &&
                string.Equals(row.Id, productId, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            return matches.Length == 1 && Version.TryParse(matches[0].CurrentVersion, out _) ? matches[0].CurrentVersion : null;
        }

        private static async Task<bool> VerifyStoreAfterAttemptAsync(WingetUpdate update, string? before,
            string? storeCli, int exitCode, CancellationToken ct)
        {
            for (int probe = 0; probe < 3; probe++)
            {
                if (probe > 0) await Task.Delay(TimeSpan.FromSeconds(2), ct);
                var after = await ReadStoreVersionAsync(update.Id, storeCli);
                if (StoreReadbackConfirmsUpdate(before, after, update.AvailableVersion)) return true;
                if (exitCode != 0) break;
            }
            return false;
        }

        // One core mutation lease for both the direct route and the interactive
        // fallback. Do not retry an uncertain accepted/timeout operation.
        internal static async Task<StoreUpdateOutcome> UpgradeStoreAsync(WingetUpdate update, CancellationToken ct,
            bool allowUiFallback = true, Action<string>? log = null)
        {
            if (update.ReviewOnly || !IsSafePackageId(update.Id, "msstore")) return StoreUpdateOutcome.Failed;
            using var lease = await GearWinCore.EnterAsync(CoreWork.SoftwareChange, ct: ct);
            var prior = ActiveScanToken.Value;
            ActiveScanToken.Value = ct;
            try
            {
                if (!HasStoreProductId(update))
                {
                    var resolved = await ResolveStoreProductAsync(update);
                    if (resolved.Ambiguous) return StoreUpdateOutcome.Unconfirmed;
                    if (resolved.Row != null) update = resolved.Row;
                }
                if (HasStoreProductId(update))
                {
                    var storeCli = StoreCliAlias();
                    var before = await ReadStoreVersionAsync(update.Id, storeCli);
                    if (StoreVersionAtLeast(before, update.AvailableVersion)) return StoreUpdateOutcome.AlreadyCurrent;
                    if (!Version.TryParse(before, out _)) return StoreUpdateOutcome.Unconfirmed; // no verified installed baseline
                    ct.ThrowIfCancellationRequested();

                    // The dedicated end-user Store CLI is the primary route on
                    // builds exposing the selected-product --apply capability.
                    if (storeCli != null)
                    {
                        var help = await RunToolAsync(storeCli, "update --help", TimeSpan.FromSeconds(15), closeInput: true);
                        var nativeArguments = help.Started && help.ExitCode == 0
                            ? NativeStoreUpdateArguments(update, help.Output) : null;
                        if (nativeArguments != null)
                        {
                            ct.ThrowIfCancellationRequested();
                            log?.Invoke("Microsoft Store: native selected-product update");
                            (string Output, int ExitCode, bool Started) native;
                            ActiveScanToken.Value = CancellationToken.None;
                            try { native = await RunToolAsync(storeCli, nativeArguments, TimeSpan.FromMinutes(5), closeInput: true); }
                            finally { ActiveScanToken.Value = ct; }
                            ct.ThrowIfCancellationRequested();
                            if (native.Started)
                            {
                                if (await VerifyStoreAfterAttemptAsync(update, before, storeCli, native.ExitCode, ct))
                                    return StoreUpdateOutcome.Updated;
                                // Preview exit codes do not prove that no
                                // deployment was queued. Never automatically
                                // submit a second mutation after this attempt.
                                log?.Invoke("Store CLI outcome not verified; rescan before retry.");
                                return StoreUpdateOutcome.Unconfirmed;
                            }
                        }
                    }

                    ct.ThrowIfCancellationRequested();
                    log?.Invoke("Microsoft Store: exact WinGet upgrade");
                    // Once the installer has started, allow it to finish rather than
                    // killing its process tree on a user cancellation request.
                    (string Output, int ExitCode, bool Started) attempt;
                    ActiveScanToken.Value = CancellationToken.None;
                    try { attempt = await RunToolAsync("winget.exe", StoreUpgradeArguments(update), TimeSpan.FromMinutes(5)); }
                    finally { ActiveScanToken.Value = ct; }
                    ct.ThrowIfCancellationRequested();
                    if (attempt.Started)
                    {
                        if (await VerifyStoreAfterAttemptAsync(update, before, storeCli, attempt.ExitCode, ct))
                            return StoreUpdateOutcome.Updated;
                        log?.Invoke("WinGet Store update not verified: " + (DescribeExitCode(attempt.ExitCode) ?? attempt.ExitCode.ToString()));
                        // Only a documented pre-install selection failure plus
                        // unchanged readback permits the already-consented UI path.
                        // Re-resolve the exact product from the title first.
                        if (!allowUiFallback || !SafeStoreLookupTitle(update.Name) ||
                            unchecked((uint)attempt.ExitCode) is not (0x8A150014 or 0x8A15002B))
                            return StoreUpdateOutcome.Unconfirmed;
                        var after = await ReadStoreVersionAsync(update.Id, storeCli);
                        if (!CanUseStoreFallbackAfterWinGet(attempt.ExitCode, before, after))
                            return StoreUpdateOutcome.Unconfirmed;
                        log?.Invoke("Microsoft Store: direct route found no applicable update; checking selected Store row.");
                    }
                }
                if (!allowUiFallback || !SafeStoreLookupTitle(update.Name))
                    return StoreUpdateOutcome.Unconfirmed;
                if (HasStoreProductId(update))
                {
                    var verified = await ResolveStoreProductAsync(update);
                    if (verified.Ambiguous || verified.Row == null ||
                        !string.Equals(verified.Row.Id, update.Id, StringComparison.OrdinalIgnoreCase))
                        return StoreUpdateOutcome.Unconfirmed;
                }
                return await StoreGuiUpdateService.UpdateAsync(update.Name, log, ct);
            }
            finally { ActiveScanToken.Value = prior; }
        }

        // ===== Microsoft Store CLI ("store updates") =====
        private static async Task<List<WingetUpdate>> ScanMsStoreAsync(Action incomplete)
        {
            var storeCli = StoreCliAlias();
            if (storeCli == null) { incomplete(); return new(); }
            // The scan command may offer a bulk apply prompt. Explicitly
            // decline; only the selected update workflow may mutate packages.
            var result = await RunToolAsync(storeCli, "updates", TimeSpan.FromSeconds(60), stdinResponse: "n");
            if (!result.Started || result.ExitCode != 0) { incomplete(); return new(); }
            return ParseNativeStoreTable(result.Output, updates: true);
        }

        internal static List<WingetUpdate> ParseNativeStoreTable(string raw, bool updates)
        {
            var list = new List<WingetUpdate>();
            var clean = Regex.Replace(raw, @"\x1B\[[0-9;]*[a-zA-Z]", "");
            int width = 0, nameIdx = -1, idIdx = -1, versionIdx = -1, availableIdx = -1;
            static string Header(string value) => Regex.Replace(value.Trim(), @"[\s_-]+", " ").ToLowerInvariant();
            foreach (var rawLine in clean.Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.Length == 0) continue;
                string[] columns;
                if (line.StartsWith('│') && line.EndsWith('│'))
                    columns = line.Split('│')[1..^1].Select(c => c.Trim()).ToArray();
                else if (Regex.IsMatch(line, @"\s{2,}"))
                    columns = Regex.Split(line, @"\s{2,}").Select(c => c.Trim()).ToArray();
                else continue;
                if (columns.Length < 2) continue;
                var lower = columns.Select(Header).ToArray();
                int name = Array.FindIndex(lower, h => h is "name" or "app" or "title" or "app name" or "application");
                int id = Array.FindIndex(lower, h => h is "id" or "product id" or "store id" or "productid");
                int current = Array.FindIndex(lower, h => h is "version" or "installed" or "current" or "installed version" or "current version");
                int available = Array.FindIndex(lower, h => h is "available" or "latest" or "available version" or "latest version" or "new version" or "update");
                // Do not infer fields from prose or an unrelated table.
                if (name >= 0 && (id >= 0 || current >= 0 || available >= 0))
                {
                    width = columns.Length;
                    nameIdx = name; idIdx = id; versionIdx = current; availableIdx = available;
                    continue;
                }
                if (nameIdx < 0 || columns.Length != width) continue;
                var title = columns[nameIdx];
                if (string.IsNullOrWhiteSpace(title) || title.Any(char.IsControl) ||
                    title.All(c => c is >= '─' and <= '╿')) continue;
                string productId = idIdx >= 0 ? columns[idIdx] : "";
                // Keep IDs only from an explicit identity column; names are
                // advisory when an older CLI omits it.
                if (!Regex.IsMatch(productId, @"\A[A-Za-z0-9]{12,14}\z", RegexOptions.CultureInvariant))
                    productId = title;
                var version = versionIdx >= 0 && columns[versionIdx].Length > 0 ? columns[versionIdx] : "?";
                var target = updates && availableIdx >= 0 && columns[availableIdx].Length > 0
                    ? columns[availableIdx] : updates ? "Update available" : "";
                list.Add(new WingetUpdate(title, productId, version, target, "msstore"));
            }
            return list;
        }

        // ===== 10 άλλοι πάροχοι πακέτων - καθένας best-effort, ίδια λογική ανίχνευσης/parsing με το
        // αντίστοιχο block μέσα στο $wingetScriptContent του ps1 (~11439-11585). =====

        internal static bool ProviderScanSucceeded(bool started, int code, Action incomplete, params int[] accepted)
        {
            if (!started) return false;
            if (accepted.Contains(code)) return true;
            incomplete();
            return false;
        }

        // A provider can return padded placeholders or corrupted version text.
        // Such rows are incomplete evidence, never verified available updates.
        private static bool HasProviderVersionEvidence(string? version)
        {
            if (string.IsNullOrWhiteSpace(version) || version.Any(char.IsControl)) return false;
            var value = version.Trim();
            return value != "?" &&
                !value.Equals("unknown", StringComparison.OrdinalIgnoreCase) &&
                !value.Equals("n/a", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsVerifiedProviderRow(WingetUpdate row) =>
            IsSafePackageId(row.Id, row.Source) &&
            HasProviderVersionEvidence(row.CurrentVersion) &&
            HasProviderVersionEvidence(row.AvailableVersion) &&
            !string.Equals(row.CurrentVersion.Trim(), row.AvailableVersion.Trim(), StringComparison.OrdinalIgnoreCase);

        private static async Task<List<WingetUpdate>> ScanPipAsync(Action incomplete)
        {
            var list = new List<WingetUpdate>();
            var (output, exitCode, started) = await RunToolAsync("python.exe",
                "-m pip --disable-pip-version-check --no-input --timeout 20 --retries 1 list --outdated --format=json");
            if (!ProviderScanSucceeded(started, exitCode, incomplete, 0)) return list;
            if (!output.TrimStart().StartsWith("[")) { incomplete(); return list; }
            using var document = JsonDocument.Parse(output);
            foreach (var el in document.RootElement.EnumerateArray())
            {
                var name = el.GetProperty("name").GetString() ?? "";
                list.Add(new WingetUpdate(name, name, el.GetProperty("version").GetString() ?? "", el.GetProperty("latest_version").GetString() ?? "", "pip"));
            }
            return list;
        }

        private static async Task<List<WingetUpdate>> ScanNpmAsync(Action incomplete)
        {
            var list = new List<WingetUpdate>();
            list.AddRange(await ParseNpmOutdatedAsync("/c npm outdated -g --json", "npm (global)", incomplete));
            return list;
        }

        private static async Task<List<WingetUpdate>> ParseNpmOutdatedAsync(string args, string source, Action incomplete)
        {
            var (output, exitCode, started) = await RunToolAsync("cmd.exe", args);
            return ProviderScanSucceeded(started, exitCode, incomplete, 0, 1) ? ProviderOutput.Node(output, source, incomplete) : new();
        }

        private static async Task<List<WingetUpdate>> ScanPnpmAsync(Action incomplete)
        {
            var list = new List<WingetUpdate>();
            list.AddRange(await ParsePnpmOutdatedAsync("/c pnpm outdated -g --format json", "pnpm (global)", incomplete));
            return list;
        }

        private static async Task<List<WingetUpdate>> ParsePnpmOutdatedAsync(string args, string source, Action incomplete)
        {
            var (output, exitCode, started) = await RunToolAsync("cmd.exe", args);
            return ProviderScanSucceeded(started, exitCode, incomplete, 0, 1) ? ProviderOutput.Node(output, source, incomplete) : new();
        }

        private static async Task<List<WingetUpdate>> ScanChocolateyAsync(Action incomplete)
        {
            var list = new List<WingetUpdate>();
            var (output, exitCode, started) = await RunToolAsync("choco.exe", "outdated -r");
            if (!ProviderScanSucceeded(started, exitCode, incomplete, 0, 2)) return list;
            foreach (var line in output.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var parts = line.Split('|');
                if (parts.Length >= 4) list.Add(new WingetUpdate(parts[0], parts[0], parts[1], parts[2], "chocolatey"));
            }
            return list;
        }

        private static async Task<List<WingetUpdate>> ScanScoopAsync(Action incomplete)
        {
            var (output, exitCode, started) = await RunToolAsync("cmd.exe", "/c scoop status");
            return ProviderScanSucceeded(started, exitCode, incomplete, 0) ? ProviderOutput.Scoop(output, incomplete) : new();
        }

        private static async Task<List<WingetUpdate>> ScanGemAsync(Action incomplete)
        {
            var list = new List<WingetUpdate>();
            var (output, exitCode, started) = await RunToolAsync("cmd.exe", "/c gem outdated");
            if (!ProviderScanSucceeded(started, exitCode, incomplete, 0)) return list;
            foreach (var line in output.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
            {
                var m = Regex.Match(line, @"^(\S+)\s+\(([\d\.]+)\s+<\s+([\d\.]+)\)");
                if (m.Success) list.Add(new WingetUpdate(m.Groups[1].Value, m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, "gem"));
            }
            return list;
        }

        // Public lookup is allowed only for a locally recorded public origin.
        // Never send unknown/private package identities to public registries.
        private const int ToolLookupLimit = 8;
        private const string NuGetPublicSource = "https://api.nuget.org/v3/index.json";
        private const string CargoPublicIndex = "https://github.com/rust-lang/crates.io-index";

        internal static bool IsStableToolVersion(string value, out Version? version)
        {
            version = null;
            return Regex.IsMatch(value, @"\A(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*))?\z") &&
                Version.TryParse(value, out version);
        }

        internal static string? ExactToolSearchVersion(string output, string id, string source)
        {
            var versions = new List<string>();
            foreach (var line in output.Split('\n'))
            {
                var m = source == "cargo"
                    ? Regex.Match(line, @"^\s*([A-Za-z0-9_-]+)\s*=\s*""([^""]+)""(?:\s|$)")
                    : Regex.Match(line, @"^\s*([A-Za-z0-9._-]+)\s+(\S+)(?:\s|$)");
                if (m.Success && string.Equals(m.Groups[1].Value, id,
                    source == "cargo" ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) &&
                    IsStableToolVersion(m.Groups[2].Value, out _))
                    versions.Add(m.Groups[2].Value);
            }
            return versions.Count == 1 ? versions[0] : null;
        }

        private static string? ReadToolMetadata(string path)
        {
            try
            {
                if (!MaintenancePaths.IsOrdinaryLocalPath(path)) return null;
                using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (input.Length > 1024 * 1024) return null;
                using var reader = new StreamReader(input);
                var buffer = new char[1024 * 1024 + 1];
                int count = reader.ReadBlock(buffer, 0, buffer.Length);
                return count < buffer.Length ? new string(buffer, 0, count) : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
        }

        internal static bool CargoHasPublicOrigin(string? metadata, string id, string version)
        {
            if (metadata == null) return false;
            try
            {
                using var doc = JsonDocument.Parse(metadata);
                return doc.RootElement.TryGetProperty("installs", out var installs) &&
                    installs.ValueKind == JsonValueKind.Object &&
                    installs.TryGetProperty($"{id} {version} (registry+{CargoPublicIndex})", out _);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return false; }
        }

        internal static bool DotnetHasPublicOrigin(string? metadata)
        {
            if (metadata == null) return false;
            try
            {
                using var doc = JsonDocument.Parse(metadata);
                return doc.RootElement.TryGetProperty("source", out var source) &&
                    source.ValueKind == JsonValueKind.String &&
                    string.Equals(source.GetString(), NuGetPublicSource, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return false; }
        }

        private static string? CargoMetadata()
        {
            var home = Environment.GetEnvironmentVariable("CARGO_HOME");
            if (string.IsNullOrEmpty(home)) home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cargo");
            return ReadToolMetadata(Path.Combine(home, ".crates2.json"));
        }

        private static bool DotnetPublicOrigin(string id, string version)
        {
            if (!Regex.IsMatch(id, @"\A[A-Za-z0-9][A-Za-z0-9._-]*\z") || !IsStableToolVersion(version, out _)) return false;
            id = id.ToLowerInvariant();
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet", "tools", ".store");
            return DotnetHasPublicOrigin(ReadToolMetadata(Path.Combine(root, id, version, id, version, ".nupkg.metadata")));
        }

        private static async Task<List<WingetUpdate>> ScanCargoAsync(Action incomplete)
        {
            var list = new List<WingetUpdate>();
            var (output, exitCode, started) = await RunToolAsync("cargo.exe", "install --list");
            if (!ProviderScanSucceeded(started, exitCode, incomplete, 0)) return list;
            var metadata = CargoMetadata();
            int lookedUp = 0;
            foreach (var line in output.Split('\n'))
            {
                ActiveScanToken.Value.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(line) || char.IsWhiteSpace(line[0])) continue;
                var m = Regex.Match(line.Trim(), @"\A([A-Za-z0-9_-]+)\s+v([^\s:]+):\z");
                if (!m.Success) { incomplete(); continue; }
                var id = m.Groups[1].Value; var installed = m.Groups[2].Value;
                if (!IsSafePackageId(id, "cargo") || !IsStableToolVersion(installed, out var current) ||
                    !CargoHasPublicOrigin(metadata, id, installed) || lookedUp >= ToolLookupLimit)
                { incomplete(); continue; }
                lookedUp++;
                var result = await RunToolAsync("cargo.exe", $"search --registry crates-io --limit 10 \"{id}\"", TimeSpan.FromSeconds(5), closeInput: true);
                var available = result.Started && result.ExitCode == 0 ? ExactToolSearchVersion(result.Output, id, "cargo") : null;
                if (available == null || !IsStableToolVersion(available, out var target)) { incomplete(); continue; }
                if (target > current) list.Add(new WingetUpdate(id, id, installed, available, "cargo"));
            }
            return list;
        }

        private static async Task<List<WingetUpdate>> ScanDotnetToolsAsync(Action incomplete)
        {
            var list = new List<WingetUpdate>();
            var (output, exitCode, started) = await RunToolAsync("dotnet.exe", "tool list --global");
            if (!ProviderScanSucceeded(started, exitCode, incomplete, 0)) return list;
            int lookedUp = 0;
            bool header = false;
            foreach (var rawLine in output.Split('\n'))
            {
                ActiveScanToken.Value.ThrowIfCancellationRequested();
                var line = rawLine.Trim();
                if (Regex.IsMatch(line, @"^Package\s+Id\s+Version", RegexOptions.IgnoreCase)) { header = true; continue; }
                if (!header || string.IsNullOrWhiteSpace(line) || line.StartsWith("-")) continue;
                var parts = Regex.Split(line, @"\s+");
                if (parts.Length < 3 || !IsStableToolVersion(parts[1], out var current) ||
                    !DotnetPublicOrigin(parts[0], parts[1]) || lookedUp >= ToolLookupLimit)
                { incomplete(); continue; }
                lookedUp++;
                var result = await RunToolAsync("dotnet.exe", $"tool search \"{parts[0]}\" --take 10", TimeSpan.FromSeconds(5), closeInput: true);
                var available = result.Started && result.ExitCode == 0 ? ExactToolSearchVersion(result.Output, parts[0], "dotnet") : null;
                if (available == null || !IsStableToolVersion(available, out var target)) { incomplete(); continue; }
                if (target > current) list.Add(new WingetUpdate(parts[0], parts[0], parts[1], available, "dotnet"));
            }
            if (!header) incomplete();
            return list;
        }

        // PSGallery version lookup (Find-Module) είναι εγγενώς PowerShell tooling - όπως και το
        // GetUpgradeCommandForSource ήδη περνάει από powershell.exe για το ίδιο provider, η σάρωση
        // κάνει το ίδιο αντί να ξαναϋλοποιήσει τη λογική σύγκρισης εκδόσεων του PSGallery σε C#.
        private static string WindowsPowerShellPath =>
            Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

        internal static string EncodedPowerShellArguments(string script) =>
            "-NoLogo -NoProfile -NonInteractive -EncodedCommand " +
            Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));

        // Restrict this provider to existing, stable, current-user PowerShellGet
        // registrations from the official gallery. Never bootstrap providers or
        // change repository trust / execution policy.
        private const string PsGalleryGuard = """
            $ErrorActionPreference = 'Stop'
            $ProgressPreference = 'SilentlyContinue'
            [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
            $repos = @(Get-PSRepository -ErrorAction Stop)
            $repo = @($repos | Where-Object { $_.Name -eq 'PSGallery' -and $_.SourceLocation.TrimEnd('/') -eq 'https://www.powershellgallery.com/api/v2' })
            if ($repo.Count -ne 1) { throw 'Official PSGallery is not configured.' }
            $root = [IO.Path]::GetFullPath((Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'WindowsPowerShell\Modules')).TrimEnd('\') + '\'
            if ($root -notmatch '^[A-Za-z]:\\' -or ([IO.DriveInfo]::new([IO.Path]::GetPathRoot($root))).DriveType -ne 'Fixed') { throw 'Local module root required.' }
            function IsEligible($m) {
                if ($m.Repository -ne 'PSGallery' -or $m.Name -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]*$' -or -not $m.InstalledLocation -or $m.InstalledLocation -notmatch '^[A-Za-z]:\\') { return $false }
                $location = [IO.Path]::GetFullPath($m.InstalledLocation)
                if (-not $location.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { return $false }
                for ($d = Get-Item -LiteralPath $location -ErrorAction Stop; $null -ne $d; $d = $d.Parent) {
                    if ($d.Attributes -band [IO.FileAttributes]::ReparsePoint) { return $false }
                }
                $parsed = $null
                return [version]::TryParse([string]$m.Version, [ref]$parsed)
            }
            """;

        internal static bool TryModuleTarget(string? value, out Version? version) => Version.TryParse(value, out version);

        internal static string BuildPsModuleUpdateScript(string id, string selectedVersion)
        {
            if (!IsSafePackageId(id, "psmodule")) throw new ArgumentException("Unsafe module identifier.", nameof(id));
            if (!TryModuleTarget(selectedVersion, out var target)) throw new ArgumentException("Invalid module target version.", nameof(selectedVersion));
            return PsGalleryGuard + "\n$name = '" + id + "'\n$target = [version]'" + target!.ToString() + "'\n" + """
                if ($repos.Count -ne 1 -or $repo[0].InstallationPolicy -ne 'Trusted') { throw 'Review repository configuration in PowerShell first.' }
                $installed = @(Get-InstalledModule -Name $name -AllVersions -ErrorAction Stop)
                if ($installed.Count -eq 0 -or @($installed | Where-Object { $_.Name -ne $name -or -not (IsEligible $_) }).Count -ne 0) { throw 'Module scope or identity is not eligible.' }
                $before = ($installed | Sort-Object { [version]$_.Version } -Descending | Select-Object -First 1).Version
                if ($target -gt [version]$before) {
                    $found = @(Find-Module -Name $name -Repository PSGallery -RequiredVersion ($target.ToString()) -ErrorAction Stop)
                    if ($found.Count -ne 1 -or $found[0].Name -ne $name -or [version]$found[0].Version -ne $target) { throw 'Exact selected gallery version unavailable.' }
                    if (-not (Get-Command Update-Module -ErrorAction Stop).Parameters.ContainsKey('Scope')) { throw 'CurrentUser update scope is unavailable.' }
                    Update-Module -Name $name -RequiredVersion ($target.ToString()) -Scope CurrentUser -ErrorAction Stop
                }
                $after = @(Get-InstalledModule -Name $name -AllVersions -ErrorAction Stop | Where-Object { $_.Name -eq $name -and (IsEligible $_) -and [version]$_.Version -ge $target })
                if ($after.Count -eq 0) { throw 'Installed version not verified.' }
                [Console]::WriteLine('GEARWIN_MODULE_VERIFIED')
                """;
        }

        private static async Task<(bool Ok, string? Reason)> UpgradePsModuleWithinLeaseAsync(string id, string selectedVersion)
        {
            if (!UserPackageProviders.AllowedNow(userAction: true)) return (false, LanguageService.T("Tool_NotApproved"));
            var (output, exitCode, started) = await RunToolAsync(WindowsPowerShellPath,
                EncodedPowerShellArguments(BuildPsModuleUpdateScript(id, selectedVersion)), TimeSpan.FromMinutes(5), closeInput: true);
            return started && exitCode == 0 && output.Split('\n').Any(line => line.Trim() == "GEARWIN_MODULE_VERIFIED")
                ? (true, null) : (false, "PowerShell module update not verified; check scope, repository trust and installed version.");
        }

        private static async Task<List<WingetUpdate>> ScanPsModuleAsync(Action incomplete)
        {
            if (!UserPackageProviders.AllowedNow(userAction: false)) { incomplete(); return new(); }
            string script = PsGalleryGuard + "\n" + """
                $out = @()
                foreach ($mod in @(Get-InstalledModule -ErrorAction Stop)) {
                    if (-not (IsEligible $mod)) { [Console]::Error.WriteLine('Unsupported module scope'); throw 'Module inventory incomplete.' }
                    $found = @(Find-Module -Name $mod.Name -Repository PSGallery -ErrorAction Stop)
                    if ($found.Count -eq 1 -and $found[0].Name -eq $mod.Name -and [version]$found[0].Version -gt [version]$mod.Version) {
                        $out += [PSCustomObject]@{ Name = $mod.Name; Version = [string]$mod.Version; Available = [string]$found[0].Version }
                    }
                }
                ConvertTo-Json -InputObject @($out) -Compress
                """;
            var (output, exitCode, started) = await RunToolAsync(WindowsPowerShellPath,
                EncodedPowerShellArguments(script), TimeSpan.FromSeconds(45), closeInput: true);
            if (!ProviderScanSucceeded(started, exitCode, incomplete, 0)) return new();
            return ParsePsModuleUpdates(output, incomplete);
        }

        internal static List<WingetUpdate> ParsePsModuleUpdates(string output, Action? incomplete = null)
        {
            var list = new List<WingetUpdate>();
            try
            {
                using var document = JsonDocument.Parse(output);
                if (document.RootElement.ValueKind != JsonValueKind.Array) { incomplete?.Invoke(); return list; }
                foreach (var el in document.RootElement.EnumerateArray())
                {
                    if (el.ValueKind != JsonValueKind.Object ||
                        !el.TryGetProperty("Name", out var n) || n.ValueKind != JsonValueKind.String ||
                        !el.TryGetProperty("Version", out var v) || v.ValueKind != JsonValueKind.String ||
                        !el.TryGetProperty("Available", out var a) || a.ValueKind != JsonValueKind.String) { incomplete?.Invoke(); continue; }
                    var name = n.GetString()!;
                    if (!IsSafePackageId(name, "psmodule") ||
                        !Version.TryParse(v.GetString(), out var current) ||
                        !Version.TryParse(a.GetString(), out var available) || available <= current) { incomplete?.Invoke(); continue; }
                    list.Add(new WingetUpdate(name, name, current.ToString(), available.ToString(), "psmodule"));
                }
            }
            catch (JsonException) { incomplete?.Invoke(); }
            return list;
        }

        private static async Task<List<WingetUpdate>> ScanComposerAsync(Action incomplete)
        {
            var (output, exitCode, started) = await RunToolAsync("cmd.exe", "/c composer global outdated --format=json --no-interaction");
            return ProviderScanSucceeded(started, exitCode, incomplete, 0, 1) ? ProviderOutput.Composer(output, incomplete) : new();
        }

        // ===== Κοινές βοηθητικές μέθοδοι =====

        // Caller holds the UpdateScan lease. A single inventory replaces per-package CLI calls.
        internal static Task<(string Output, int ExitCode, bool Started)> ListInstalledWithinLeaseAsync() =>
            RunToolAsync("winget.exe", "list --accept-source-agreements --disable-interactivity", TimeSpan.FromSeconds(60));

        // Recommendation readback shares the exact same bounded provider runner
        // as the updater and migration, but retains its own presence semantics.
        // Caller owns the UpdateScan lease; no recursive admission.
        internal static string? RecommendationProbeArguments(string id) =>
            id != null && Regex.IsMatch(id, @"\A[A-Za-z0-9._+-]{1,120}\z", RegexOptions.CultureInvariant)
                ? $"list --id {id} --exact --accept-source-agreements --disable-interactivity" : null;

        internal static Task<(string Output, int ExitCode, bool Started)> ProbeRecommendationWithinLeaseAsync(string id)
        {
            var args = RecommendationProbeArguments(id);
            return args == null
                ? Task.FromResult(("", -1, false))
                : RunToolAsync("winget.exe", args, TimeSpan.FromSeconds(30), closeInput: true);
        }

        // Explicit local migration verification: one inventory query instead
        // of a process per candidate. Do not silently accept new agreements.
        internal static async Task<IReadOnlyList<GearWin.Migration.InstalledWindowsPackage>?> ReadMigrationInstalledAsync(System.Threading.CancellationToken ct)
        {
            return await GearWinCore.RunAsync(CoreWork.UpdateScan, async () =>
            {
                var prior = ActiveScanToken.Value;
                ActiveScanToken.Value = ct;
                try
                {
                    var (output, exitCode, started) = await RunToolAsync("winget.exe",
                        "list --disable-interactivity", TimeSpan.FromSeconds(60), closeInput: true);
                    if (!started || exitCode != 0) return null;
                    return (IReadOnlyList<GearWin.Migration.InstalledWindowsPackage>)ParseWingetTable(output, requireExplicitSource: true)
                        .Where(row => row.Source is "winget" or "msstore")
                        .Select(row => new GearWin.Migration.InstalledWindowsPackage(row.Id, row.Source, row.CurrentVersion)).ToArray();
                }
                finally { ActiveScanToken.Value = prior; }
            }, ct: ct);
        }

        internal enum MigrationInstallOutcome { Rejected, AlreadyInstalled, Installed, NotConfirmed, RestartRequired, NotStarted }
        internal enum MigrationPresence { Absent, Present, Unknown }

        internal static bool IsMigrationInstallCandidate(GearWin.Migration.ApplicationPlan entry) =>
            entry.Status == GearWin.Migration.PlanStatus.CommandPreview &&
            entry.Candidate is { Manager: GearWin.Migration.PackageManager.Winget } candidate &&
            (candidate.Source is null or "winget") &&
            candidate.PackageId is { Length: > 0 and <= 200 } id &&
            Regex.IsMatch(id, @"\A[A-Za-z0-9][A-Za-z0-9._+-]*\z", RegexOptions.CultureInvariant) &&
            entry.Source?.Kind != GearWin.Migration.InventorySource.WindowsSelectedExecutable;

        internal static MigrationPresence InterpretMigrationPresence(string id, string output, int exitCode, bool started)
        {
            if (!started) return MigrationPresence.Unknown;
            if (unchecked((uint)exitCode) == 0x8a150014u && string.IsNullOrWhiteSpace(output))
                return MigrationPresence.Absent;
            if (unchecked((uint)exitCode) == 0x8a150014u)
                return ParseWingetTable(output, requireExplicitSource: true, scopedSource: "winget").Count == 0
                    ? MigrationPresence.Absent : MigrationPresence.Unknown;
            if (exitCode != 0) return MigrationPresence.Unknown;
            var rows = ParseWingetTable(output, requireExplicitSource: true, scopedSource: "winget");
            return rows.Count == 1 && string.Equals(rows[0].Id, id, StringComparison.OrdinalIgnoreCase)
                ? MigrationPresence.Present : MigrationPresence.Unknown;
        }

        internal static string MigrationInstallArguments(string id)
        {
            if (id.Length > 200 || !Regex.IsMatch(id, @"\A[A-Za-z0-9][A-Za-z0-9._+-]*\z", RegexOptions.CultureInvariant))
                throw new ArgumentException("Invalid package identity.", nameof(id));
            // No imported commands, manifests, override arguments, force, silent
            // agreement acceptance, or existing-version upgrade.
            return $"install --id \"{id}\" --exact --source winget --no-upgrade --disable-interactivity";
        }

        internal static async Task<(MigrationInstallOutcome Outcome, int? ExitCode)> InstallMigrationPackageAsync(
            GearWin.Migration.ApplicationPlan entry, CancellationToken stop)
        {
            if (!IsMigrationInstallCandidate(entry)) return (MigrationInstallOutcome.Rejected, null);
            using var lease = await GearWinCore.EnterAsync(CoreWork.SoftwareChange, ct: stop).ConfigureAwait(false);
            var prior = ActiveScanToken.Value;
            try
            {
                string id = entry.Candidate!.PackageId;
                ActiveScanToken.Value = stop;
                var args = $"list --id \"{id}\" --exact --source winget --disable-interactivity";
                var before = await RunToolAsync("winget.exe", args, TimeSpan.FromSeconds(60), closeInput: true).ConfigureAwait(false);
                var state = InterpretMigrationPresence(id, before.Output, before.ExitCode, before.Started);
                if (state == MigrationPresence.Present) return (MigrationInstallOutcome.AlreadyInstalled, before.ExitCode);
                if (state != MigrationPresence.Absent) return (MigrationInstallOutcome.NotConfirmed, before.ExitCode);
                stop.ThrowIfCancellationRequested();
                // Stop applies between transactions, never to an active installer
                // due to tab navigation or the user's stop-after-current request.
                ActiveScanToken.Value = CancellationToken.None;
                var attempt = await RunToolAsync("winget.exe", MigrationInstallArguments(id),
                    TimeSpan.FromMinutes(20), closeInput: true).ConfigureAwait(false);
                if (!attempt.Started) return (MigrationInstallOutcome.NotStarted, null);
                if (attempt.ExitCode is 3010 or 1641) return (MigrationInstallOutcome.RestartRequired, attempt.ExitCode);
                var after = await RunToolAsync("winget.exe", args, TimeSpan.FromSeconds(60), closeInput: true).ConfigureAwait(false);
                return (attempt.ExitCode == 0 && InterpretMigrationPresence(id, after.Output, after.ExitCode, after.Started) == MigrationPresence.Present
                    ? MigrationInstallOutcome.Installed : MigrationInstallOutcome.NotConfirmed, attempt.ExitCode);
            }
            finally { ActiveScanToken.Value = prior; }
        }

        private static Task<(string Output, int ExitCode, bool Started)> RunToolAsync(string fileName, string arguments) =>
            RunToolAsync(fileName, arguments, TimeSpan.FromSeconds(30));

        // started=false σημαίνει "το εργαλείο δεν βρέθηκε στο σύστημα" (Win32Exception ERROR_FILE_NOT_FOUND) -
        // ακριβώς η ίδια σημασιολογία με το "Get-Command X -ErrorAction SilentlyContinue" του ps1 original,
        // ώστε ο έλεγχος ύπαρξης κάθε προαιρετικού package manager να μη χρειάζεται ξεχωριστό βήμα.
        private static async Task<(string Output, int ExitCode, bool Started)> RunToolAsync(string fileName, string arguments, TimeSpan timeout,
            bool closeInput = false, string? stdinResponse = null, bool userAction = false)
        {
            ActiveScanToken.Value.ThrowIfCancellationRequested();
            // WinGet and the Store CLI are Windows' own aliases. Every other package manager is
            // resolved to one file first, and that file is shown before it runs elevated.
            if (!IsWindowsPackageTool(fileName))
            {
                var pinned = ElevatedToolGate.Pin(fileName, arguments, name =>
                    ElevatedToolGate.FindOnPath(name, Environment.GetEnvironmentVariable("PATH"), ProviderOutput.ToolExists));
                if (pinned == null) return ("", -1, false);
                if (!ElevatedToolGate.Current.Allows(pinned.Value.Tool, userAction)) return ("", NotApprovedExit, true);
                (fileName, arguments) = (pinned.Value.FileName, pinned.Value.Arguments);
            }
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = closeInput || stdinResponse != null,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
            };

            Process? process;
            try { process = Process.Start(psi); }
            catch (Win32Exception)
            {
                // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "όταν ξεκινούν τα windows δεν γίνεται έλεγχος ενημερώσεων,
                // ούτε balloon tip") - το winget.exe είναι ένα App Execution Alias (reparse-point stub
                // στο %LOCALAPPDATA%\Microsoft\WindowsApps) - η καταχώρηση αυτού του φακέλου στο PATH
                // της διεργασίας μπορεί να μην έχει προλάβει να διαδοθεί ΤΟΣΟ νωρίς μετά την είσοδο,
                // ειδικά όταν η εφαρμογή ξεκινά μέσω Task Scheduler LogonTrigger (--tray αυτόματη
                // εκκίνηση) αντί μέσω explorer.exe - το bare "winget.exe" απέτυχε σιωπηλά (Win32Exception,
                // "δεν βρέθηκε"), το UpdateNotificationService.StartupCheckAsync() το διάβαζε ως "0
                // ενημερώσεις" (αφού wingetStarted=false -> ScanAsync επιστρέφει άδεια λίστα, βλ. εκεί) -
                // καμία ειδοποίηση, καμία ένδειξη σφάλματος πουθενά. Fallback ΜΟΝΟ για το winget.exe,
                // στην απόλυτη διαδρομή του alias stub (σταθερή θέση, ανεξάρτητη από το PATH).
                process = null;
                if (string.Equals(fileName, "winget.exe", StringComparison.OrdinalIgnoreCase))
                {
                    var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "winget.exe");
                    if (File.Exists(fallback))
                    {
                        psi.FileName = fallback;
                        try { process = Process.Start(psi); } catch (Win32Exception) { /* παραμένει null */ }
                    }
                }
                if (process == null) return ("", -1, false);
            }

            if (process == null) return ("", -1, false);
            using (process)
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ActiveScanToken.Value))
            {
                cts.CancelAfter(timeout);
                var stdoutTask = BoundedProcessOutput.ReadAsync(process.StandardOutput, BoundedProcessOutput.InventoryChars, cts.Token);
                var stderrTask = BoundedProcessOutput.ReadAsync(process.StandardError, BoundedProcessOutput.ErrorChars, cts.Token);
                var pipes = Task.WhenAll(stdoutTask, stderrTask);
                try
                {
                    if (psi.RedirectStandardInput)
                    {
                        try
                        {
                            if (stdinResponse != null)
                                await process.StandardInput.WriteLineAsync(stdinResponse.AsMemory(), cts.Token);
                            process.StandardInput.Close();
                        }
                        catch (IOException) { }
                    }
                    await process.WaitForExitAsync(cts.Token);
                    var output = await pipes.WaitAsync(cts.Token);
                    if (output[0].Exceeded || output[1].Exceeded)
                    {
                        // Never treat a partial table as a complete inventory or
                        // report a verified installation from truncated output.
                        System.Diagnostics.Trace.TraceWarning("Package provider output exceeded its limit; outcome not confirmed.");
                        return ("", -1, true);
                    }
                    return (output[0].Text, process.ExitCode, true);
                }
                catch (OperationCanceledException)
                {
                    try { process.Kill(true); } catch { }
                    ActiveScanToken.Value.ThrowIfCancellationRequested();
                    return ("", -1, true);
                }
                catch (IOException)
                {
                    System.Diagnostics.Trace.TraceWarning("Package provider pipe could not be read; outcome not confirmed.");
                    return ("", -1, true);
                }
                finally
                {
                    // Observe a pipe failure even when timeout/cancellation
                    // ended the process wait first.
                    _ = pipes.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);
                }
            }
        }

        internal static bool IsWindowsPackageTool(string fileName) =>
            string.Equals(fileName, "winget.exe", StringComparison.OrdinalIgnoreCase) ||
            (Path.IsPathFullyQualified(fileName) &&
                (string.Equals(Path.GetFileName(fileName), "store.exe", StringComparison.OrdinalIgnoreCase) ||
                 fileName.StartsWith(Environment.SystemDirectory + @"\", StringComparison.OrdinalIgnoreCase)));

        // internal (όχι private) - ίδιο μοτίβο InternalsVisibleTo με το ThemedMessageBox.TxtMessage
        // (βλ. OptimizerWpf.csproj), ώστε το OptimizerWpf.Tests να μπορεί να το δοκιμάσει απευθείας
        // χωρίς πραγματική κλήση winget.exe (βλ. WingetServiceTests.cs).
        internal static IReadOnlyList<WingetUpdate> ParseWingetTable(string rawText, bool requireExplicitSource = false, string? scopedSource = null) =>
            GearWin.Migration.PackageVerifier.ParseWindowsPackageTable(rawText, requireExplicitSource, scopedSource)
                .Select(row => new WingetUpdate(row.Name, row.Id, row.CurrentVersion, row.AvailableVersion, row.Source)).ToArray();
    }
}
