using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    public enum SecurityLevel { Good, Warning, Info }

    // Label/Detail είναι ήδη μεταφρασμένα κείμενα (το UI δεν χρειάζεται κανένα άλλο mapping).
    public record SecurityItem(string Key, string Label, SecurityLevel Level, string Detail)
    {
        public bool EvidenceUnavailable { get; init; }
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
            bool? verifiedSecureBoot = null)
        {
            string T(string k) => LanguageService.T(k);
            var list = new List<SecurityItem>();

            if (os?.DefenderStatus is { Length: > 0 } def)
            {
                // ΔΙΟΡΘΩΣΗ: "Ανενεργό" (χωρίς τρίτο AV) σημαίνει πραγματικά καμία προστασία - Warning.
                // Οτιδήποτε άλλο (Ενεργό, ή "Ενεργό μέσω X" όταν ανιχνεύεται τρίτο AV) είναι Good, όχι
                // ουδέτερο Info - η προηγούμενη έκδοση δεν έκανε ποτέ αυτή τη διάκριση.
                var level = def == T("Sys_Disabled") ? SecurityLevel.Warning :
                    def == T("Sys_Enabled") ? SecurityLevel.Good :
                    IsReportedThirdPartyProtection(def, T("Sys_DefenderActiveViaFormat")) ? SecurityLevel.Good : SecurityLevel.Info;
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

            if (os != null)
                list.Add(new SecurityItem("Reboot", T("Sec_PendingReboot"), os.PendingReboot ? SecurityLevel.Warning : SecurityLevel.Good,
                    os.PendingReboot ? T("Sec_Yes") : T("Sec_No")));
            else list.Add(new SecurityItem("Reboot", T("Sec_PendingReboot"), SecurityLevel.Info, T("Sec_Unknown")) { EvidenceUnavailable = true });

            return list;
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

        private static Task<IReadOnlyList<SecurityItem>> GetCoreAsync() => Task.Run(async () =>
        {
            OsInfo? os = null; string? tpm = null;
            try
            {
                var summary = await MyDeviceService.GetSummaryAsync();
                os = summary.Os; tpm = summary.Motherboard.TpmStatus;
            }
            catch { }
            return Build(os, tpm, ReadFirewallAllOn(), ReadUacOn(), ReadSecureBoot());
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

        private static bool? ReadFirewallAllOn()
        {
            try
            {
                var values = new List<int?>();
                foreach (var profile in new[] { "StandardProfile", "PublicProfile", "DomainProfile" })
                {
                    using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\{profile}");
                    values.Add(key?.GetValue("EnableFirewall") is int v ? v : null);
                }
                return AllEnabled(values);
            }
            catch { return null; }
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
