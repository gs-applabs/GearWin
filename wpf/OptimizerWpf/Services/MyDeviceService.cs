using System.IO;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    // ΝΕΟ v3.3.0 (χρήστης έδειξε screenshots από το "My Device" tab του WMT, ζήτησε: "να
    // συμπεριλάβεις όλες τις πληροφορίες όπως το WMT, όχι τόσο μικρό πλαίσιο") - πλήρες, πολυκάρτο
    // section στην κορυφή της καρτέλας Σύστημα (Motherboard/Storage/OS/Network/CPU/Battery/RAM/GPU),
    // ΚΑΘΑΡΑ πληροφοριακό (χωρίς κουμπιά ενεργειών, ρητά ζητήθηκε) - βλ. SystemView.xaml.
    public record MotherboardInfo(
        string? SystemManufacturer, string? SystemModel, string? BoardManufacturer, string? BoardModel,
        string? Uuid, string? BiosVendor, string? BiosVersion, string? BiosDate, string? SmBiosVersion,
        bool SecureBootEnabled, int MemorySlotsUsed, int MemorySlotsTotal, string? TpmStatus, IReadOnlyList<string> Chipset);

    public record StorageDriveInfo(
        string Letter, string Label, string Model, string Health, string BusType, string FileSystem,
        string PartitionStyle, string Serial, string OperationalStatus, double FreeGb, double TotalGb)
    {
        internal StorageTemperatureService.ReliabilityReading? Reliability { get; init; }
    }

    public record OsInfo(
        string? Caption, string? Version, string? Build, string? Edition, string? Architecture,
        string? ComputerName, string? Workgroup, int UsersTotal, int UsersEnabled, int LocalAdmins,
        DateTime? InstallDate, DateTime? LastBoot, string? LatestHotfix, string? Activation,
        bool SecureBoot, string? BitLocker, string? DefenderStatus, bool PendingReboot, string? Locale);

    public record NetworkAdapterInfo(
        string Name, string Description, bool Connected, long SpeedBps, string? Ipv4, string? Gateway,
        string? Dns, string? Mac, long BytesReceived, long BytesSent);

    public record CpuInfo(
        string? Name, string? Vendor, string? Socket, int Cores, int Threads,
        double BaseClockMhz, double MaxClockMhz, string? L2Cache, string? L3Cache, bool VirtualizationFirmware);

    public record BatteryInfo(bool Present, int? ChargePercent, string? Status, string? PowerPlan);

    public record MemoryModuleInfo(string Location, double CapacityGb, string? Type, double SpeedMhz, string? Manufacturer)
    {
        public double? ConfiguredSpeed { get; init; }
        public string? Bank { get; init; }
        public string? PartNumber { get; init; }
        internal ulong? CapacityBytes { get; init; }
    }
    public record RamInfo(double TotalGb, IReadOnlyList<MemoryModuleInfo> Modules)
    {
        public bool InventoryComplete { get; init; }
        internal IReadOnlyList<SensorService.MemoryThermalReading> ThermalReadings { get; init; } =
            Array.Empty<SensorService.MemoryThermalReading>();
    }

    public record GpuFullInfo(string Name, string? Vendor, double? VramGb, string? DriverVersion, string? DriverDate, string? Status, string? Resolution, string? PnpDeviceId = null);

    public record DeviceSummary(
        MotherboardInfo Motherboard, IReadOnlyList<StorageDriveInfo> Drives, OsInfo Os,
        IReadOnlyList<NetworkAdapterInfo> NetworkAdapters, CpuInfo Cpu, BatteryInfo Battery,
        RamInfo Ram, IReadOnlyList<GpuFullInfo> Gpus);

    public static class MyDeviceService
    {
        // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "να μην ξανασκαναρονται καθε φορα... για τις πληροφοριες
        // συστηματος") - το SystemView δημιουργείται εξ αρχής σε κάθε επίσκεψη της καρτέλας «Σύστημα»
        // (βλ. MainWindow.ShowTabContent), οπότε χωρίς πλήρη cache ΟΛΗ η σειρά κλήσεων WMI (Μητρική/
        // Δίσκοι/OS/Δίκτυο/CPU/Μπαταρία/RAM/GPU) ξανάτρεχε από την αρχή κάθε φορά - ακόμα και τα
        // «φρέσκα» πεδία (ελεύθερος χώρος δίσκου, σύνδεση δικτύου, φόρτιση μπαταρίας) είναι απλώς
        // ενημερωτικά εδώ (καμία ρύθμιση/ενέργεια σε αυτή την καρτέλα - βλ. Help_Sys_MyDevice), οπότε
        // δεν αξίζει το κόστος μιας πλήρους επανασάρωσης WMI σε κάθε εναλλαγή καρτέλας. Η cache ζει
        // όσο τρέχει η εφαρμογή· επανεκκίνηση την αδειάζει φυσικά.
        private static DeviceSummary? _cachedSummary;

        // ΝΕΟ - ρητό αίτημα χρήστη: "βρες πως η εφαρμογη θα ξέρει αν κάτι άλλαξε" - η cache δεν έχει
        // τρόπο να ανιχνεύσει αλλαγές υλικού που έγιναν ΕΞΩ από την εφαρμογή (π.χ. σύνδεση νέου
        // δίσκου) όσο τρέχει το ίδιο session, οπότε προσφέρεται ρητό χειροκίνητο "Ανανέωση" κουμπί στο
        // SystemView (βλ. BtnRefreshDevice_Click) αντί για σιωπηλά stale δεδομένα χωρίς καμία διέξοδο.
        private static readonly object _gate = new();
        private static Task<DeviceSummary>? _inflight;
        private static int _generation;
        private static string? _cachedLanguage;
        private static long _cachedAt;

        public static void ClearCache()
        {
            lock (_gate) { _generation++; _cachedSummary = null; }
        }

        private static int _inflightGeneration;
        private static string? _inflightLanguage;

        public static async Task<DeviceSummary> GetSummaryAsync(System.Threading.CancellationToken ct = default)
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                Task<DeviceSummary> request;
                int generation;
                string language;
                lock (_gate)
                {
                    generation = _generation;
                    language = LanguageService.Current;
                    if (_cachedSummary != null && _cachedLanguage == language &&
                        SharedTelemetryService.IsFresh(Environment.TickCount64, _cachedAt, 120000))
                        return _cachedSummary;
                    if (_inflight is { IsCompleted: false }) request = _inflight;
                    else
                    {
                        _inflightGeneration = generation;
                        _inflightLanguage = language;
                        request = _inflight = RunSharedAsync(generation, language);
                    }
                    generation = _inflightGeneration;
                    language = _inflightLanguage!;
                }
                var result = await request.WaitAsync(ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                lock (_gate)
                    if (generation == _generation && LanguageService.Current == language)
                        return result;
                // Invalidated while reading: wait for the same worker to finish,
                // then share a new observation, never publish its stale result.
            }
        }

        private static async Task<DeviceSummary> RunSharedAsync(int generation, string language)
        {
            var result = await GearWinCore.RunAsync(CoreWork.SystemSnapshot,
                () => Task.Run(ComputeSummary), CorePriority.User).ConfigureAwait(false);
            lock (_gate)
            {
                if (generation == _generation && LanguageService.Current == language)
                {
                    _cachedSummary = result;
                    _cachedLanguage = language;
                    _cachedAt = Environment.TickCount64;
                }
            }
            return result;
        }

        private static DeviceSummary ComputeSummary()
        {
            var mb = GetMotherboard();
            var drives = GetDrives();
            var os = GetOs();
            var net = GetNetworkAdapters();
            var cpu = GetCpu();
            var battery = GetBattery();
            var ram = GetRam() with { ThermalReadings = SensorService.ReadMemoryTemperatures() };
            var gpus = GetGpus();
            return new DeviceSummary(mb, drives, os, net, cpu, battery, ram, gpus);
        }

        private static MotherboardInfo GetMotherboard()
        {
            string? sysM = null, sysMod = null, boardM = null, boardMod = null, uuid = null;
            string? biosVendor = null, biosVer = null, biosDate = null, smbios = null;
            bool secureBoot = false;
            int slotsUsed = 0, slotsTotal = 0;
            string? tpm = null;
            var chipset = new List<string>();

            try
            {
                using var s = new ManagementObjectSearcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem");
                using var sRows = s.Get();
                using var cs = sRows.Cast<ManagementBaseObject>().FirstOrDefault();
                sysM = cs?["Manufacturer"]?.ToString()?.Trim();
                sysMod = cs?["Model"]?.ToString()?.Trim();
            }
            catch { }
            try
            {
                using var s = new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard");
                using var sRows = s.Get();
                using var b = sRows.Cast<ManagementBaseObject>().FirstOrDefault();
                boardM = b?["Manufacturer"]?.ToString()?.Trim();
                boardMod = b?["Product"]?.ToString()?.Trim();
            }
            catch { }
            try
            {
                using var s = new ManagementObjectSearcher("SELECT UUID FROM Win32_ComputerSystemProduct");
                using var rows = s.Get();
                using var row = rows.Cast<ManagementBaseObject>().FirstOrDefault();
                uuid = row?["UUID"]?.ToString();
            }
            catch { }
            try
            {
                using var s = new ManagementObjectSearcher("SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate, SMBIOSMajorVersion, SMBIOSMinorVersion FROM Win32_BIOS");
                using var sRows = s.Get();
                using var bios = sRows.Cast<ManagementBaseObject>().FirstOrDefault();
                biosVendor = bios?["Manufacturer"]?.ToString()?.Trim();
                biosVer = bios?["SMBIOSBIOSVersion"]?.ToString()?.Trim();
                if (bios?["ReleaseDate"] is string wmiDate && wmiDate.Length >= 8)
                    biosDate = $"{wmiDate.Substring(0, 4)}-{wmiDate.Substring(4, 2)}-{wmiDate.Substring(6, 2)}";
                var maj = bios?["SMBIOSMajorVersion"]; var min = bios?["SMBIOSMinorVersion"];
                if (maj != null && min != null) smbios = $"{maj}.{min}";
            }
            catch { }
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
                secureBoot = Convert.ToInt32(key?.GetValue("UEFISecureBootEnabled") ?? 0) == 1;
            }
            catch { }
            try
            {
                using var s = new ManagementObjectSearcher("SELECT Capacity FROM Win32_PhysicalMemory");
                using var rows = s.Get();
                slotsUsed = rows.Count;
                using var s2 = new ManagementObjectSearcher("SELECT MemoryDevices FROM Win32_PhysicalMemoryArray");
                using var s2Rows = s2.Get();
                using var arr = s2Rows.Cast<ManagementBaseObject>().FirstOrDefault();
                slotsTotal = arr?["MemoryDevices"] is { } md ? Convert.ToInt32(md) : slotsUsed;
            }
            catch { }
            try
            {
                using var s = new ManagementObjectSearcher(@"root\CIMV2\Security\MicrosoftTpm", "SELECT IsEnabled_InitialValue, SpecVersion FROM Win32_Tpm");
                using var sRows = s.Get();
                using var t = sRows.Cast<ManagementBaseObject>().FirstOrDefault();
                if (t != null)
                {
                    var enabled = t["IsEnabled_InitialValue"] is bool en && en;
                    tpm = enabled ? $"Enabled ({t["SpecVersion"]})" : "Present, Disabled";
                }
                else tpm = "Not Detected";
            }
            catch { tpm = "Not Detected"; }
            try
            {
                using var s = new ManagementObjectSearcher("SELECT Name FROM Win32_PnPEntity WHERE PNPClass='SCSIAdapter' OR (PNPClass='System' AND (Name LIKE '%PCI Express Root%' OR Name LIKE '%Chipset%' OR Name LIKE '%SMBUS%' OR Name LIKE '%GPIO%'))");
                using var rows = s.Get();
                foreach (ManagementBaseObject d in rows)
                {
                    using var ownedRow = d;
                    var name = d["Name"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(name) && chipset.Count < 8) chipset.Add(name);
                }
            }
            catch { }

            return new MotherboardInfo(sysM, sysMod, boardM, boardMod, uuid, biosVendor, biosVer, biosDate, smbios, secureBoot, slotsUsed, slotsTotal, tpm, chipset);
        }

        private static IReadOnlyList<StorageDriveInfo> GetDrives()
        {
            var result = new List<StorageDriveInfo>();
            var physical = new Dictionary<(uint Number, string Pnp), DriveTypeService.PhysicalObservation>();
            foreach (var drive in System.IO.DriveInfo.GetDrives().Where(d => d.IsReady && (d.DriveType == System.IO.DriveType.Fixed || d.DriveType == System.IO.DriveType.Removable)))
            {
                try
                {
                    var letter = drive.Name.TrimEnd('\\').TrimEnd(':');
                    var observation = DriveTypeService.ReadPhysicalObservation(drive.Name, physical);
                    var model = observation.Model ?? "?";
                    var busType = observation.Bus ?? "?";
                    var smartHealthy = observation.Healthy;
                    var health = smartHealthy switch { true => "Healthy", false => "Warning", null => "Unknown" };
                    result.Add(new StorageDriveInfo(
                        letter, string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "(No label)" : drive.VolumeLabel,
                        model, health, busType, drive.DriveFormat, "?", "?", "Online",
                        Math.Round(drive.AvailableFreeSpace / 1024.0 / 1024.0 / 1024.0, 1),
                        Math.Round(drive.TotalSize / 1024.0 / 1024.0 / 1024.0, 1))
                    { Reliability = observation.Reliability });
                }
                catch { }
            }
            return result;
        }

        private static OsInfo GetOs()
        {
            string? caption = null, version = null, build = null, arch = null, computerName = null, workgroup = null, hotfix = null, activation = null, locale = null;
            DateTime? installDate = null, lastBoot = null;
            int usersTotal = 0, usersEnabled = 0, admins = 0;
            bool secureBoot = false, pendingReboot = false;
            string? bitlocker = null, defender = null;

            try
            {
                using var s = new ManagementObjectSearcher("SELECT Caption, Version, BuildNumber, OSArchitecture, InstallDate, LastBootUpTime FROM Win32_OperatingSystem");
                using var sRows = s.Get();
                using var os = sRows.Cast<ManagementBaseObject>().FirstOrDefault();
                caption = os?["Caption"]?.ToString()?.Trim();
                version = os?["Version"]?.ToString();
                build = os?["BuildNumber"]?.ToString();
                arch = os?["OSArchitecture"]?.ToString();
                if (os?["InstallDate"] is string idStr) installDate = ManagementDateTimeConverter.ToDateTime(idStr);
                if (os?["LastBootUpTime"] is string lbStr) lastBoot = ManagementDateTimeConverter.ToDateTime(lbStr);
            }
            catch { }
            try { computerName = Environment.MachineName; } catch { }
            try
            {
                using var s = new ManagementObjectSearcher("SELECT Workgroup, PartOfDomain FROM Win32_ComputerSystem");
                using var rows = s.Get();
                using var row = rows.Cast<ManagementBaseObject>().FirstOrDefault();
                workgroup = row?["Workgroup"]?.ToString();
            }
            catch { }
            try
            {
                using var s = new ManagementObjectSearcher("SELECT Disabled FROM Win32_UserAccount WHERE LocalAccount=True");
                using var rows = s.Get();
                int total = 0, enabled = 0;
                foreach (ManagementBaseObject user in rows)
                {
                    using var ownedRow = user;
                    total++;
                    if (user["Disabled"] is bool disabled && !disabled) enabled++;
                }
                usersTotal = total;
                usersEnabled = enabled;
            }
            catch { }
            try
            {
                // ΔΙΟΡΘΩΣΗ (χρήστης ζήτησε: "να δείχνει το My Device όλες τις λεπτομέρειες" - το
                // προηγούμενο query έλεγχε μόνο αν υπάρχει η ομάδα Administrators, όχι πόσα μέλη
                // έχει). Win32_GroupUser είναι το επίσημο associator ανάμεσα σε Win32_Group και τα
                // μέλη του (Win32_UserAccount/Win32_SystemAccount) - PartComponent σε κάθε γραμμή
                // είναι ΕΝΑ μέλος. SID S-1-5-32-544 = ενσωματωμένη τοπική ομάδα Administrators.
                using var s = new ManagementObjectSearcher(
                    "ASSOCIATORS OF {Win32_Group.Domain='" + Environment.MachineName + "',Name='Administrators'} WHERE AssocClass=Win32_GroupUser");
                using var rows = s.Get();
                admins = rows.Count;
            }
            catch { admins = -1; }
            try
            {
                using var s = new ManagementObjectSearcher("SELECT HotFixID, InstalledOn FROM Win32_QuickFixEngineering");
                using var rows = s.Get();
                string? newest = null, newestId = null;
                bool found = false;
                foreach (ManagementBaseObject hf in rows)
                {
                    using var ownedRow = hf;
                    var installedOn = hf["InstalledOn"]?.ToString();
                    if (!found || System.Collections.Generic.Comparer<string?>.Default.Compare(installedOn, newest) > 0)
                    {
                        newest = installedOn;
                        newestId = hf["HotFixID"]?.ToString();
                        found = true;
                    }
                }
                hotfix = newestId;
            }
            catch { }
            try
            {
                var (success, output) = RecoveryMetadataProbe.ActivationAsync().GetAwaiter().GetResult();
                var activated = IsConfirmedActivation(success, output);
                activation = activated ? LanguageService.T("Sys_Activated") : LanguageService.T("Sys_NotAvailable");
            }
            catch { activation = LanguageService.T("Sys_NotAvailable"); }
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
                secureBoot = Convert.ToInt32(key?.GetValue("UEFISecureBootEnabled") ?? 0) == 1;
            }
            catch { }
            try
            {
                var systemDrive = Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\');
                if (systemDrive == null || !System.Text.RegularExpressions.Regex.IsMatch(systemDrive, @"^[A-Za-z]:$"))
                    throw new InvalidOperationException("System volume unavailable.");
                using var s = new ManagementObjectSearcher(@"root\CIMV2\Security\MicrosoftVolumeEncryption",
                    $"SELECT DriveLetter, ProtectionStatus FROM Win32_EncryptableVolume WHERE DriveLetter='{systemDrive}'");
                using var sRows = s.Get();
                using var vol = sRows.Cast<ManagementBaseObject>().FirstOrDefault();
                var status = vol?["ProtectionStatus"] is { } ps ? Convert.ToInt32(ps) : -1;
                // ΔΙΟΡΘΩΣΗ (γνωστό κενό #03) - το ίδιο το WMI query εδώ ήταν ήδη σωστό (επίσημο,
                // τεκμηριωμένο BitLocker provider - ίδιο μοτίβο elevation-gating με το ήδη επιβεβαιωμένο
                // TPM query), απλώς οι τιμές ήταν hardcoded Αγγλικά αντί για μεταφρασμένες.
                bitlocker = status switch
                {
                    0 => LanguageService.T("Sys_Disabled"),
                    1 => LanguageService.T("Sys_Enabled"),
                    2 => LanguageService.T("Sys_BitLockerLocked"),
                    _ => LanguageService.T("Sys_NotAvailable"),
                };
            }
            catch { bitlocker = LanguageService.T("Sys_NotAvailable"); }
            // ΔΙΟΡΘΩΣΗ (γνωστό κενό #03 του roadmap: "Defender στο My Device δεν επιβεβαιώθηκε") -
            // ΠΡΑΓΜΑΤΙΚΟ bug, όχι θέμα elevation: "root\Microsoft\SecurityClient" ΔΕΝ έχει καθόλου
            // κλάση "AntiVirusProduct" (αυτή ζει στο root\SecurityCenter2 - το γενικό, πολυ-προμηθευτή
            // WMI provider του Windows Security Center) - το query απέτυχε ΠΑΝΤΑ, ανεξάρτητα από
            // δικαιώματα, γι' αυτό έδειχνε πάντα "Unknown". Αντικαταστάθηκε με το ΙΔΙΟ, ήδη ζωντανά
            // επιβεβαιωμένο μηχανισμό του HealthScoreService.CheckDefender (root\Microsoft\Windows\
            // Defender's MSFT_MpComputerStatus για πραγματικό χρόνο, + root\SecurityCenter2 για το
            // όνομα του ενεργού AV αν το Defender είναι ανενεργό λόγω άλλου antivirus - στο μηχάνημα
            // αυτό εντόπισε ήδη σωστά "ESET Security" μέσω ΤΟΥ ΙΔΙΟΥ query στο Health Score της Αρχικής).
            try
            {
                var defenderScope = new ManagementScope(@"root\Microsoft\Windows\Defender");
                defenderScope.Connect();
                using var s = new ManagementObjectSearcher(defenderScope, new ObjectQuery("SELECT RealTimeProtectionEnabled FROM MSFT_MpComputerStatus"));
                using var sRows = s.Get();
                using var status = sRows.Cast<ManagementBaseObject>().FirstOrDefault();
                var realTimeOn = status?["RealTimeProtectionEnabled"] as bool?;

                if (realTimeOn == true)
                {
                    defender = LanguageService.T("Sys_Enabled");
                }
                else
                {
                    string? otherAvName = null;
                    bool thirdPartyQueryCompleted = false;
                    try
                    {
                        var scScope = new ManagementScope(@"root\SecurityCenter2");
                        scScope.Connect();
                        using var scSearcher = new ManagementObjectSearcher(scScope, new ObjectQuery("SELECT displayName, productState FROM AntiVirusProduct"));
                        using var rows = scSearcher.Get();
                        foreach (ManagementBaseObject av in rows)
                        {
                            using var ownedRow = av;
                            var name = av["displayName"]?.ToString() ?? "";
                            if (name.Contains("Windows Defender", StringComparison.OrdinalIgnoreCase) ||
                                name.Contains("Microsoft Defender", StringComparison.OrdinalIgnoreCase))
                                continue;
                            var productState = Convert.ToInt32(av["productState"]);
                            var middleByte = productState.ToString("X6").Substring(2, 2);
                            if ((middleByte is "10" or "11") && !string.IsNullOrWhiteSpace(name)) { otherAvName = name; break; }
                        }
                        thirdPartyQueryCompleted = true;
                    }
                    catch { }

                    // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "ενώ το antivirus (eset) εμφανίζεται και είναι
                    // ενεργό, το Κέντρο Συντήρησης & Ασφάλειας το δείχνει ανενεργό") - πραγματικό bug
                    // στο ΚΕΙΜΕΝΟ, όχι στην ανίχνευση: όταν εντοπίζεται ενεργό τρίτο antivirus, η
                    // προηγούμενη έκδοση έγραφε ΚΥΡΙΟΛΕΚΤΙΚΑ "Ανενεργό (ESET Security)" - "Ανενεργό"
                    // αναφερόταν στο ΙΔΙΟ το Defender (σωστό, αναμενόμενο όταν υπάρχει άλλο ενεργό AV),
                    // αλλά διαβάζεται σαν να ΜΗΝ υπάρχει καθόλου προστασία. Τώρα λέει "Ενεργό μέσω X".
                    defender = otherAvName != null
                        ? string.Format(LanguageService.T("Sys_DefenderActiveViaFormat"), otherAvName)
                        : LanguageService.T(realTimeOn == false && thirdPartyQueryCompleted ? "Sys_Disabled" : "Sys_NotAvailable");
                }
            }
            catch { defender = LanguageService.T("Sys_NotAvailable"); }
            pendingReboot = SecurityStatusService.ReadPendingReboot() == true;
            try { locale = System.Globalization.CultureInfo.CurrentCulture.DisplayName; } catch { }

            return new OsInfo(caption, version, build, null, arch, computerName, workgroup, usersTotal, usersEnabled, admins,
                installDate, lastBoot, hotfix, activation, secureBoot, bitlocker, defender, pendingReboot, locale);
        }

        private static IReadOnlyList<NetworkAdapterInfo> GetNetworkAdapters()
        {
            var result = new List<NetworkAdapterInfo>();
            try
            {
                foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                    if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up &&
                        nic.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Ethernet &&
                        nic.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211) continue;

                    var props = nic.GetIPProperties();
                    var ipv4 = props.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.Address.ToString();
                    var gw = props.GatewayAddresses.FirstOrDefault()?.Address.ToString();
                    var dns = props.DnsAddresses.FirstOrDefault()?.ToString();
                    var stats = nic.GetIPv4Statistics();
                    result.Add(new NetworkAdapterInfo(
                        nic.Name, nic.Description, nic.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up,
                        nic.Speed, ipv4, gw, dns, nic.GetPhysicalAddress().ToString(), stats.BytesReceived, stats.BytesSent));
                }
            }
            catch { }
            return result.OrderByDescending(a => a.Connected).Take(4).ToList();
        }

        internal static CpuInfo GetCpu()
        {
            string? name = null, vendor = null, socket = null; int cores = 0, threads = 0;
            double baseClock = 0, maxClock = 0; string? l2 = null, l3 = null; bool virtFw = false;
            try
            {
                using var s = new ManagementObjectSearcher("SELECT Name, Manufacturer, SocketDesignation, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, CurrentClockSpeed, L2CacheSize, L3CacheSize, VirtualizationFirmwareEnabled FROM Win32_Processor");
                using var sRows = s.Get();
                using var cpu = sRows.Cast<ManagementBaseObject>().FirstOrDefault();
                name = cpu?["Name"]?.ToString()?.Trim();
                vendor = cpu?["Manufacturer"]?.ToString()?.Trim();
                socket = cpu?["SocketDesignation"]?.ToString()?.Trim();
                cores = cpu?["NumberOfCores"] is { } c ? Convert.ToInt32(c) : 0;
                threads = cpu?["NumberOfLogicalProcessors"] is { } t ? Convert.ToInt32(t) : 0;
                maxClock = cpu?["MaxClockSpeed"] is { } mc ? Convert.ToDouble(mc) : 0;
                baseClock = cpu?["CurrentClockSpeed"] is { } cc ? Convert.ToDouble(cc) : maxClock;
                l2 = cpu?["L2CacheSize"] is { } l2c ? $"{Math.Round(Convert.ToDouble(l2c) / 1024.0, 1)} MB" : null;
                l3 = cpu?["L3CacheSize"] is { } l3c ? $"{Math.Round(Convert.ToDouble(l3c) / 1024.0, 1)} MB" : null;
                virtFw = cpu?["VirtualizationFirmwareEnabled"] is bool vf && vf;
            }
            catch { }
            return new CpuInfo(name, vendor, socket, cores, threads, baseClock, maxClock, l2, l3, virtFw);
        }

        private static BatteryInfo GetBattery()
        {
            try
            {
                using var s = new ManagementObjectSearcher("SELECT EstimatedChargeRemaining, BatteryStatus FROM Win32_Battery");
                using var sRows = s.Get();
                using var b = sRows.Cast<ManagementBaseObject>().FirstOrDefault();
                if (b == null) return new BatteryInfo(false, null, "No Battery Detected (Desktop System)", GetPowerPlanName());
                var pct = b["EstimatedChargeRemaining"] is { } p ? Convert.ToInt32(p) : (int?)null;
                var statusCode = b["BatteryStatus"] is { } bs ? Convert.ToInt32(bs) : 0;
                var status = statusCode switch { 1 => "Discharging", 2 => "AC/Charging", 3 => "Fully Charged", _ => "Unknown" };
                return new BatteryInfo(true, pct, status, GetPowerPlanName());
            }
            catch { return new BatteryInfo(false, null, "N/A", GetPowerPlanName()); }
        }

        private static string? GetPowerPlanName()
        {
            try
            {
                var (success, output) = RecoveryMetadataProbe.ActivePowerPlanAsync().GetAwaiter().GetResult();
                return ParseActivePowerPlan(success, output);
            }
            catch { return null; }
        }

        internal static bool IsConfirmedActivation(bool success, string output) =>
            success && output.Split('\n').Any(line =>
                line.Trim().Equals("The machine is permanently activated.", StringComparison.OrdinalIgnoreCase));

        internal static string? ParseActivePowerPlan(bool success, string output)
        {
            if (!success || string.IsNullOrWhiteSpace(output)) return null;
            var open = output.IndexOf('(');
            var close = output.LastIndexOf(')');
            return open >= 0 && close > open && !string.IsNullOrWhiteSpace(output[(open + 1)..close])
                ? output[(open + 1)..close] : null;
        }

        internal static string? MemoryType(int code) => code switch
        {
            20 => "DDR", 21 => "DDR2", 22 => "DDR2 FB-DIMM", 24 => "DDR3",
            26 => "DDR4", 27 => "LPDDR", 28 => "LPDDR2", 29 => "LPDDR3",
            30 => "LPDDR4", 34 => "DDR5", 35 => "LPDDR5", _ => null
        };

        internal static MemoryModuleInfo ParseMemoryModule(object? capacity, object? speed,
            object? configuredSpeed, object? type, string? manufacturer, string? location,
            string? bank, string? partNumber)
        {
            static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ||
                value.Trim() is "Unknown" or "Not Specified" or "To Be Filled By O.E.M." ? null : value.Trim();
            var bytes = StorageTemperatureService.ReadUnsignedCounter(capacity);
            if (bytes == 0) bytes = null;
            var nominal = StorageTemperatureService.ReadUnsignedCounter(speed);
            var configured = StorageTemperatureService.ReadUnsignedCounter(configuredSpeed);
            var code = StorageTemperatureService.ReadUnsignedCounter(type);
            return new MemoryModuleInfo(Clean(location) ?? Clean(bank) ?? "?",
                bytes.HasValue ? Math.Round(bytes.Value / 1073741824.0, 2) : 0,
                code is > 0 and <= int.MaxValue ? MemoryType((int)code.Value) : null,
                nominal is > 0 and <= 100000 ? nominal.Value : 0, Clean(manufacturer))
            {
                CapacityBytes = bytes,
                ConfiguredSpeed = configured is > 0 and <= 100000 ? configured.Value : null,
                Bank = Clean(bank),
                PartNumber = Clean(partNumber)
            };
        }

        internal static RamInfo SummarizeMemory(IReadOnlyList<MemoryModuleInfo> modules, bool completed)
        {
            var known = modules.Count > 0 && modules.All(m => m.CapacityBytes.HasValue);
            // Sum raw bytes before rounding; a partially read inventory must
            // not look like the machine's total installed memory.
            return new RamInfo(Math.Round(modules.Sum(m => (double)(m.CapacityBytes ?? 0)) / 1073741824.0, 2), modules)
                { InventoryComplete = completed && known };
        }

        private static RamInfo GetRam()
        {
            var modules = new List<MemoryModuleInfo>();
            bool completed = false;
            try
            {
                using var s = new ManagementObjectSearcher(
                    new ManagementScope(@"root\CIMV2"),
                    new ObjectQuery("SELECT Capacity, Speed, ConfiguredClockSpeed, SMBIOSMemoryType, Manufacturer, DeviceLocator, BankLabel, PartNumber FROM Win32_PhysicalMemory"),
                    new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(4), ReturnImmediately = true, Rewindable = false });
                using var rows = s.Get();
                foreach (ManagementBaseObject m in rows)
                {
                    using (m)
                    {
                        if (modules.Count >= 256) return SummarizeMemory(modules, false);
                        modules.Add(ParseMemoryModule(m["Capacity"], m["Speed"], m["ConfiguredClockSpeed"], m["SMBIOSMemoryType"],
                            m["Manufacturer"] as string, m["DeviceLocator"] as string, m["BankLabel"] as string, m["PartNumber"] as string));
                    }
                }
                completed = true;
            }
            catch { }
            return SummarizeMemory(modules, completed);
        }

        private static IReadOnlyList<GpuFullInfo> GetGpus()
        {
            var result = new List<GpuFullInfo>();
            try
            {
                using var s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID, AdapterCompatibility, AdapterRAM, DriverVersion, DriverDate, Status, CurrentHorizontalResolution, CurrentVerticalResolution FROM Win32_VideoController");
                using var rows = s.Get();
                foreach (ManagementBaseObject g in rows)
                {
                    using var ownedRow = g;
                    var name = g["Name"]?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var vendor = g["AdapterCompatibility"]?.ToString()?.Trim();
                    uint? adapterRam = g["AdapterRAM"] is { } ram ? Convert.ToUInt32(ram) : null;
                    var vramGb = GpuMemoryProbe.ResolveGb(GpuMemoryProbe.ReadDriverBytes(g["PNPDeviceID"] as string), adapterRam);
                    var driverVer = g["DriverVersion"]?.ToString();
                    var driverDate = g["DriverDate"] is string dd ? ManagementDateTimeConverter.ToDateTime(dd).ToString("yyyy-MM-dd") : null;
                    var status = g["Status"]?.ToString();
                    var hRes = g["CurrentHorizontalResolution"];
                    var vRes = g["CurrentVerticalResolution"];
                    var resolution = hRes != null && vRes != null ? $"{hRes} x {vRes}" : null;
                    result.Add(new GpuFullInfo(name, vendor, vramGb, driverVer, driverDate, status, resolution, g["PNPDeviceID"] as string));
                }
            }
            catch { }
            return result;
        }
    }
}
