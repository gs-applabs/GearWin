using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    public record FirewallRule(string Name, string DisplayName, string Direction, string Action, bool Enabled);
    public record ListeningPort(int Port, string ProcessName, int Pid);

    // Port του Optimizer.ps1's Δίκτυο & Ασφάλεια καρτέλα (~13792-14193). Βλ. HANDOFF.md §0.4ιβ.
    public static class NetworkService
    {
        // ===== Κατάσταση Σύνδεσης (v3.2.0, Αρχική) =====
        // ΔΙΟΡΘΩΣΗ (χρήστης ζήτησε: "δείκτης κατάστασης δικτύου στην Αρχική") - το
        // NetworkInterface.GetIsNetworkAvailable() ελέγχει μόνο αν υπάρχει ΤΟΠΙΚΗ σύνδεση (καλώδιο/
        // Wi-Fi συνδεδεμένο), όχι αν υπάρχει πραγματικά Internet (π.χ. router συνδεδεμένο αλλά χωρίς
        // WAN) - ping σε γνωστό, σταθερό host (1.1.1.1 - Cloudflare DNS, καμία εξάρτηση από DNS
        // resolution του ίδιου του ping) με ΣΥΝΤΟΜΟ timeout (1.5s) είναι ο μόνος αξιόπιστος τρόπος.
        private static readonly object ConnectivityGate = new();
        private static Task<(bool Connected, int? LatencyMs)>? _connectivityTask;
        private static long _connectivityStarted;

        public static Task<(bool Connected, int? LatencyMs)> CheckInternetAsync()
        {
            lock (ConnectivityGate)
            {
                if (_connectivityTask is { IsCompleted: false }) return _connectivityTask;
                var now = Environment.TickCount64;
                if (_connectivityTask != null && SharedTelemetryService.IsFresh(now, _connectivityStarted, 10000))
                    return _connectivityTask;
                _connectivityStarted = now;
                // Native adapter enumeration must never execute under the caller's UI thread or gate.
                return _connectivityTask = Task.Run(CheckInternetCoreAsync);
            }
        }

        private static async Task<(bool Connected, int? LatencyMs)> CheckInternetCoreAsync()
        {
            try
            {
                if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()) return (false, null);
                using var ping = new System.Net.NetworkInformation.Ping();
                var reply = await ping.SendPingAsync("1.1.1.1", 1500).ConfigureAwait(false);
                return reply.Status == System.Net.NetworkInformation.IPStatus.Success
                    ? (true, (int)reply.RoundtripTime)
                    : (false, null);
            }
            catch { return (false, null); }
        }

        // ΔΙΟΡΘΩΣΗ (χρήστης ζήτησε: "βάλε ένα graph δίπλα στο δίκτυο, όπως στη Διαχείριση Εργασιών") -
        // ΜΟΝΟ τοπική ανάγνωση των ήδη υπαρχόντων μετρητών του λειτουργικού (GetIPv4Statistics) -
        // ΚΑΝΕΝΑ δικτυακό αίτημα, ΚΑΜΙΑ σχέση με το ξεχωριστό CheckInternetAsync (ping) παραπάνω. Γι'
        // αυτό είναι ασφαλές να διαβάζεται κάθε 1s (ίδιο ρυθμό με το CPU/RAM tile) αντί για το αραιό
        // 20s timer - ένα graph χρειάζεται συχνή δειγματοληψία για να δείχνει σαν "ζωντανό".
        public static long GetTotalNetworkBytes()
        {
            long total = 0;
            foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                    var stats = nic.GetIPv4Statistics();
                    total += stats.BytesReceived + stats.BytesSent;
                }
                catch { }
            }
            return total;
        }

        internal sealed record ResetStep(string Tool, string[] Arguments);
        internal sealed record ResetStepResult(ResetStep Step, bool Success, int? ExitCode, string Output);
        internal sealed record ResetResult(bool BackupSaved, System.Collections.Generic.IReadOnlyList<ResetStepResult> Steps, int Planned)
        {
            public bool Success => BackupSaved && Steps.Count == Planned && Steps.All(s => s.Success);
            public string Describe() => !BackupSaved ? LanguageService.T("Net_NetBackupFailed") :
                string.Join(Environment.NewLine, Steps.Select(s =>
                    s.Step.Tool + " " + string.Join(" ", s.Step.Arguments) + ": " +
                    LanguageService.T(s.Success ? "Adv_Completed" : "Adv_Failed") +
                    (s.ExitCode.HasValue ? " (" + s.ExitCode + ")" : "") + Environment.NewLine + s.Output)) +
                Environment.NewLine + LanguageService.T(Success ? "Adv_Completed" : "Adv_Failed") +
                " (" + Steps.Count(s => s.Success) + "/" + Planned + ")";
        }

        internal static ResetStep[] ResetPlan(bool renewDhcp)
        {
            var steps = new System.Collections.Generic.List<ResetStep>
            {
                new("netsh.exe", new[] { "winsock", "reset" }),
                new("netsh.exe", new[] { "int", "ip", "reset" })
            };
            if (renewDhcp)
            {
                steps.Add(new("ipconfig.exe", new[] { "/release" }));
                steps.Add(new("ipconfig.exe", new[] { "/renew" }));
            }
            steps.Add(new("ipconfig.exe", new[] { "/flushdns" }));
            return steps.ToArray();
        }

        internal static async Task<ResetResult> ExecuteResetPlanAsync(bool renewDhcp,
            Func<Task<bool>> backup, Func<ResetStep, Task<ResetStepResult>> execute)
        {
            var plan = ResetPlan(renewDhcp);
            var results = new System.Collections.Generic.List<ResetStepResult>();
            if (!await backup().ConfigureAwait(false)) return new(false, results, plan.Length);
            foreach (var step in plan)
            {
                ResetStepResult outcome;
                try { outcome = await execute(step).ConfigureAwait(false); }
                catch (Exception ex) { outcome = new(step, false, null, ex.GetType().Name); }
                results.Add(outcome);
                if (!outcome.Success) break; // leave a truthful partial result
            }
            return new(true, results, plan.Length);
        }

        internal static Task<ResetResult> ResetAsync(bool renewDhcp) =>
            GearWinCore.RunAsync(CoreWork.NetworkChange, () =>
                ExecuteResetPlanAsync(renewDhcp, RememberStaticSettingsAsync, RunResetStepAsync));

        public static async Task<string> FullResetAsync() => (await ResetAsync(true)).Describe();

        private static async Task<ResetStepResult> RunResetStepAsync(ResetStep step)
        {
            var start = new ProcessStartInfo(SystemExecutables.System32(step.Tool))
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = ServicingOutput.EncodingFor(step.Tool),
                StandardErrorEncoding = ServicingOutput.EncodingFor(step.Tool)
            };
            foreach (var argument in step.Arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start);
            if (process == null) return new(step, false, null, "");
            var streams = Task.WhenAll(
                BoundedProcessOutput.ReadAsync(process.StandardOutput, BoundedProcessOutput.InventoryChars, System.Threading.CancellationToken.None),
                BoundedProcessOutput.ReadAsync(process.StandardError, BoundedProcessOutput.ErrorChars, System.Threading.CancellationToken.None));
            await process.WaitForExitAsync().ConfigureAwait(false);
            var output = await streams.ConfigureAwait(false);
            var text = output[0].Text + Environment.NewLine + output[1].Text;
            if (output.Any(o => o.Exceeded)) text += Environment.NewLine + "[output truncated]";
            return new(step, process.ExitCode == 0 && !output.Any(o => o.Exceeded), process.ExitCode, text);
        }

        // False means manual DNS or IP settings could not be recorded, so a stack reset must not run.
        internal static async Task<bool> RememberStaticSettingsAsync()
        {
            try
            {
                return await DnsRestore.RememberAsync(DnsRestore.WindowsHost()) &&
                    await StaticAddressRestore.RememberAsync(StaticAddressRestore.WindowsHost());
            }
            catch (Exception ex) when (IsJournalFailure(ex)) { Trace.TraceError("Network record: " + ex.Message); return false; }
        }

        public static bool HasPreviousStaticAddress()
        {
            try { return StaticAddressRestore.WindowsHost().Load() != null; }
            catch (Exception ex) when (IsJournalFailure(ex)) { Trace.TraceWarning("Address journal: " + ex.Message); return false; }
        }

        internal static async Task<DnsRestoreResult?> RestorePreviousStaticAddressAsync()
        {
            try
            {
                using var lease = await GearWinCore.EnterAsync(CoreWork.NetworkChange);
                return await StaticAddressRestore.RestoreAsync(StaticAddressRestore.WindowsHost());
            }
            catch (Exception ex) when (IsJournalFailure(ex)) { Trace.TraceError("Address restore: " + ex.Message); return null; }
        }

        public static Task<string> GetIpConfigAllAsync() => RunConsoleAsync("ipconfig /all");
        public static Task<string> GetRoutingTableAsync() => RunConsoleAsync("route print");

        public static Task<bool> RestartWifiAdaptersAsync() =>
            RunPowerShellForSuccessAsync("Get-NetAdapter -Physical | Where-Object { $_.NdisPhysicalMedium -in 1,9 } | Restart-NetAdapter -Confirm:$false -ErrorAction Stop");

        // ΝΕΟ - roadmap "Γρήγορη εναλλαγή DNS" - Set-DnsClientServerAddress εφαρμόζεται σε ΚΑΘΕ
        // ενεργό προσαρμογέα (Status -eq 'Up'), ίδια λογική με το ήδη υπάρχον RestartWifiAdaptersAsync
        // παραπάνω - χωρίς να χρειάζεται να μαντέψει η εφαρμογή ΠΟΙΟΣ είναι ο "κύριος" προσαρμογέας.
        public static Task<bool> SetDnsAsync(string primary, string? secondary = null)
        {
            if (!System.Net.IPAddress.TryParse(primary, out var first)) return Task.FromResult(false);
            var servers = new System.Collections.Generic.List<System.Net.IPAddress> { first };
            if (secondary != null)
            {
                if (!System.Net.IPAddress.TryParse(secondary, out var second)) return Task.FromResult(false);
                servers.Add(second);
            }
            return ApplyDnsAsync(servers);
        }

        public static Task<bool> ResetDnsAsync() => ApplyDnsAsync(Array.Empty<System.Net.IPAddress>());

        // The previous static servers are journaled before any change so they can be put back.
        private static async Task<bool> ApplyDnsAsync(System.Collections.Generic.IReadOnlyList<System.Net.IPAddress> servers)
        {
            try
            {
                using var lease = await GearWinCore.EnterAsync(CoreWork.NetworkChange);
                return await DnsRestore.ApplyAsync(DnsRestore.WindowsHost(), servers);
            }
            catch (Exception ex) when (IsJournalFailure(ex)) { Trace.TraceError("DNS: " + ex.Message); return false; }
        }

        public static bool HasPreviousDns()
        {
            try { return DnsRestore.WindowsHost().Load() != null; }
            catch (Exception ex) when (IsJournalFailure(ex)) { Trace.TraceWarning("DNS journal: " + ex.Message); return false; }
        }

        internal static async Task<DnsRestoreResult?> RestorePreviousDnsAsync()
        {
            try
            {
                using var lease = await GearWinCore.EnterAsync(CoreWork.NetworkChange);
                return await DnsRestore.RestoreAsync(DnsRestore.WindowsHost());
            }
            catch (Exception ex) when (IsJournalFailure(ex)) { Trace.TraceError("DNS restore: " + ex.Message); return null; }
        }

        private static bool IsJournalFailure(Exception ex) =>
            ex is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException;

        public static void OpenFirewallManager() =>
            Process.Start(new ProcessStartInfo(SystemExecutables.System32("control.exe"), "/name Microsoft.WindowsFirewall") { UseShellExecute = true });

        // ===== Κανόνες Firewall =====

        // Null means unknown. A typical machine has hundreds of rules, so the full inventory bound applies.
        public static async Task<System.Collections.Generic.IReadOnlyList<FirewallRule>?> LoadFirewallRulesAsync()
        {
            const string script = "$ErrorActionPreference='Stop'; Get-NetFirewallRule | Select-Object Name,DisplayName,Direction,Action,Enabled | ConvertTo-Json -Compress";
            var query = await RecoveryMetadataProbe.ReadPowerShellInventoryAsync(script);
            return query.Success ? ParseFirewallRules(query.Output) : null;
        }

        internal static System.Collections.Generic.IReadOnlyList<FirewallRule>? ParseFirewallRules(string output)
        {
            if (string.IsNullOrWhiteSpace(output)) return null;
            try
            {
                using var document = JsonDocument.Parse(output);
                var root = document.RootElement;
                var elements = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToArray() : new[] { root };
                return elements.Select(r => new FirewallRule(
                    r.GetProperty("Name").GetString() ?? "",
                    r.GetProperty("DisplayName").GetString() ?? "",
                    r.GetProperty("Direction").ToString(),
                    r.GetProperty("Action").ToString(),
                    r.GetProperty("Enabled").ToString() is "1" or "True")).ToList();
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException) { return null; }
        }

        // ΝΕΟ - roadmap "εντοπισμός ενεργού DoH" (τεχνική βελτίωση από έρευνα ανταγωνιστικών εργαλείων) -
        // το DNS-over-HTTPS παρακάμπτει ΕΝΤΕΛΩΣ το hosts file (βλ. Net_TelemetryBlockBtn/HostsEditor
        // παραπάνω) - αν είναι ενεργό για τον DNS server που χρησιμοποιεί ο χρήστης, ο αποκλεισμός
        // τηλεμετρίας μέσω hosts δεν κάνει ουσιαστικά τίποτα, χωρίς καμία ένδειξη γι' αυτό μέχρι τώρα.
        // Get-DnsClientDohServerAddress (Windows 11, ενσωματωμένο) - AutoUpgrade=True σημαίνει ενεργό DoH.
        public static async Task<bool?> IsDohEnabledAsync(System.Threading.CancellationToken ct = default)
        {
            const string script = "(Get-DnsClientDohServerAddress -ErrorAction SilentlyContinue | Where-Object { $_.AutoUpgrade -eq $true -or $_.DohFlags -ne 0 } | Measure-Object).Count";
            return ParsePositiveCount(await RunPowerShellCaptureAsync(script, ct));
        }

        public static Task<bool> SetFirewallRuleEnabledAsync(string ruleName, bool enabled) =>
            RunPowerShellForSuccessAsync($"Set-NetFirewallRule -Name '{ruleName.Replace("'", "''")}' -Enabled {(enabled ? "True" : "False")}");

        public static Task<bool> ExportFirewallPolicyAsync(string path) => RunProcessForSuccessAsync(SystemExecutables.System32("netsh.exe"), $"advfirewall export \"{path}\"");
        private static Task<bool> NetshFirewallAsync(string arguments) => BoundedProcessOutput.SucceedsAsync(
            new ProcessStartInfo(SystemExecutables.System32("netsh.exe"), arguments) { UseShellExecute = false, CreateNoWindow = true });

        private static bool TrustFirewallBackup(string path)
        {
            ProtectedOperationJournal.SetTrustedOwner(path);
            return SecureStorage.IsProtectedFile(path);
        }

        public static bool HasFirewallBackup()
        {
            try { return FirewallBackup.List(FirewallBackup.Root).Any(SecureStorage.IsProtectedFile); }
            catch (Exception ex) when (IsJournalFailure(ex)) { Trace.TraceWarning("Firewall backups: " + ex.Message); return false; }
        }

        private static async Task<FirewallOutcome> GuardedFirewallAsync(Func<string, Task<FirewallOutcome>> run)
        {
            try
            {
                using var lease = await GearWinCore.EnterAsync(CoreWork.NetworkChange);
                SecureStorage.SecureDirectory(FirewallBackup.Root);
                return await run(FirewallBackup.Root);
            }
            catch (Exception ex) when (IsJournalFailure(ex)) { Trace.TraceError("Firewall: " + ex.Message); return FirewallOutcome.BackupFailed; }
        }

        private static Task<FirewallOutcome> ReplaceFirewallPolicyAsync(string arguments) => GuardedFirewallAsync(folder =>
            FirewallBackup.ChangeAsync(folder, DateTime.UtcNow, path => NetshFirewallAsync($"advfirewall export \"{path}\""),
                TrustFirewallBackup, () => NetshFirewallAsync(arguments)));

        internal static Task<FirewallOutcome> ImportFirewallPolicyAsync(string path) =>
            ReplaceFirewallPolicyAsync($"advfirewall import \"{path}\"");

        internal static Task<FirewallOutcome> ResetFirewallAsync() => ReplaceFirewallPolicyAsync("advfirewall reset");

        internal static Task<FirewallOutcome> RestoreFirewallBackupAsync() => GuardedFirewallAsync(folder =>
            FirewallBackup.RestoreAsync(folder, DateTime.UtcNow, path => NetshFirewallAsync($"advfirewall export \"{path}\""),
                path => SecureStorage.IsProtectedFile(path), path => NetshFirewallAsync($"advfirewall import \"{path}\"")));

        // ΝΕΟ - roadmap "Έλεγχος τείχους προστασίας/ανοιχτών θυρών": οι κανόνες τείχους προστασίας
        // (παραπάνω) υπήρχαν ήδη, αλλά όχι το "ποιες θύρες είναι πραγματικά ανοιχτές/σε ακρόαση αυτή
        // τη στιγμή" - καθαρά ενημερωτικό, καμία ενέργεια/αλλαγή, ίδιο μοτίβο parsing με
        // LoadFirewallRulesAsync (Get-NetTCPConnection είναι το σύγχρονο PowerShell ισοδύναμο του
        // netstat -ano, με δομημένη JSON έξοδο αντί για parsing κειμένου σταθερού πλάτους).
        public static async Task<System.Collections.Generic.IReadOnlyList<ListeningPort>?> LoadListeningPortsAsync()
        {
            const string script = "Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | " +
                "Select-Object LocalPort,OwningProcess,@{N='ProcessName';E={(Get-Process -Id $_.OwningProcess -ErrorAction SilentlyContinue).ProcessName}} | " +
                "Sort-Object LocalPort -Unique | ConvertTo-Json -Compress";
            var query = await RecoveryMetadataProbe.ReadPowerShellInventoryAsync(script);
            var output = query.Success ? query.Output : "";
            if (string.IsNullOrWhiteSpace(output)) return null;
            try
            {
                var root = JsonDocument.Parse(output).RootElement;
                var elements = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray() : new[] { root }.AsEnumerable();
                var ports = new System.Collections.Generic.List<ListeningPort>();
                foreach (var p in elements)
                {
                    var pid = p.GetProperty("OwningProcess").GetInt32();
                    var name = p.TryGetProperty("ProcessName", out var n) ? n.GetString() ?? "" : "";
                    ports.Add(new ListeningPort(p.GetProperty("LocalPort").GetInt32(), string.IsNullOrEmpty(name) ? "?" : name, pid));
                }
                return ports;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException) { return null; }
        }

        // ===== Hosts editor =====

        public static readonly string HostsFilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");

        public static string ReadHostsFile() => TryReadHosts(HostsFilePath) ?? "";

        // null = the file exists but could not be read. Callers that write the file back
        // must not treat that as an empty hosts file. A missing file is really empty.
        internal static string? TryReadHosts(string path)
        {
            try { return File.ReadAllText(path); }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return ""; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
        }

        // The new text is complete on disk before it takes the place of the old file; Replace keeps
        // the destination's permissions. Where replacing is refused, the file is written in place.
        internal static void WriteReplacing(string path, string content)
        {
            var encoding = new System.Text.UTF8Encoding(false);
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, content, encoding);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                File.WriteAllText(path, content, encoding);
            }
            finally { try { File.Delete(temporary); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        }

        // Backup με timestamp πριν την εγγραφή, ίδιο με το ps1 original. ASCII encoding (ίδιο με ps1).
        public static bool SaveHostsFile(string content)
        {
            try
            {
                File.Copy(HostsFilePath, $"{HostsFilePath}_backup_{DateTime.Now:yyyyMMdd_HHmmss}.bak", overwrite: true);
                // ΔΙΟΡΘΩΣΗ: με ASCII, οι ελληνικοί χαρακτήρες των markers του Αποκλεισμού Τηλεμετρίας (BEGIN/END)
                // γράφονταν ως "?" — μετά το save τα markers δεν ταίριαζαν ποτέ ξανά, οπότε το block δεν μπορούσε να
                // αφαιρεθεί (toggle off) και μια νέα ενεργοποίηση το διπλασίαζε. Τα Windows διαβάζουν σωστά το hosts
                // ως UTF-8 χωρίς BOM (το BOM θα έσπαγε την πρώτη γραμμή).
                WriteReplacing(HostsFilePath, content);
                // Κρατάμε μόνο τα 5 πιο πρόσφατα backups — πριν συσσωρεύονταν επ' άπειρον στο drivers\etc.
                try
                {
                    var dir = Path.GetDirectoryName(HostsFilePath)!;
                    foreach (var old in Directory.GetFiles(dir, "hosts_backup_*.bak").OrderByDescending(f => f).Skip(5))
                        File.Delete(old);
                }
                catch { }
                return true;
            }
            catch { return false; }
        }

        public const string DefaultHostsContent =
            "# Copyright (c) 1993-2009 Microsoft Corp.\r\n#\r\n# This is a sample HOSTS file used by Microsoft TCP/IP for Windows.\r\n#\r\n" +
            "# 127.0.0.1       localhost\r\n# ::1             localhost\r\n";

        // ===== Αποκλεισμός Τηλεμετρίας (v3.2.0, ρητό αίτημα χρήστη μετά από web research: "one-click
        // preset μπλοκαρίσματος τηλεμετρίας", ίδιο πνεύμα με WindowsSpyBlocker/O&O ShutUp10) - curated
        // λίστα γνωστών endpoints τηλεμετρίας/διαγνωστικών της Microsoft, μπλοκαρισμένα μέσω hosts file
        // (ίδιος μηχανισμός με τον ήδη υπάρχοντα Επεξεργαστή Αρχείου Hosts, όχι νέα υποδομή). Το μπλοκ
        // οριοθετείται με ΣΑΦΗ markers ώστε να μπορεί να αφαιρεθεί καθαρά (toggle), χωρίς να αγγίξει
        // τυχόν δικές του καταχωρήσεις του χρήστη γύρω του.
        private const string TelemetryBlockStart = "# --- OptimizerWpf: Αποκλεισμός Τηλεμετρίας Microsoft (BEGIN) ---";
        private const string TelemetryBlockEnd = "# --- OptimizerWpf: Αποκλεισμός Τηλεμετρίας Microsoft (END) ---";

        public static readonly string[] TelemetryDomains =
        {
            "vortex.data.microsoft.com", "vortex-win.data.microsoft.com", "telecommand.telemetry.microsoft.com",
            "telecommand.telemetry.microsoft.com.nsatc.net", "oca.telemetry.microsoft.com", "oca.telemetry.microsoft.com.nsatc.net",
            "sqm.telemetry.microsoft.com", "sqm.telemetry.microsoft.com.nsatc.net", "watson.telemetry.microsoft.com",
            "watson.telemetry.microsoft.com.nsatc.net", "redir.metaservices.microsoft.com", "choice.microsoft.com",
            "choice.microsoft.com.nsatc.net", "df.telemetry.microsoft.com", "reports.wes.df.telemetry.microsoft.com",
            "wes.df.telemetry.microsoft.com", "services.wes.df.telemetry.microsoft.com", "sqm.df.telemetry.microsoft.com",
            "telemetry.microsoft.com", "watson.ppe.telemetry.microsoft.com", "telemetry.appex.bing.net",
            "telemetry.urs.microsoft.com", "settings-sandbox.data.microsoft.com", "vortex-sandbox.data.microsoft.com",
            "survey.watson.microsoft.com", "watson.live.com", "watson.microsoft.com", "statsfe2.ws.microsoft.com",
            "corpext.msitadfs.glbdns2.microsoft.com", "compatexchange.cloudapp.net", "cs1.wpc.v0cdn.net",
            "a-0001.a-msedge.net", "statsfe2.update.microsoft.com.akadns.net", "sls.update.microsoft.com.akadns.net",
            "fe2.update.microsoft.com.akadns.net", "diagnostics.support.microsoft.com", "settings-win.data.microsoft.com",
            "adnexus.net", "adnxs.com", "az361816.vo.msecnd.net", "az512334.vo.msecnd.net",
        };

        // Επιστρέφει true αν το μπλοκ βρίσκεται ήδη στο hosts (για να δείχνει το UI σωστά την
        // τρέχουσα κατάσταση - toggle, όχι μόνο "εφάρμοσε").
        public static bool IsTelemetryBlocked() => ReadHostsFile().Contains(TelemetryBlockStart);

        public static bool BlockTelemetry() => BlockTelemetry(HostsFilePath, SaveHostsFile);

        internal static bool BlockTelemetry(string path, Func<string, bool> save)
        {
            var current = TryReadHosts(path);
            if (current == null) return false;
            if (current.Contains(TelemetryBlockStart)) return true; // ήδη εφαρμοσμένο
            var block = "\r\n" + TelemetryBlockStart + "\r\n" +
                        string.Join("\r\n", Array.ConvertAll(TelemetryDomains, d => $"0.0.0.0 {d}")) +
                        "\r\n" + TelemetryBlockEnd + "\r\n";
            return save(current.TrimEnd() + "\r\n" + block);
        }

        public static bool UnblockTelemetry() => UnblockTelemetry(HostsFilePath, SaveHostsFile);

        internal static bool UnblockTelemetry(string path, Func<string, bool> save)
        {
            var current = TryReadHosts(path);
            if (current == null) return false; // unknown is not "already unblocked"
            var startIdx = current.IndexOf(TelemetryBlockStart, StringComparison.Ordinal);
            if (startIdx < 0) return true; // δεν υπήρχε καν
            var endIdx = current.IndexOf(TelemetryBlockEnd, StringComparison.Ordinal);
            if (endIdx < 0) return false;
            endIdx += TelemetryBlockEnd.Length;
            var updated = current.Remove(startIdx, endIdx - startIdx);
            return save(updated);
        }

        // ===== Windows Defender =====

        // Opens Windows Security for live progress and returns the observed scan outcome.
        public static Task<bool> RunQuickScanAsync()
        {
            ShellLauncher.Open("windowsdefender://scan/?scantype=quick");
            return BoundedProcessOutput.SucceedsAsync(
                BoundedProcessOutput.HiddenPowerShell("$ErrorActionPreference='Stop'; Start-MpScan -ScanType QuickScan"));
        }

        // ΝΕΟ - roadmap "Ανίχνευση δημόσιου Wi-Fi" - Get-NetConnectionProfile.NetworkCategory είναι η
        // ίδια κατηγοριοποίηση που δείχνουν οι Ρυθμίσεις Windows (Δημόσιο/Ιδιωτικό/Domain) - καμία
        // δική μας ανίχνευση, απλή ανάγνωση της ήδη υπάρχουσας απόφασης των Windows.
        public static async Task<bool?> IsOnPublicNetworkAsync(System.Threading.CancellationToken ct = default) =>
            ParsePositiveCount(await RunPowerShellCaptureAsync(
                "@(Get-NetConnectionProfile | Where-Object { $_.NetworkCategory -eq 'Public' }).Count", ct));

        // An unreadable count is unknown, never "no".
        internal static bool? ParsePositiveCount(string output) =>
            int.TryParse(output.Trim(), out var count) && count >= 0 ? count > 0 : null;

        // ===== helpers =====

        // The working directory keeps the tool names inside the command resolving to System32.
        internal static ProcessStartInfo ConsoleStart(string command) =>
            new(SystemExecutables.System32("cmd.exe"), $"/c {command}")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = ServicingOutput.EncodingFor("cmd.exe"), StandardErrorEncoding = ServicingOutput.EncodingFor("cmd.exe")
            };

        private static async Task<string> RunConsoleAsync(string command)
        {
            using var process = Process.Start(ConsoleStart(command));
            if (process == null) return "";
            // Both pipes are drained together and bounded. A network reset is a mutation,
            // so the client is never terminated on a deadline.
            var streams = Task.WhenAll(
                BoundedProcessOutput.ReadAsync(process.StandardOutput, BoundedProcessOutput.InventoryChars, System.Threading.CancellationToken.None),
                BoundedProcessOutput.ReadAsync(process.StandardError, BoundedProcessOutput.ErrorChars, System.Threading.CancellationToken.None));
            await process.WaitForExitAsync();
            var output = await streams;
            var text = string.IsNullOrWhiteSpace(output[1].Text) ? output[0].Text : output[0].Text + "\n" + output[1].Text;
            if (output[0].Exceeded || output[1].Exceeded) text += "\n[output truncated]";
            return process.ExitCode == 0 ? text : text + $"\n[exit code {process.ExitCode}]";
        }

        private static async Task<string> RunPowerShellCaptureAsync(string command, System.Threading.CancellationToken ct = default)
        {
            var result = await RecoveryMetadataProbe.ReadPowerShellQueryAsync(command, TimeSpan.FromSeconds(15), 65536, ct).ConfigureAwait(false);
            return result.Success ? result.Output : "";
        }

        private static async Task<bool> RunPowerShellForSuccessAsync(string command)
        {
            using var lease = await GearWinCore.EnterAsync(CoreWork.NetworkChange);
            return await BoundedProcessOutput.SucceedsAsync(BoundedProcessOutput.HiddenPowerShell("$ErrorActionPreference = 'Stop'; " + command));
        }

        private static async Task<bool> RunProcessForSuccessAsync(string fileName, string arguments)
        {
            using var lease = await GearWinCore.EnterAsync(CoreWork.NetworkChange);
            return await BoundedProcessOutput.SucceedsAsync(BoundedProcessOutput.Hidden(fileName, arguments));
        }
    }
}
