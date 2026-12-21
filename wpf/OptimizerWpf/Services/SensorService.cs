using System;
using System.Linq;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    // Θερμοκρασίες CPU/GPU/Δίσκου μέσω LibreHardwareMonitorLib (ρητό αίτημα χρήστη μετά από
    // διαδικτυακή έρευνα - βλ. HANDOFF.md): οι προηγούμενες προσπάθειες μέσω καθαρού WMI
    // (MSFT_PhysicalDisk.GetStorageReliabilityCounter/MSAcpi_ThermalZoneTemperature) επιβεβαιώθηκαν
    // ζωντανά ότι δεν επιστρέφουν τίποτα σε συνηθισμένο σύγχρονο hardware (π.χ. NVMe δίσκους), και
    // ΔΕΝ υπάρχει καμία WMI κλάση για GPU θερμοκρασία χωρίς vendor SDK (NVIDIA NVML/AMD ADL). Το
    // LibreHardwareMonitorLib διαβάζει αισθητήρες απευθείας (ίδια τεχνική με το ίδιο το Task Manager/
    // HWiNFO/κ.λπ.) - χρειάζεται Administrator, το οποίο η εφαρμογή ήδη απαιτεί (app.manifest).
    //
    // Ο `Computer` είναι "βαρύ" αντικείμενο (φορτώνει kernel driver πρόσβαση σε αισθητήρες στο
    // Open()) - κρατιέται ως ΕΝΑ, process-wide singleton, ΠΟΤΕ per-query. Update() σε κάθε κλήση
    // είναι σχετικά φθηνό μετά το αρχικό Open() - καλείται από τον καλούντα (HomeView) όχι πιο συχνά
    // από 1 φορά ανά μερικά δευτερόλεπτα, αφού οι θερμοκρασίες δεν αλλάζουν αισθητά μέσα σε 1s.
    public static class SensorService
    {
        private static Computer? _computer;
        private static long _openFailedAt;
        private static readonly System.Collections.Generic.HashSet<string> FailedHardware = new();
        private static readonly object SensorGate = new();
        private static readonly System.Collections.Generic.Dictionary<string, long> LastRefresh = new();
        private static long _computerGeneration = -1;
        private static long _temperatureTaskGeneration = -1;
        private static bool _closed;
        private static int _releasePending;
        private static readonly ResourceDemand Demand = new(ScheduleIdleRelease);

        internal static IDisposable? Subscribe() => Demand.Acquire();

        private static readonly object SnapshotGate = new();
        private static System.Threading.Tasks.Task<(int? Cpu, int? Gpu, int? Ram, string? Pawn)>? _temperatureTask;
        private static System.Threading.Tasks.Task<int?>? _diskTask;
        private static string? _diskTaskDrive;
        private static long _diskTaskGeneration;

        internal static System.Threading.Tasks.Task<(int? Cpu, int? Gpu, int? Ram, string? Pawn)> ReadHomeTemperaturesAsync()
        {
            lock (SnapshotGate)
            {
                var generation = HomeDiskMetadataService.TopologyGeneration;
                if (_temperatureTask is { IsCompleted: false })
                    return _temperatureTaskGeneration == generation ? _temperatureTask :
                        System.Threading.Tasks.Task.FromResult<(int? Cpu, int? Gpu, int? Ram, string? Pawn)>((null, null, null, null));
                _temperatureTaskGeneration = generation;
                return _temperatureTask = System.Threading.Tasks.Task.Run(() =>
                {
                    using var demand = Subscribe();
                    if (demand == null) return ((int?)null, (int?)null, (int?)null, (string?)null);
                    var sample = (GetCpuTemperatureCelsius(), GetGpuTemperatureCelsius(),
                        GetRamTemperatureCelsius(), GetPawnIoVersion());
                    return generation == HomeDiskMetadataService.TopologyGeneration ? sample : (null, null, null, null);
                });
            }
        }

        internal static System.Threading.Tasks.Task<int?> ReadHomeDiskAsync(string drive)
        {
            lock (SnapshotGate)
            {
                // A slow native request is not canceled by starting more native requests.
                // Different selections retry on their existing UI refresh tick.
                var generation = HomeDiskMetadataService.TopologyGeneration;
                if (_diskTask is { IsCompleted: false })
                    return _diskTaskGeneration == generation && string.Equals(_diskTaskDrive, drive, StringComparison.OrdinalIgnoreCase)
                        ? _diskTask : System.Threading.Tasks.Task.FromResult<int?>(null);
                _diskTaskDrive = drive;
                _diskTaskGeneration = generation;
                return _diskTask = System.Threading.Tasks.Task.Run(() =>
                {
                    var value = StorageTemperatureService.Read(drive);
                    return generation == HomeDiskMetadataService.TopologyGeneration ? value : null;
                });
            }
        }

        internal static bool RefreshDue(long now, long last) => last == 0 || now < last || now - last >= 3000;

        public static void Close()
        {
            Demand.Stop();
            lock (SensorGate)
            {
                _closed = true;
                ReleaseComputer();
            }
        }

        private static void ReleaseComputer()
        {
            try { _computer?.Close(); } catch { }
            _computer = null;
            LastRefresh.Clear();
            FailedHardware.Clear();
            _gpuTemperature = null;
            _gpuTemperatureAt = 0;
        }

        private static void ScheduleIdleRelease()
        {
            if (System.Threading.Volatile.Read(ref _computer) == null ||
                System.Threading.Interlocked.CompareExchange(ref _releasePending, 1, 0) != 0) return;
            _ = System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    lock (SensorGate)
                        if (Demand.IsIdle) ReleaseComputer();
                }
                finally
                {
                    System.Threading.Interlocked.Exchange(ref _releasePending, 0);
                    // Recheck after resetting the gate; at most one close worker
                    // waits behind a slow hardware query.
                    if (Demand.IsIdle && System.Threading.Volatile.Read(ref _computer) != null)
                        ScheduleIdleRelease();
                }
            });
        }

        // Existing device-change/resume generation, observed only on demand.
        // Never block the UI hook on a vendor driver or start another poller.
        private static void RefreshTopology()
        {
            long generation = HomeDiskMetadataService.TopologyGeneration;
            if (_computerGeneration == generation) return;
            ReleaseComputer();
            _computerGeneration = generation;
            _openFailedAt = _nvidiaUnavailableAt = _amdUnavailableAt = 0;
        }

        private static Computer? GetComputer()
        {
            if (_closed) return null;
            RefreshTopology();
            if (_openFailedAt != 0 && Environment.TickCount64 - _openFailedAt < 60000) return null;
            if (_computer != null) return _computer;
            try
            {
                _computer = new Computer
                {
                    IsCpuEnabled = true,
                    IsGpuEnabled = true,
                    IsStorageEnabled = true,
                    IsMemoryEnabled = true,
                };
                _computer.Open();
                return _computer;
            }
            catch
            {
                // Ο kernel driver του LibreHardwareMonitor μπορεί να αποτύχει να φορτώσει (π.χ.
                // πολιτική antivirus/Group Policy που μπλοκάρει drivers, ή απουσία elevation σε
                // ασυνήθιστη περίπτωση) - υποβαθμίζεται σε "καμία θερμοκρασία διαθέσιμη" αντί να
                // ρίξει την εφαρμογή.
                _openFailedAt = Environment.TickCount64;
                try { _computer?.Close(); } catch { }
                _computer = null;
                return null;
            }
        }

        // Updates only the hardware the caller reads: the widget's 3 s GPU voltage must not poll every disk's
        // S.M.A.R.T. and every DIMM while a game is running.
        private static void Refresh(Computer computer, Func<HardwareType, bool> wanted)
        {
            foreach (var hw in computer.Hardware)
            {
                if (!wanted(hw.HardwareType)) continue;
                var id = hw.Identifier.ToString();
                if (!RefreshDue(Environment.TickCount64, LastRefresh.GetValueOrDefault(id))) continue;
                ForgetFailures(hw);
                UpdateTree(hw);
                LastRefresh[id] = Environment.TickCount64;
            }
        }

        private static void ForgetFailures(IHardware hardware)
        {
            FailedHardware.Remove(hardware.Identifier.ToString());
            foreach (var child in hardware.SubHardware) ForgetFailures(child);
        }

        private static bool IsGpuType(HardwareType type) =>
            type is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel;

        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "η θερμοκρασία... φαίνεται η ίδια σε CPU/GPU"): "Package" από
        // μόνο του είναι Intel-στυλ ονομασία - στο AMD ο αντίστοιχος αισθητήρας λέγεται "Tctl/Tdie"
        // ή "Core (Tctl/Tdie)", ΔΕΝ ταίριαζε ποτέ σε AMD σύστημα, οπότε έπεφτε σε
        // `sensors.FirstOrDefault()` (ΟΠΟΙΟΣΔΗΠΟΤΕ αισθητήρας θερμοκρασίας βρεθεί πρώτος, μπορεί να
        // είναι ασήμαντος - π.χ. VRM/SoC αντί για τον πυρήνα). Τώρα δοκιμάζει πολλαπλά γνωστά
        // ονόματα (Intel ΚΑΙ AMD) με τη σειρά.
        private static void UpdateTree(IHardware hardware)
        {
            try { hardware.Update(); } catch { FailedHardware.Add(hardware.Identifier.ToString()); }
            foreach (var child in hardware.SubHardware) UpdateTree(child);
        }

        private static System.Collections.Generic.IEnumerable<IHardware> HardwareTree(IHardware hardware)
        {
            yield return hardware;
            foreach (var child in hardware.SubHardware)
                foreach (var item in HardwareTree(child)) yield return item;
        }

        internal static bool IsValidTemperature(double value) => double.IsFinite(value) && value > 1 && value <= 150;

        // DIMM thermal limits, VRM, SOC and other unrelated readings are never a substitute.
        internal static bool IsLiveTemperatureName(string name) =>
            !name.Contains("limit", StringComparison.OrdinalIgnoreCase) &&
            !name.Contains("threshold", StringComparison.OrdinalIgnoreCase) &&
            !name.Contains("resolution", StringComparison.OrdinalIgnoreCase) &&
            !name.Contains("maximum", StringComparison.OrdinalIgnoreCase) &&
            !name.Contains("critical", StringComparison.OrdinalIgnoreCase) &&
            !name.Contains("warning", StringComparison.OrdinalIgnoreCase) &&
            !name.Contains("distance", StringComparison.OrdinalIgnoreCase) &&
            !name.Contains("TjMax", StringComparison.OrdinalIgnoreCase) &&
            !name.Contains("offset", StringComparison.OrdinalIgnoreCase) &&
            !name.Contains("target", StringComparison.OrdinalIgnoreCase);

        private static readonly string[] CpuPackageNames = { "CPU Package", "Package", "CPU Die", "Tdie", "Tctl", "Core Average", "Core Max", "Core #" };
        private static readonly string[] GpuCoreNames = { "GPU Core", "Core", "GPU Hot Spot", "Hot Spot", "GPU Junction", "Junction" };
        private static readonly string[] GpuVoltageNames = { "GPU Core", "GPU Voltage", "Core Voltage", "VDDC" };

        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "CPU temp δεν φαίνεται, η Gigabyte έχει εφαρμογή που τη μετράει") -
        // επιβεβαιώθηκε ζωντανά ότι το Memory Integrity/VBS/HVCI είναι ενεργό σε αυτό το μηχάνημα
        // (SecurityServicesRunning=2, ίδιο registry key με το ήδη υπάρχον Gaming Mode toggle). Το VBS
        // μπλοκάρει ΑΚΡΙΒΩΣ την απευθείας MSR/IO port πρόσβαση που χρειάζεται το LibreHardwareMonitorLib
        // (ο κύριος, τεκμηριωμένος λόγος που εργαλεία σαν αυτό αποτυγχάνουν σιωπηλά σε πολλά σύγχρονα
        // Windows 11 συστήματα με VBS - ανεξάρτητα από elevation). Vendor εργαλεία (Gigabyte SIV/Control
        // Center κ.λπ.) συχνά έχουν το ΔΙΚΟ ΤΟΥΣ signed driver με διαφορετικό, εγκεκριμένο μονοπάτι.
        internal static string? GetPawnIoVersion()
        {
            try
            {
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                    using var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
                    if (Version.TryParse(key?.GetValue("DisplayVersion") as string, out var version))
                        return version.ToString();
                }
            }
            catch { }
            return null;
        }

        public static bool IsHvciActive()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity");
                return Convert.ToInt32(key?.GetValue("Enabled") ?? 0) == 1;
            }
            catch { return false; }
        }

        public static int? GetCpuTemperatureCelsius() => GetTemperature(HardwareType.Cpu, CpuPackageNames);

        // ΔΙΟΡΘΩΣΗ (χρήστης ζήτησε: "ψάξε όλο το νετ για λύση για τις θερμοκρασίες" όταν είναι ενεργό
        // το VBS/Memory Integrity) - το LibreHardwareMonitorLib χρειάζεται τον ίδιο μπλοκαρισμένο
        // τύπο πρόσβασης (ring-0 driver) ανεξαρτήτως κατασκευαστή GPU, άρα αποτυγχάνει το ίδιο και για
        // τις 3 κάρτες. Η NVIDIA όμως εκθέτει την ΕΠΙΣΗΜΗ, υπογεγραμμένη βιβλιοθήκη NVML
        // (nvml.dll - εγκαθίσταται ΗΔΗ μαζί με τον driver της, καμία επιπλέον εξάρτηση) που ΔΕΝ
        // χρειάζεται τον μπλοκαρισμένο τρόπο πρόσβασης - λειτουργεί ΚΑΙ με ενεργό VBS/HVCI (ίδια
        // τεχνική με ανεξάρτητα HVCI-safe εργαλεία, π.χ. WRCX/SidebarMonitor). ΣΗΜΕΙΩΣΗ ΕΙΛΙΚΡΙΝΕΙΑΣ:
        // καμία αντίστοιχη απλή, δωρεάν-για-ενσωμάτωση λύση δεν βρέθηκε για AMD/Intel - το AMD Ryzen
        // Master Monitoring SDK (CPU) και το ADLX (AMD GPU) υπάρχουν αλλά απαιτούν bundling ενός
        // μεγάλου, ξεχωριστού SDK κατασκευαστή + native (C++) bridge - πολύ μεγαλύτερη αλλαγή, εκτός
        // πεδίου εδώ. Δοκιμάζεται ΠΡΩΤΑ το ήδη υπάρχον LibreHardwareMonitorLib (πιάνει AMD/Intel όταν
        // το VBS είναι ανενεργό), μετά το NVML ως fallback ΜΟΝΟ για NVIDIA.
        // ΕΝΗΜΕΡΩΣΗ (χρήστης ζήτησε να συνεχιστεί η έρευνα): βρέθηκε ΚΑΙ για AMD μια αντίστοιχη λύση
        // χωρίς bundling - το atiadlxx.dll (AMD Display Library, το ΠΑΛΙΟ "ADL"/Overdrive API, ΟΧΙ το
        // νεότερο ADLX που πράγματι θα χρειαζόταν C++ bridge) εγκαθίσταται ΗΔΗ με ΚΑΘΕ driver AMD GPU
        // στο System32 - flat, τεκμηριωμένο C API, P/Invoke-able απευθείας όπως το NVML. Το Ryzen
        // Master Monitoring SDK (CPU AMD) ΠΑΡΑΜΕΝΕΙ εκτός πεδίου - αυτό ΔΕΝ εγκαθίσταται αυτόματα με
        // κανέναν οδηγό, χρειάζεται πραγματικά ξεχωριστό bundling/εγκατάσταση.
        private static long _gpuTemperatureAt;
        private static int? _gpuTemperature;
        private static long _nvidiaUnavailableAt, _amdUnavailableAt;

        public static int? GetGpuTemperatureCelsius()
        {
            using var demand = Subscribe();
            if (demand == null) return null;
            lock (SensorGate)
            {
                if (_closed) return null;
                RefreshTopology();
                long now = Environment.TickCount64;
                if (_gpuTemperatureAt != 0 && !RefreshDue(now, _gpuTemperatureAt)) return _gpuTemperature;
                var nvidia = GetTemperature(HardwareType.GpuNvidia, GpuCoreNames) ?? ReadVendorTemperature(GetNvidiaTemperatureViaNvml, ref _nvidiaUnavailableAt);
                var amd = GetTemperature(HardwareType.GpuAmd, GpuCoreNames) ?? ReadVendorTemperature(GetAmdTemperatureViaAdl, ref _amdUnavailableAt);
                var intel = GetTemperature(HardwareType.GpuIntel, GpuCoreNames);
                // Aggregate the hottest confirmed GPU instead of masking a hot second vendor.
                _gpuTemperature = HighestTemperature(nvidia, amd, intel);
                _gpuTemperatureAt = Environment.TickCount64;
                return _gpuTemperature;
            }
        }

        // ΝΕΟ - ρητό αίτημα χρήστη: "πρόσθεσε και το voltage της GPU" (στο Widget Επιφάνειας Εργασίας) -
        // ίδιο μοτίβο/αισθητήρες ονόματα με το GetGpuTemperatureCelsius παραπάνω, απλά SensorType.Voltage
        // αντί για Temperature. ΧΩΡΙΣ NVML/ADL fallback (σε αντίθεση με τη θερμοκρασία) - το NVML API
        // δεν εκθέτει άμεσα GPU core voltage, και το αντίστοιχο ADL call θα χρειαζόταν ξεχωριστό δομημένο
        // P/Invoke (ADL_Overdrive5_CurrentActivity_Get) εκτός πεδίου εδώ - όταν το VBS/HVCI μπλοκάρει το
        // LibreHardwareMonitorLib, δείχνει τίμια "--" (ίδιο σκεπτικό ειλικρίνειας με όλα τα sensors εδώ).
        internal static int? HighestTemperature(params int?[] readings) => readings.Where(v => v.HasValue && IsValidTemperature(v.Value)).Max();

        // Each GPU keeps its own values; the caller joins them by exact, unique hardware name.
        internal static System.Collections.Generic.IReadOnlyList<GpuSensorReading> ReadGpuSensors()
        {
            var result = new System.Collections.Generic.List<GpuSensorReading>();
            using var demand = Subscribe();
            if (demand == null) return result;
            lock (SensorGate)
            {
                var computer = GetComputer();
                if (computer == null) return result;
                try
                {
                    Refresh(computer, IsGpuType);
                    foreach (var hw in computer.Hardware.Where(h => h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel))
                        result.Add(new(hw.Name, PickTemperature(hw, GpuCoreNames), PickVoltage(hw, GpuVoltageNames)));
                }
                catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("GPU sensors: " + ex.Message); }
            }
            return result;
        }

        public static double? GetGpuVoltageVolts() =>
            GetVoltage(HardwareType.GpuNvidia, GpuVoltageNames) ??
            GetVoltage(HardwareType.GpuAmd, GpuVoltageNames) ??
            GetVoltage(HardwareType.GpuIntel, GpuVoltageNames);

        private static double? GetVoltage(HardwareType type, string[]? preferredNames)
        {
            using var demand = Subscribe();
            if (demand == null) return null;
            lock (SensorGate)
            {
                var computer = GetComputer();
                if (computer == null) return null;
                try
                {
                    Refresh(computer, t => t == type);
                    var hw = computer.Hardware.FirstOrDefault(h => h.HardwareType == type);
                    if (hw == null) return null;
                    return PickVoltage(hw, preferredNames);
                }
                catch
                {
                    return null;
                }
            }
        }

        private static double? PickVoltage(IHardware hw, string[]? preferredNames)
        {
            if (FailedHardware.Contains(hw.Identifier.ToString())) return null;
            var sensors = hw.Sensors.Where(s => s.SensorType == SensorType.Voltage && s.Value.HasValue &&
                float.IsFinite(s.Value.Value) && s.Value.Value > 0 &&
                IsLiveTemperatureName(s.Name)).ToList();
            if (sensors.Count == 0) return null;

            if (preferredNames != null)
            {
                foreach (var name in preferredNames)
                {
                    var match = sensors.FirstOrDefault(s => s.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
                    if (match != null) return Math.Round(match.Value!.Value, 3);
                }
            }

            return preferredNames == null && sensors.Count == 1 ? Math.Round(sensors[0].Value!.Value, 3) : null;
        }

        // Failed native providers are retried on demand, not on every UI tick.
        // No timer or extra background work. Hot-plug/driver changes can recover
        // on the next demand after the short cooldown.
        private static int? ReadVendorTemperature(Func<int?> provider, ref long unavailableAt)
        {
            long now = Environment.TickCount64;
            if (unavailableAt != 0 && now - unavailableAt >= 0 && now - unavailableAt < 60000) return null;
            var result = provider();
            unavailableAt = result.HasValue ? 0 : Environment.TickCount64;
            return result;
        }

        private static int? GetAmdTemperatureViaAdl()
        {
            try
            {
                if (Adl.ADL_Main_Control_Create(AdlAlloc, 1) != 0) return null;
                try
                {
                    if (Adl.ADL_Adapter_NumberOfAdapters_Get(out var count) != 0 || count is <= 0 or > 64) return null;
                    // AdapterInfo is the native Windows ADL SDK layout, not an
                    // ordinal adapter number. Each record contains its own index.
                    var bytes = new byte[count * AdlAdapterInfoSize];
                    for (int i = 0; i < count; i++)
                        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * AdlAdapterInfoSize), AdlAdapterInfoSize);
                    if (Adl.ADL_Adapter_AdapterInfo_Get(bytes, bytes.Length) != 0) return null;
                    int? highest = null;
                    foreach (var adapterIndex in ParseAdlAdapterIndices(bytes))
                    {
                        var temp = new AdlTemperature { iSize = System.Runtime.InteropServices.Marshal.SizeOf<AdlTemperature>() };
                        if (Adl.ADL_Overdrive5_Temperature_Get(adapterIndex, 0, ref temp) == 0 &&
                            IsValidTemperature(temp.iTemperature / 1000.0))
                            highest = HighestTemperature(highest, (int)Math.Round(temp.iTemperature / 1000.0));
                    }
                    return highest;
                }
                finally
                {
                    Adl.ADL_Main_Control_Destroy();
                }
            }
            catch (DllNotFoundException)
            {
                return null; // Δεν υπάρχει κάρτα/driver AMD εγκατεστημένο - καμία επίδραση σε NVIDIA/Intel μηχανήματα.
            }
            catch
            {
                return null;
            }
        }

        // Windows ADL AdapterInfo: six 256-byte char arrays and nine int32 fields.
        // https://gpuopen-librariesandsdks.github.io/adl/adl__structures_8h_source.html
        internal const int AdlAdapterInfoSize = 1572;

        internal static int[] ParseAdlAdapterIndices(ReadOnlySpan<byte> data)
        {
            if (data.Length == 0 || data.Length % AdlAdapterInfoSize != 0 ||
                data.Length / AdlAdapterInfoSize > 64) return Array.Empty<int>();
            var indices = new System.Collections.Generic.HashSet<int>();
            for (int offset = 0; offset < data.Length; offset += AdlAdapterInfoSize)
            {
                var row = data.Slice(offset, AdlAdapterInfoSize);
                int size = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(row);
                int index = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(row[4..]);
                int vendor = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(row[276..]);
                int exists = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(row[796..]);
                if (size != AdlAdapterInfoSize || index < 0 || exists is not (0 or 1))
                    return Array.Empty<int>();
                // ADL reports vendor as 1002 on its legacy Windows interface;
                // also accept the numeric PCI vendor ID representation.
                if (exists == 1 && vendor is 1002 or 0x1002) indices.Add(index);
            }
            return indices.OrderBy(x => x).ToArray();
        }

        // ADL_MAIN_MALLOC_CALLBACK - το ADL απαιτεί ένα callback για δέσμευση μνήμης εσωτερικά·
        // χρησιμοποιεί το ίδιο το .NET marshaling (AllocHGlobal) αντί για native malloc.
        private delegate IntPtr AdlMainMallocCallback(int size);
        private static readonly AdlMainMallocCallback AdlAlloc = size => System.Runtime.InteropServices.Marshal.AllocHGlobal(size);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct AdlTemperature { public int iSize; public int iTemperature; }

        // Ελάχιστο P/Invoke wrapper για το atiadlxx.dll (AMD Display Library) - δημόσιο, τεκμηριωμένο
        // API, εγκαθίσταται μαζί με κάθε driver AMD GPU (Catalyst/Adrenalin).
        private static class Adl
        {
            [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
            [System.Runtime.InteropServices.DllImport("atiadlxx.dll")]
            public static extern int ADL_Main_Control_Create(AdlMainMallocCallback callback, int enumConnectedAdapters);

            [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
            [System.Runtime.InteropServices.DllImport("atiadlxx.dll")]
            public static extern int ADL_Main_Control_Destroy();

            [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
            [System.Runtime.InteropServices.DllImport("atiadlxx.dll")]
            public static extern int ADL_Adapter_NumberOfAdapters_Get(out int numAdapters);

            [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
            [System.Runtime.InteropServices.DllImport("atiadlxx.dll")]
            public static extern int ADL_Adapter_AdapterInfo_Get([System.Runtime.InteropServices.In, System.Runtime.InteropServices.Out] byte[] info, int inputSize);

            [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
            [System.Runtime.InteropServices.DllImport("atiadlxx.dll")]
            public static extern int ADL_Overdrive5_Temperature_Get(int adapterIndex, int thermalControllerIndex, ref AdlTemperature temperature);
        }

        private static int? GetNvidiaTemperatureViaNvml()
        {
            try
            {
                if (Nvml.nvmlInit_v2() != 0) return null;
                try
                {
                    if (Nvml.nvmlDeviceGetCount_v2(out uint count) != 0) return null;
                    int? highest = null;
                    for (uint index = 0; index < Math.Min(count, 64u); index++)
                    {
                        if (Nvml.nvmlDeviceGetHandleByIndex_v2(index, out var device) != 0 ||
                            Nvml.nvmlDeviceGetTemperature(device, 0, out var temp) != 0 ||
                            !IsValidTemperature(temp)) continue;
                        highest = Math.Max(highest ?? 0, (int)temp);
                    }
                    return highest;
                }
                finally
                {
                    Nvml.nvmlShutdown();
                }
            }
            catch (DllNotFoundException)
            {
                return null; // Δεν υπάρχει κάρτα NVIDIA / driver εγκατεστημένο - καμία επίδραση σε AMD/Intel μηχανήματα.
            }
            catch
            {
                return null;
            }
        }

        // Ελάχιστο P/Invoke wrapper για το nvml.dll (NVIDIA Management Library) - δημόσια,
        // τεκμηριωμένη επίσημη βιβλιοθήκη, εγκαθίσταται μαζί με κάθε πρόσφατο NVIDIA driver.
        private static class Nvml
        {
            [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
            [System.Runtime.InteropServices.DllImport("nvml.dll")]
            public static extern int nvmlInit_v2();

            [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
            [System.Runtime.InteropServices.DllImport("nvml.dll")]
            public static extern int nvmlDeviceGetCount_v2(out uint count);

            [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
            [System.Runtime.InteropServices.DllImport("nvml.dll")]
            public static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

            [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
            [System.Runtime.InteropServices.DllImport("nvml.dll")]
            public static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temp);

            [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
            [System.Runtime.InteropServices.DllImport("nvml.dll")]
            public static extern int nvmlShutdown();
        }

        // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "στη RAM δεν φαίνεται τπτ") - καμία τυπική/καθολικά προσβάσιμη
        // πηγή θερμοκρασίας RAM υπάρχει σε commodity hardware (μόνο συγκεκριμένα SPD hub chips σε
        // RGB RAM kits) - ΑΥΤΟ παραμένει αλήθεια, αλλά το tile δεν είχε καν ΓΡΑΜΜΗ θερμοκρασίας
        // (ούτε καν "—"), ασυνεπές με τα άλλα 3 tiles. Τώρα δοκιμάζεται ΚΙ αυτό μέσω
        // HardwareType.Memory (σπάνια θα βρει κάτι, αλλά αν το hardware το υποστηρίζει θα
        // εμφανιστεί) - αλλιώς δείχνει τίμια "—" σαν τα υπόλοιπα, όχι πια τίποτα.
        public static int? GetRamTemperatureCelsius() => GetTemperature(HardwareType.Memory, null);

        internal record MemoryThermalReading(string HardwareId, string HardwareName, string SensorName, int Celsius);

        internal static System.Collections.Generic.IReadOnlyList<MemoryThermalReading> SelectMemoryReadings(
            System.Collections.Generic.IEnumerable<(string HardwareId, string HardwareName, string SensorName, double Value)> source)
        {
            // Keep hardware identities separate even when labels are identical.
            // Never infer a physical motherboard slot from an enumeration index.
            return source.Where(x => !string.IsNullOrWhiteSpace(x.HardwareId) &&
                    !string.IsNullOrWhiteSpace(x.SensorName) && IsLiveTemperatureName(x.SensorName) &&
                    IsValidTemperature(x.Value))
                .GroupBy(x => (x.HardwareId, x.SensorName))
                .Where(group => group.Count() == 1)
                .Select(group => group.First())
                .Take(256)
                .Select(x => new MemoryThermalReading(x.HardwareId, x.HardwareName, x.SensorName, (int)Math.Round(x.Value)))
                .ToArray();
        }

        internal static System.Collections.Generic.IReadOnlyList<MemoryThermalReading> ReadMemoryTemperatures()
        {
            using var demand = Subscribe();
            if (demand == null) return Array.Empty<MemoryThermalReading>();
            lock (SensorGate)
            {
                var generation = HomeDiskMetadataService.TopologyGeneration;
                var computer = GetComputer();
                if (computer == null) return Array.Empty<MemoryThermalReading>();
                try
                {
                    Refresh(computer, t => t == HardwareType.Memory);
                    var readings = SelectMemoryReadings(computer.Hardware.SelectMany(HardwareTree)
                        .Where(hw => hw.HardwareType == HardwareType.Memory &&
                            !FailedHardware.Contains(hw.Identifier.ToString()))
                        .SelectMany(hw => hw.Sensors.Where(sensor => sensor.SensorType == SensorType.Temperature && sensor.Value.HasValue)
                            .Select(sensor => (hw.Identifier.ToString(), hw.Name, sensor.Name, (double)sensor.Value!.Value))));
                    return generation == HomeDiskMetadataService.TopologyGeneration ? readings : Array.Empty<MemoryThermalReading>();
                }
                catch { return Array.Empty<MemoryThermalReading>(); }
            }
        }

        // Δεν υπάρχει άμεση αντιστοίχιση "γράμμα δίσκου -> LibreHardwareMonitor storage hardware" -
        // ταιριάζει με βάση το ήδη γνωστό μοντέλο δίσκου (DriveTypeService.GetDiskModel), ίδιο μοτίβο
        // με το πώς ο ίδιος ο Task Manager/CrystalDiskInfo συσχετίζουν οθόνη <-> φυσικό δίσκο (μέσω
        // ονόματος μοντέλου, όχι γράμματος - τα Windows δεν εκθέτουν άμεσα drive-letter -> sensor
        // αντιστοίχιση σε κανένα επίπεδο). Αν δεν βρεθεί ταίριασμα μοντέλου (π.χ. άγνωστο μοντέλο),
        // επιστρέφει τη θερμοκρασία του ΠΡΩΤΟΥ δίσκου που βρέθηκε - σωστό στη συνηθέστερη περίπτωση
        // (ένας μόνο φυσικός δίσκος στο σύστημα).
        public static int? GetDiskTemperatureCelsius(string? modelHint)
        {
            using var demand = Subscribe();
            if (demand == null) return null;
            lock (SensorGate)
            {
                var computer = GetComputer();
                if (computer == null) return null;
                try
                {
                    Refresh(computer, t => t == HardwareType.Storage);
                    var storageHw = computer.Hardware.SelectMany(HardwareTree).Where(h => h.HardwareType == HardwareType.Storage).ToList();
                    if (storageHw.Count == 0) return null;
    
                    if (string.IsNullOrWhiteSpace(modelHint)) return null;
                    var matches = storageHw.Where(h => string.Equals(h.Name.Trim(), modelHint.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (matches.Length != 1) return null;
                    var match = matches[0];
                    return PickTemperature(match, null);
                }
                catch
                {
                    return null;
                }
            }
        }

        // LibreHardwareMonitor 0.9.6 StorageDevice identifiers end with the actual
        // DiskInfoToolkit DriveNumber (verified upstream at tag v0.9.6).
        internal static int? GetDiskTemperatureByNumber(uint number)
        {
            using var demand = Subscribe();
            if (demand == null) return null;
            lock (SensorGate)
            {
                var computer = GetComputer();
                if (computer == null) return null;
                try
                {
                    Refresh(computer, t => t == HardwareType.Storage);
                    var suffix = "/" + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var matches = computer.Hardware.SelectMany(HardwareTree)
                        .Where(h => h.HardwareType == HardwareType.Storage &&
                            h.Identifier.ToString().EndsWith(suffix, StringComparison.Ordinal)).ToArray();
                    return matches.Length == 1 ? PickTemperature(matches[0], new[] { "Composite Temperature", "Temperature" }) : null;
                }
                catch { return null; }
            }
        }

        private static int? GetTemperature(HardwareType type, string[]? preferredNames)
        {
            using var demand = Subscribe();
            if (demand == null) return null;
            lock (SensorGate)
            {
                var computer = GetComputer();
                if (computer == null) return null;
                try
                {
                    Refresh(computer, t => t == type);
                    return computer.Hardware.SelectMany(HardwareTree).Where(h => h.HardwareType == type)
                        .Select(h => PickTemperature(h, preferredNames)).Max();
                }
                catch
                {
                    return null;
                }
            }
        }

        // Δοκιμάζει κάθε προτιμώμενο όνομα ΜΕ ΤΗ ΣΕΙΡΑ (πρώτο match κερδίζει) πριν καταλήξει σε
        // "οποιοσδήποτε αισθητήρας θερμοκρασίας βρεθεί πρώτος" - αποφεύγει να πιάσει τυχαία έναν
        // ασήμαντο αισθητήρα (π.χ. VRM/SoC) όταν το προτιμώμενο όνομα δεν ταιριάζει στη
        // συγκεκριμένη ονοματολογία του κατασκευαστή (Intel vs AMD κ.λπ.).
        // ΔΙΟΡΘΩΣΗ (χρήστης ζήτησε: "θέλω λύση για τη θερμοκρασία της CPU οπωσδήποτε") - επιβεβαιώθηκε
        // ΖΩΝΤΑΝΑ σε αυτό το μηχάνημα (elevated test, IsHvciActive=True): η CPU temp επέστρεφε 0°C
        // αντί για null/"—". Αιτία: με μπλοκαρισμένη MSR πρόσβαση (VBS/HVCI) το LibreHardwareMonitorLib
        // εξακολουθεί να δημιουργεί sensor objects με "ονόματα-ταίριασμα" (π.χ. "Core Max") αλλά ΧΩΡΙΣ
        // πραγματική τιμή από το hardware - Value.HasValue=true, Value=0 (αντί για null). Το 0°C είναι
        // ΠΟΤΕ ρεαλιστικό για CPU/GPU/δίσκο υπό λειτουργία (ημιαγωγοί σε τάση αυτοθερμαίνονται πάντα
        // αισθητά πάνω από 0°C) - φιλτράρεται ως "καμία πραγματική τιμή" εδώ, αντί να εμφανίζεται ένα
        // παραπλανητικό ψεύτικο 0°C στον χρήστη.
        private static int? PickTemperature(IHardware hw, string[]? preferredNames)
        {
            if (FailedHardware.Contains(hw.Identifier.ToString())) return null;
            return SelectTemperature(hw.HardwareType, hw.Sensors.Where(sensor =>
                sensor.SensorType == SensorType.Temperature && sensor.Value.HasValue)
                .Select(sensor => (sensor.Name, (double)sensor.Value!.Value)), preferredNames);
        }

        internal static int? SelectTemperature(HardwareType type,
            System.Collections.Generic.IEnumerable<(string Name, double Value)> readings, string[]? preferredNames)
        {
            var sensors = readings.Where(s => IsValidTemperature(s.Value) &&
                !string.IsNullOrWhiteSpace(s.Name) && IsLiveTemperatureName(s.Name)).ToArray();
            if (sensors.Length == 0) return null;
            bool IsGpu = type is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel;
            bool Contains(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);
            bool Eligible(string name)
            {
                if (type == HardwareType.Cpu || IsGpu)
                    if (new[] { "VRM", "SoC", "Memory", "VRAM", "DIMM", "Board", "Ambient", "Liquid", "Coolant", "Power" }
                        .Any(part => Contains(name, part))) return false;
                return true;
            }
            sensors = sensors.Where(s => Eligible(s.Name)).ToArray();
            if (sensors.Length == 0) return null;
            if (preferredNames == null)
                return (int)Math.Round(sensors.Max(s => s.Value));

            bool Match(string name, string preferred)
            {
                var value = name.Trim();
                if (string.Equals(value, preferred, StringComparison.OrdinalIgnoreCase)) return true;
                if (type == HardwareType.Cpu)
                {
                    if (preferred is "Tdie" or "Tctl")
                        return Contains(value, "(" + preferred + ")") ||
                            Contains(value, "(Tctl/Tdie)") || Contains(value, "(Tdie/Tctl)");
                    if (preferred == "Core #")
                        return System.Text.RegularExpressions.Regex.IsMatch(value, @"\ACore #[0-9]+(?: \([^)]*\))?\z",
                            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    return value.StartsWith(preferred + " (", StringComparison.OrdinalIgnoreCase);
                }
                if (IsGpu) return value.StartsWith(preferred + " (", StringComparison.OrdinalIgnoreCase);
                // Storage fallback: prefer explicit composite or main sensor,
                // never a controller limit or unrelated temperature by substring.
                return value.StartsWith(preferred + " (", StringComparison.OrdinalIgnoreCase);
            }
            foreach (var name in preferredNames)
            {
                var matches = sensors.Where(sensor => Match(sensor.Name, name)).ToArray();
                if (matches.Length != 0) return (int)Math.Round(matches.Max(sensor => sensor.Value));
            }
            return null;
        }
    }
}
