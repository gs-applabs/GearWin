using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    public record UsbHistoryEntry(string FriendlyName, string DeviceId, DateTime? LastConnected);

    // ΝΕΟ - roadmap "ιστορικό συσκευών USB" (από έρευνα ανταγωνιστικών εργαλείων, βλ. NirSoft
    // USBDeview) - καθαρά ΕΝΗΜΕΡΩΤΙΚΟ, διαβάζει απευθείας το ίδιο registry subtree
    // (HKLM\SYSTEM\CurrentControlSet\Enum\USBSTOR) που διατηρούν οι Windows για ΚΑΘΕ συσκευή
    // αποθήκευσης USB που έχει συνδεθεί ποτέ σε αυτόν τον υπολογιστή - καμία ενέργεια/αλλαγή.
    public static class UsbHistoryService
    {
        internal const int MaxRegistryEntries = 4096;

        public static IReadOnlyList<UsbHistoryEntry> GetHistory(System.Threading.CancellationToken ct = default)
        {
            var results = new List<UsbHistoryEntry>();
            ct.ThrowIfCancellationRequested();
            using var usbstor = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USBSTOR");
            if (usbstor == null) return results;
            int visited = 0;
            foreach (var deviceTypeName in usbstor.GetSubKeyNames())
            {
                ct.ThrowIfCancellationRequested();
                if (++visited > MaxRegistryEntries) throw new System.IO.InvalidDataException("USB inventory limit reached.");
                using var deviceTypeKey = usbstor.OpenSubKey(deviceTypeName);
                if (deviceTypeKey == null) throw new System.IO.IOException("USB inventory changed during scan.");
                foreach (var instanceName in deviceTypeKey.GetSubKeyNames())
                {
                    ct.ThrowIfCancellationRequested();
                    if (++visited > MaxRegistryEntries) throw new System.IO.InvalidDataException("USB inventory limit reached.");
                    using var instanceKey = deviceTypeKey.OpenSubKey(instanceName);
                    if (instanceKey == null) throw new System.IO.IOException("USB inventory changed during scan.");
                    var friendlyName = instanceKey.GetValue("FriendlyName") as string
                        ?? deviceTypeName.Replace("&", " ").Replace("_", " ");
                    results.Add(new UsbHistoryEntry(friendlyName, instanceName, GetKeyLastWriteTime(instanceKey)));
                }
            }
            ct.ThrowIfCancellationRequested();
            results.Sort((a, b) => (b.LastConnected ?? DateTime.MinValue).CompareTo(a.LastConnected ?? DateTime.MinValue));
            return results;
        }

        // Το .NET Registry API δεν εκθέτει απευθείας το LastWriteTime ενός κλειδιού - χρειάζεται η
        // εγγενής RegQueryInfoKey (Win32) πάνω στο handle. Επιστρέφει null αν αποτύχει - εμφανίζεται
        // ως "άγνωστο" στο UI αντί για ψευδή ημερομηνία.
        [System.Runtime.InteropServices.DllImport("advapi32.dll")]
        private static extern int RegQueryInfoKey(
            Microsoft.Win32.SafeHandles.SafeRegistryHandle hKey, System.Text.StringBuilder? lpClass, IntPtr lpcchClass,
            IntPtr lpReserved, out int lpcSubKeys, IntPtr lpcbMaxSubKeyLen, IntPtr lpcbMaxClassLen,
            out int lpcValues, IntPtr lpcbMaxValueNameLen, IntPtr lpcbMaxValueLen, IntPtr lpSecurityDescriptor,
            out long lpftLastWriteTime);

        private static DateTime? GetKeyLastWriteTime(RegistryKey key)
        {
            try
            {
                var result = RegQueryInfoKey(key.Handle, null, IntPtr.Zero, IntPtr.Zero, out _, IntPtr.Zero, IntPtr.Zero,
                    out _, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var fileTime);
                if (result != 0) return null;
                return DateTime.FromFileTime(fileTime);
            }
            catch { return null; }
        }
    }
}
