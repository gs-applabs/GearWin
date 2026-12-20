using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    public enum SdioAction { Download, Integrate, Review }

    // 6.9.1 - "Λήψη" και "Ενσωμάτωση" μέσω του SDI (Snappy Driver Installer Origin) που εγκαθίσταται από το winget. ΜΟΝΟ με ρητή ενέργεια του χρήστη.
    // Χρησιμοποιεί τις εντολές script του SDI (init, checkupdates, get ..., select ..., enableinstall on, install) όπως στο επίσημο example-script
    // (SDIO Reference Manual). Λήψη = ευρετήρια + επιλεγμένα driver packs· Ενσωμάτωση = επιλογή
    // "missing better" και εγκατάσταση (το SDI κατεβάζει μόνο τα packs που χρειάζονται), ΠΑΝΤΑ μετά από επιβεβαίωση και σημείο επαναφοράς.
    // ΜΗ ΕΠΑΛΗΘΕΥΜΕΝΟ σε πραγματικό υπολογιστή: το σύνολο εντολών προέρχεται από την τεκμηρίωση, δεν εκτελέστηκε εδώ.
    public static class SdioService
    {
        private static readonly object DiscoveryGate = new();
        private static Task<string?>? _discovery;

        // PATH can contain slow removable or remote directories. Share only
        // in-flight discovery; an explicit subsequent request observes changes.
        internal static Task<string?> FindSdioAsync()
        {
            lock (DiscoveryGate)
            {
                if (_discovery is { IsCompleted: false }) return _discovery;
                return _discovery = Task.Run(FindSdio);
            }
        }

        public static string? FindSdio()
        {
            var links = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links", "sdio.exe");
            if (File.Exists(links)) return links;
            return ElevatedToolGate.FindOnPath("sdio.exe", Environment.GetEnvironmentVariable("PATH"), File.Exists);
        }

        // Καθαρή συνάρτηση (δοκιμάζεται χωρίς SDIO).
        public static string BuildScript(SdioAction action)
        {
            if (!Enum.IsDefined(action)) throw new ArgumentOutOfRangeException(nameof(action));
            // SDIO's onerror is a conditional on the PREVIOUS command.
            // Script mode ignores ordinary CLI settings; bind the documented
            // positional arguments inside the script, before initialization.
            var lines = new List<string>();
            void Step(string command)
            {
                lines.Add(command);
                lines.Add("onerror goto :end");
            }
            Step("enableinstall off");
            Step("logdir %1");
            Step("drpdir %2");
            Step("indexdir %3");
            Step("extractdir %4");
            Step("verbose 384");
            Step("logging on");
            Step("init");
            Step("checkupdates");
            if (action != SdioAction.Review)
            {
                Step("get indexes");
                Step("init");
                Step("checkupdates");
            }
            Step("select missing better");
            Step("writedevicelist %5");
            if (action == SdioAction.Download)
                Step("get driverpacks selected");
            else if (action == SdioAction.Integrate)
            {
                Step("enableinstall on");
                Step("install");
            }
            lines.AddRange(new[] { ":end", "enableinstall off", "end" });
            return string.Join("\r\n", lines) + "\r\n";
        }

        public static async Task<(bool Started, int ExitCode, string LogDir)> RunAsync(SdioAction action, CancellationToken ct = default)
        {
            var result = await RunDetailedAsync(action, ct);
            return (result.Started, result.ExitCode, result.LogDir);
        }

        internal sealed record RunResult(bool Started, int ExitCode, string LogDir, SdioReadback? Readback = null);

        internal static async Task<RunResult> RunDetailedAsync(SdioAction action, CancellationToken ct = default)
        {
            if (!Enum.IsDefined(action)) throw new ArgumentOutOfRangeException(nameof(action));
            using var lease = await GearWinCore.EnterAsync(action == SdioAction.Review ? CoreWork.UpdateScan : CoreWork.SoftwareChange, ct: ct);
            ct.ThrowIfCancellationRequested();
            var exe = await FindSdioAsync();
            var logDir = Path.Combine(SecureStorage.RootDir, "SdioReports", Guid.NewGuid().ToString("N"));
            if (exe == null) return new(false, -1, logDir);
            if (!ElevatedToolGate.Current.Allows(exe, userAction: true)) return new(false, WingetService.NotApprovedExit, logDir);
            SecureStorage.SecureDirectory(Path.Combine(SecureStorage.RootDir, "SdioReports"));
            SecureStorage.SecureDirectory(logDir);
            // το script τρέχει από εξυψωμένο SDIO: μένει σε φάκελο εγγράψιμο μόνο από διαχειριστή (SecureStorage)
            SecureStorage.SecureDirectory(Path.Combine(SecureStorage.RootDir, "Sdio"));
            var workspace = Path.Combine(SecureStorage.RootDir, "Sdio");
            var packs = Path.Combine(workspace, "drivers");
            var indexes = Path.Combine(workspace, "indexes");
            var extract = Path.Combine(logDir, "extract");
            foreach (var dir in new[] { packs, indexes, extract }) SecureStorage.SecureDirectory(dir);
            var scriptPath = Path.Combine(workspace, Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(scriptPath, BuildScript(action));
            var psi = BuildStartInfo(exe, scriptPath, workspace, logDir, packs, indexes, extract);
            try
            {
                ct.ThrowIfCancellationRequested();
                if (!ElevatedToolGate.Current.Allows(exe, userAction: true)) return new(false, WingetService.NotApprovedExit, logDir);
                // Both snapshots stay within the same coordinator lease as the tool.
                // WMI readback is independent of SDIO's process exit status.
                var before = action == SdioAction.Integrate ? await TryInventoryAsync() : null;
                ct.ThrowIfCancellationRequested();
                if (!ElevatedToolGate.Current.Allows(exe, userAction: true)) return new(false, WingetService.NotApprovedExit, logDir);
                using var p = Process.Start(psi);
                if (p == null) return new(false, -1, logDir);
                if (action == SdioAction.Integrate) await p.WaitForExitAsync();
                else
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    cts.CancelAfter(TimeSpan.FromMinutes(action == SdioAction.Download ? 90 : 10));
                    try { await p.WaitForExitAsync(cts.Token); }
                    catch (OperationCanceledException)
                    {
                        try { if (!p.HasExited) p.Kill(true); } catch (InvalidOperationException) { }
                        await p.WaitForExitAsync();
                        return new(true, -2, logDir);
                    }
                }
                var exit = p.ExitCode;
                SdioReadback? evidence = null;
                if (action == SdioAction.Integrate)
                {
                    var after = await TryInventoryAsync();
                    evidence = SdioReadback.Compare(before, after);
                    // Independent evidence, never a claim that SDIO caused a change.
                    try
                    {
                        File.WriteAllText(Path.Combine(logDir, "gearwin-driver-readback.json"),
                            System.Text.Json.JsonSerializer.Serialize(evidence));
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                return new(true, exit, logDir, evidence);
            }
            finally { try { File.Delete(scriptPath); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        internal static ProcessStartInfo BuildStartInfo(string exe, string script, string workspace,
            string logs, string packs, string indexes, string extract)
        {
            var psi = new ProcessStartInfo(exe)
            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = workspace };
            foreach (var arg in new[] { "-script:" + script, logs, packs, indexes, extract, Path.Combine(logs, "devices.txt") })
                psi.ArgumentList.Add(arg);
            return psi;
        }

        private static async Task<IReadOnlyList<PnpDeviceInfo>?> TryInventoryAsync()
        {
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                var rows = await DriverService.GetSystemDevicesAsync(deadline.Token);
                return rows.Count == 0 ? null : rows;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("SDIO driver readback unavailable: " + ex.GetType().Name);
                return null;
            }
        }
    }
}
