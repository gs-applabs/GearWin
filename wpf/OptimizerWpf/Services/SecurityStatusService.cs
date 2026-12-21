using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    public enum SecurityLevel { Good, Warning, Info }

    // Label/Detail είναι ήδη μεταφρασμένα κείμενα (το UI δεν χρειάζεται κανένα άλλο mapping).
    public record SecurityItem(string Key, string Label, SecurityLevel Level, string Detail)
    {
        public bool EvidenceUnavailable { get; init; }
        public string? EvidenceDetail { get; init; }
    }

    // ΝΕΟ (6.1.0) - πίνακας κατάστασης ασφάλειας: ένα σημείο όπου φαίνονται Defender/Antivirus,
    // Firewall, UAC, Secure Boot, TPM, BitLocker και εκκρεμής επανεκκίνηση. Δεν ξαναμετράει ό,τι
    // ήδη μαζεύει το MyDeviceService (Secure Boot/BitLocker/Defender/Pending reboot) - τα
    // επαναχρησιμοποιεί, και προσθέτει ΜΟΝΟ ό,τι έλειπε (Firewall ανά προφίλ, UAC) από το μητρώο.
    // Ειλικρίνεια: ο πίνακας ΑΝΑΦΕΡΕΙ κατάσταση, δεν τη διορθώνει· "Warning" σημαίνει "αξίζει έλεγχο".
    public static class SecurityStatusService
    {
        // enabled: null = δεν διαβάστηκε. Επιστρέφει true μόνο αν ΟΛΑ τα γνωστά προφίλ είναι ενεργά.
        public static bool? AllEnabled(IEnumerable<int?> profileValues)
        {
            var values = profileValues.ToArray();
            if (values.Any(v => v == 0)) return false;
            if (values.Length == 0 || values.Any(v => v != 1)) return null;
            return true;
        }

        public static IReadOnlyList<SecurityItem> Build(OsInfo? os, string? tpmStatus, bool? firewallAllOn, bool? uacOn,
            bool? verifiedSecureBoot = null, bool? verifiedPendingReboot = null, bool useVerifiedReboot = false,
            (int Delta, HealthIssue? Issue)? antivirusEvidence = null)
        {
            string T(string k) => LanguageService.T(k);
            var list = new List<SecurityItem>();

            if (antivirusEvidence.HasValue)
                list.Add(BuildAntivirus(antivirusEvidence.Value, os?.DefenderStatus));
            else if (os?.DefenderStatus is { Length: > 0 } def)
            {
                // ΔΙΟΡΘΩΣΗ: "Ανενεργό" (χωρίς τρίτο AV) σημαίνει πραγματικά καμία προστασία - Warning.
                // Οτιδήποτε άλλο (Ενεργό, ή "Ενεργό μέσω X" όταν ανιχνεύεται τρίτο AV) είναι Good, όχι
                // ουδέτερο Info - η προηγούμενη έκδοση δεν έκανε ποτέ αυτή τη διάκριση.
                var level = def == T("Sys_Disabled") ? SecurityLevel.Warning :
                    def == T("Sys_Enabled") ? SecurityLevel.Good : SecurityLevel.Info;
                list.Add(new SecurityItem("Defender", T("Sec_Antivirus"), level, def) { EvidenceUnavailable = level == SecurityLevel.Info });
            }
            else
                list.Add(new SecurityItem("Defender", T("Sec_Antivirus"), SecurityLevel.Info, T("Sec_Unknown")) { EvidenceUnavailable = true });

            list.Add(firewallAllOn switch
            {
                true => new SecurityItem("Firewall", T("Sec_Firewall"), SecurityLevel.Good, T("Sec_On")),
                false => new SecurityItem("Firewall", T("Sec_Firewall"), SecurityLevel.Warning, T("Sec_FirewallOff")),
                _ => new SecurityItem("Firewall", T("Sec_Firewall"), SecurityLevel.Info, T("Sec_Unknown")) { EvidenceUnavailable = true },
            });

            list.Add(uacOn switch
            {
                true => new SecurityItem("Uac", "UAC", SecurityLevel.Good, T("Sec_On")),
                false => new SecurityItem("Uac", "UAC", SecurityLevel.Warning, T("Sec_UacOff")),
                _ => new SecurityItem("Uac", "UAC", SecurityLevel.Info, T("Sec_Unknown")) { EvidenceUnavailable = true },
            });

            // The older OsInfo bool collapses missing registry evidence into false.
            // Only a positively observed value can produce an off warning.
            var boot = verifiedSecureBoot ?? (os?.SecureBoot == true ? true : (bool?)null);
            list.Add(new SecurityItem("SecureBoot", "Secure Boot",
                boot == true ? SecurityLevel.Good : boot == false ? SecurityLevel.Warning : SecurityLevel.Info,
                T(boot == true ? "Sec_On" : boot == false ? "Sec_Off" : "Sec_Unknown")) { EvidenceUnavailable = boot == null });

            list.Add(new SecurityItem("Tpm", "TPM", SecurityLevel.Info,
                string.IsNullOrWhiteSpace(tpmStatus) ? T("Sec_Unknown") : tpmStatus)
                { EvidenceUnavailable = IsUnavailableDetail(tpmStatus) });

            list.Add(new SecurityItem("BitLocker", "BitLocker", SecurityLevel.Info,
                string.IsNullOrWhiteSpace(os?.BitLocker) ? T("Sec_Unknown") : os.BitLocker)
                { EvidenceUnavailable = IsUnavailableDetail(os?.BitLocker) });

            bool? reboot = useVerifiedReboot ? verifiedPendingReboot : os?.PendingReboot;
            list.Add(new SecurityItem("Reboot", T("Sec_PendingReboot"),
                reboot == true ? SecurityLevel.Warning : reboot == false ? SecurityLevel.Good : SecurityLevel.Info,
                T(reboot == true ? "Sec_Yes" : reboot == false ? "Sec_No" : "Sec_Unknown"))
                { EvidenceUnavailable = reboot == null });

            return list;
        }

        internal static SecurityItem BuildAntivirus((int Delta, HealthIssue? Issue) evidence, string? reportedStatus)
        {
            string T(string k) => LanguageService.T(k);
            var reportedProvider = reportedStatus != null &&
                IsReportedThirdPartyProtection(reportedStatus, T("Sys_DefenderActiveViaFormat"));
            // A provider name is useful context, but never substitutes for protection evidence.
            if (evidence.Issue == null)
                return new SecurityItem("Defender", T("Sec_Antivirus"), SecurityLevel.Good,
                    reportedProvider ? reportedStatus! : T("Sys_Enabled"));
            if (evidence.Issue.FixType == "Defender")
                return new SecurityItem("Defender", T("Sec_Antivirus"), SecurityLevel.Warning, T("Sys_Disabled"));
            return new SecurityItem("Defender", T("Sec_Antivirus"), SecurityLevel.Info, T("Sec_Unknown"))
            {
                EvidenceUnavailable = true,
                EvidenceDetail = reportedProvider ? reportedStatus : null
            };
        }

        private static bool IsUnavailableDetail(string? value) =>
            string.IsNullOrWhiteSpace(value) || value == LanguageService.T("Sec_Unknown") ||
            value == LanguageService.T("Sys_NotAvailable");

        internal static bool IsIncomplete(IReadOnlyList<SecurityItem> items) =>
            items.Count == 0 || items.Any(item => item.EvidenceUnavailable);

        internal static bool IsReportedThirdPartyProtection(string value, string format)
        {
            var marker = format.IndexOf("{0}", StringComparison.Ordinal);
            if (marker < 0) return false;
            var prefix = format[..marker];
            var suffix = format[(marker + 3)..];
            if (prefix.Length + suffix.Length == 0 || value.Length <= prefix.Length + suffix.Length ||
                !value.StartsWith(prefix, StringComparison.Ordinal) || !value.EndsWith(suffix, StringComparison.Ordinal)) return false;
            return !string.IsNullOrWhiteSpace(value.Substring(prefix.Length, value.Length - prefix.Length - suffix.Length));
        }

        private static readonly object ScanGate = new();
        private static Task<IReadOnlyList<SecurityItem>>? _active;

        public static Task<IReadOnlyList<SecurityItem>> GetAsync()
        {
            lock (ScanGate)
            {
                if (_active is { IsCompleted: false }) return _active;
                return _active = GetCoreAsync();
            }
        }

        private static Task<IReadOnlyList<SecurityItem>> GetCoreAsync() => Task.Run<IReadOnlyList<SecurityItem>>(async () =>
        {
            OsInfo? os = null; string? tpm = null;
            try
            {
                var summary = await MyDeviceService.GetSummaryAsync();
                os = summary.Os; tpm = summary.Motherboard.TpmStatus;
            }
            catch { }
            var firewall = await ReadEffectiveFirewallAsync();
            var items = Build(os, tpm, firewall.AllOn, ReadUacOn(), ReadSecureBoot(),
                ReadPendingReboot(), useVerifiedReboot: true,
                antivirusEvidence: HealthScoreService.ReadAntivirusEvidence());
            return items.Select(item => item.Key == "Firewall" ? item with
            {
                EvidenceUnavailable = firewall.Incomplete,
                EvidenceDetail = FormatFirewallEvidence(firewall)
            } : item).ToArray();
        });

        private static bool? ReadSecureBoot()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
                return key?.GetValue("UEFISecureBootEnabled") switch
                {
                    int n when n == 1 => true,
                    int n when n == 0 => false,
                    _ => null
                };
            }
            catch { return null; }
        }

        internal sealed record FirewallEvidence(bool? Domain, bool? Private, bool? Public)
        {
            internal bool Incomplete => Domain == null || Private == null || Public == null;
            internal bool? AllOn => AllEnabled(new int?[] {
                Domain.HasValue ? (Domain.Value ? 1 : 0) : null,
                Private.HasValue ? (Private.Value ? 1 : 0) : null,
                Public.HasValue ? (Public.Value ? 1 : 0) : null
            });
        }

        // ActiveStore observes effective firewall policy, including policy
        // precedence. Registry defaults are not evidence of effective policy.
        private const string FirewallQuery = @"
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$rows = @(Get-NetFirewallProfile -PolicyStore ActiveStore -ErrorAction Stop | ForEach-Object {
    [PSCustomObject]@{ Name = [string]$_.Name; Enabled = [string]$_.Enabled }
})
ConvertTo-Json -InputObject $rows -Compress -Depth 3
";

        internal static FirewallEvidence ParseFirewallEvidence(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > 16384) return new(null, null, null);
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind != JsonValueKind.Array) return new(null, null, null);
                var seen = new Dictionary<string, bool?>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in doc.RootElement.EnumerateArray())
                {
                    if (row.ValueKind != JsonValueKind.Object ||
                        !row.TryGetProperty("Name", out var name) || name.ValueKind != JsonValueKind.String)
                        continue;
                    var key = name.GetString();
                    if (key == null || !new[] { "Domain", "Private", "Public" }.Contains(key, StringComparer.OrdinalIgnoreCase)) continue;
                    bool? state = null;
                    if (row.TryGetProperty("Enabled", out var value))
                        state = value.ValueKind switch
                        {
                            JsonValueKind.True => true,
                            JsonValueKind.False => false,
                            JsonValueKind.String when string.Equals(value.GetString(), "True", StringComparison.OrdinalIgnoreCase) => true,
                            JsonValueKind.String when string.Equals(value.GetString(), "False", StringComparison.OrdinalIgnoreCase) => false,
                            _ => null
                        };
                    if (!seen.TryAdd(key, state)) seen[key] = null;
                }
                return new(seen.GetValueOrDefault("Domain"), seen.GetValueOrDefault("Private"), seen.GetValueOrDefault("Public"));
            }
            catch (JsonException) { return new(null, null, null); }
        }

        private static async Task<FirewallEvidence> ReadEffectiveFirewallAsync()
        {
            try
            {
                var query = await RecoveryMetadataProbe.ReadPowerShellQueryAsync(FirewallQuery,
                    TimeSpan.FromSeconds(20), 16384);
                return query.Success ? ParseFirewallEvidence(query.Output) : new(null, null, null);
            }
            catch { return new(null, null, null); }
        }

        private static string FormatFirewallEvidence(FirewallEvidence evidence)
        {
            string State(bool? value) => LanguageService.T(value == true ? "Sec_On" : value == false ? "Sec_Off" : "Sec_Unknown");
            return string.Join(" · ", new[] {
                LanguageService.T("Visual_FirewallDomain") + ": " + State(evidence.Domain),
                LanguageService.T("Visual_FirewallPrivate") + ": " + State(evidence.Private),
                LanguageService.T("Visual_FirewallPublic") + ": " + State(evidence.Public)
            });
        }

        internal static bool? CombineRebootEvidence(bool? cbs, bool? update) =>
            cbs == true || update == true ? true : cbs == false && update == false ? false : null;

        internal static bool? ReadPendingReboot()
        {
            bool? Read(string path)
            {
                try { using var key = Registry.LocalMachine.OpenSubKey(path); return key != null; }
                catch { return null; }
            }
            return CombineRebootEvidence(
                Read(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending"),
                Read(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"));
        }

        private static bool? ReadUacOn()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System");
                return key?.GetValue("EnableLUA") switch { int v when v == 1 => true, int v when v == 0 => false, _ => null };
            }
            catch { return null; }
        }
    }
}
