using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class SystemView : UserControl
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        // Αυτές οι τέσσερις φορτώνονται αυτόματα ΞΑΝΑ σε κάθε constructor παρακάτω (LoadStartupAsync
        // κλπ.) - παραμένουν instance (ΟΧΙ static): ο χρήστης θέλει τη ΦΡΕΣΚΙΑ λίστα διεργασιών/
        // υπηρεσιών κάθε φορά που ανοίγει ξανά την καρτέλα Σύστημα, όχι μια παλιά στιγμιότυπη εικόνα.
        private ObservableCollection<ProcessRowVm> _processes = new();

        // ΔΙΟΡΘΩΣΗ (bug εντοπίστηκε - χρήστης ανέφερε: "τα αποτελέσματα των σαρώσεων χάνονται όταν
        // αλλάζω καρτέλα") - σε αντίθεση με τις παραπάνω 4 λίστες, η εύρεση μεγάλων/διπλότυπων αρχείων
        // είναι μια αργή, ρητά ζητημένη από τον χρήστη σάρωση - ΔΕΝ πρέπει να χάνεται σε κάθε αλλαγή
        // καρτέλας (βλ. MainWindow.ShowTabContent - κάθε επιστροφή δημιουργεί ΝΕΟ SystemView). Static
        // αντί για instance - ίδιο μοτίβο με το OptimizationView/BloatwareView.
        private static readonly ObservableCollection<StorageResultRow> _storage = new();
        private static string? s_storageStatusCache;

        public SystemView()
        {
            InitializeComponent();
            ListProcesses.ItemsSource = _processes;
            ListStorageResults.ItemsSource = _storage;
            BtnCopyDuplicatePaths.Content = LanguageService.T("Sys_DupCopyPaths");
            TxtKeepDuplicate.Text = LanguageService.T("Sys_DupKeep");
            TxtReviewDuplicate.Text = LanguageService.T("Sys_DupRenameCopy");
            BtnReviewDuplicate.Content = LanguageService.T("Sys_DupReviewAction");
            TxtReviewHelp.Text = LanguageService.T("Sys_DupReviewHelp");
            TxtDuplicateStatus.Text = LanguageService.T("Sys_DupReadOnly");

            if (s_storageStatusCache != null) TxtStorageStatus.Text = s_storageStatusCache;


            // ΝΕΟ v3.2.0 - τα κουμπιά Google Drive/Dropbox εμφανίζονται ΜΟΝΟ αν εντοπιστεί πραγματικά
            // εγκατεστημένος ο αντίστοιχος client (βλ. SystemService.FindGoogleDriveFolder/
            // FindDropboxFolder) - άσκοπο να δείχνει κουμπί για κάτι που ο χρήστης δεν έχει καν.
            Loaded += (_, _) =>
            {
                if (_viewLifetime != null) return;
                _viewLifetime = new System.Threading.CancellationTokenSource();
                // CompositeTabView removes unselected cards before Loaded.
                if (ListProcesses.IsVisible) _ = LoadProcessesAsync();
                if (ListMotherboard.IsVisible) _ = LoadMyDeviceAsync();
                if (ListInstalledFonts.IsVisible) _ = InitFontsSectionAsync(_viewLifetime.Token);
                if (BtnFindLarge.IsVisible) _ = DiscoverCloudFoldersAsync(_viewLifetime.Token);
            };
            Unloaded += (_, _) =>
            {
                var lifetime = _viewLifetime;
                _viewLifetime = null;
                if (lifetime != null) { lifetime.Cancel(); lifetime.Dispose(); }
                _processes.Clear();
                _hardwareSceneSnapshot = null;
                _hardwareSceneGpu = null;
                HardwareSceneHost.Content = null;
                // Never carry an old destructive preview into a new view lifetime.
                _diagnosticPreview = null;
                ListDiagnosticDumps.ItemsSource = null;
                ShowCleanupActivity(DiagnosticCleanupProgress, false);
                ShowCleanupActivity(ExtraCleanupProgress, false);
                BtnCleanDiagnosticDumps.IsEnabled = false;
                ListDuplicateGroups.ItemsSource = null;
                BtnCopyDuplicatePaths.IsEnabled = BtnReviewDuplicate.IsEnabled = false;
                ForgetReviewedCopy();
            };
        }

        // REQ-580-02 follow-up: μεταφέρθηκε εδώ από το Views/AppearanceSettingsWindow.xaml(.cs) -
        // ζωντανή προεπισκόπηση γραμματοσειρών (TxtFontPreviewText's Text bindάρεται απευθείας μέσω
        // ElementName σε κάθε γραμμή - καμία χειροκίνητη ανανέωση χρειάζεται σε κάθε πληκτρολόγηση).
        private async System.Threading.Tasks.Task InitFontsSectionAsync(System.Threading.CancellationToken token)
        {
            TxtFontPreviewText.Text = LanguageService.T("Appr_FontsDefaultPreviewText");
            ListSuggestedFonts.ItemsSource = FontSuggestionService.SuggestedFonts;
            try
            {
                // Only plain names cross threads; construct presentation objects on the UI.
                var names = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                    () => System.Threading.Tasks.Task.Run(() => System.Windows.Media.Fonts.SystemFontFamilies
                        .Select(f => f.Source).Distinct()
                        .OrderBy(name => name, System.StringComparer.OrdinalIgnoreCase).ToArray(), token), ct: token);
                if (token.IsCancellationRequested || !IsLoaded || !ListInstalledFonts.IsVisible) return;
                ListInstalledFonts.ItemsSource = names.Select(name => new InstalledFontRow(name, new FontFamily(name))).ToList();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Font inventory: " + ex.GetType().Name); }
        }

        private async System.Threading.Tasks.Task DiscoverCloudFoldersAsync(System.Threading.CancellationToken token)
        {
            try
            {
                var folders = await GearWinCore.RunAsync(CoreWork.Diagnostics,
                    () => System.Threading.Tasks.Task.Run(() =>
                    {
                        var google = SystemService.FindGoogleDriveFolder();
                        token.ThrowIfCancellationRequested();
                        return (Google: google, Dropbox: SystemService.FindDropboxFolder());
                    }, token), ct: token);
                if (token.IsCancellationRequested || !IsLoaded || !BtnFindLarge.IsVisible) return;
                BtnGoogleDrive.Visibility = folders.Google != null ? Visibility.Visible : Visibility.Collapsed;
                BtnDropbox.Visibility = folders.Dropbox != null ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Cloud discovery: " + ex.GetType().Name); }
        }

        private void BtnPreviewDownloadFont_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: SuggestedFont font })
                OptimizerWpf.Services.ShellLauncher.Open(font.Url);
        }

        // ΝΕΟ v3.3.0 - βλ. σχόλιο στο SystemView.xaml/MyDeviceService.cs. Μία φορά στην εκκίνηση -
        // το hardware δεν αλλάζει μέσα στη διάρκεια μιας συνεδρίας, καμία ανάγκη για refresh timer.
        // 6.5.3: το SetIdle είναι πλέον σε finally - αν η σάρωση WMI πετούσε εξαίρεση, ο "κύκλος" της γραμμής κατάστασης έμενε αιώνια.
        private async System.Threading.Tasks.Task LoadMyDeviceAsync()
        {
            if (_viewLifetime == null || _deviceLoading) return;
            _deviceLoading = true;
            var token = _viewLifetime.Token;
            using var busy = StatusService.BeginKeyScope("Sys_ScanningDevice", background: true);
            try { await LoadMyDeviceCoreAsync(token); }
            catch (System.OperationCanceledException) when (token.IsCancellationRequested) { busy.EndKey("Err_Cancelled"); }
            catch (System.Exception ex) { busy.EndParts(UserError.StatusParts(ex)); }
            finally { _deviceLoading = false; }
        }

        private DeviceSummary? _hardwareSceneSnapshot;
        private IReadOnlyList<GpuLiveReading>? _hardwareSceneGpu;

        private void HardwareScene_Expanded(object sender, RoutedEventArgs e)
        {
            if (ReferenceEquals(e.OriginalSource, HardwareSceneExpander)) UpdateHardwareScene();
        }

        private void HardwareScene_Collapsed(object sender, RoutedEventArgs e)
        {
            if (ReferenceEquals(e.OriginalSource, HardwareSceneExpander)) HardwareSceneHost.Content = null;
        }

        private void UpdateHardwareScene()
        {
            if (!HardwareSceneExpander.IsExpanded || _hardwareSceneSnapshot == null) return;
            if (HardwareSceneHost.Content is HardwareSnapshotScene existing && existing.IsSnapshot(_hardwareSceneSnapshot))
                existing.UpdateReadings(_hardwareSceneGpu);
            else HardwareSceneHost.Content = new HardwareSnapshotScene(_hardwareSceneSnapshot, _hardwareSceneGpu);
        }

        private bool _deviceLoading;
        private async System.Threading.Tasks.Task LoadMyDeviceCoreAsync(System.Threading.CancellationToken token)
        {
            // ΔΙΟΡΘΩΣΗ (ρητό αίτημα χρήστη: "όταν σαρώνει η εφαρμογή... η γραμμή κατάστασης δεν
            // εμφανίζει το κυκλάκι") - αυτή η μέθοδος κάνει πραγματικές, όχι-στιγμιαίες κλήσεις WMI
            // (Motherboard/CPU/OS/Drives/κ.λπ. - βλ. MyDeviceService.GetSummaryAsync) χωρίς να αγγίζει
            // καθόλου το StatusService, ασυνεπές με κάθε άλλη σάρωση της εφαρμογής.
            var d = await MyDeviceService.GetSummaryAsync(token);
            token.ThrowIfCancellationRequested();
            _hardwareSceneSnapshot = d;
            _hardwareSceneGpu = null;
            if (HardwareSceneExpander.IsExpanded) UpdateHardwareScene();
            var na = LanguageService.T("Sys_NotAvailable");
            string S(string? v) => string.IsNullOrWhiteSpace(v) ? na : v;

            var mb = d.Motherboard;
            ListMotherboard.ItemsSource = new[]
            {
                new InfoRow(LanguageService.T("Sys_MbSystem"), $"{S(mb.SystemManufacturer)} {S(mb.SystemModel)}"),
                new InfoRow(LanguageService.T("Sys_MbBoard"), $"{S(mb.BoardManufacturer)} {S(mb.BoardModel)}"),
                new InfoRow("UUID", S(mb.Uuid)),
                new InfoRow("BIOS", $"{S(mb.BiosVendor)}, {S(mb.BiosVersion)}"),
                new InfoRow(LanguageService.T("Sys_MbBiosDate"), S(mb.BiosDate)),
                new InfoRow("SMBIOS", S(mb.SmBiosVersion)),
                new InfoRow(LanguageService.T("Sys_MbSecureBoot"), mb.SecureBootEnabled ? LanguageService.T("Sys_Enabled") : LanguageService.T("Sys_Disabled")),
                new InfoRow(LanguageService.T("Sys_MbMemSlots"), $"{mb.MemorySlotsUsed}/{mb.MemorySlotsTotal}"),
                new InfoRow("TPM", S(mb.TpmStatus)),
            }.Concat(mb.Chipset.Select(c => new InfoRow("-", c))).ToList();

            // ΔΙΟΡΘΩΣΗ (roadmap "Τάση υγείας δίσκου") - το Health δεν είναι πια πάντα "Healthy" (βλ.
            // DriveTypeService.GetSmartHealthy) - μεταφρασμένο κείμενο + χρώμα ανά πραγματική κατάσταση.
            string HealthText(string h) => h switch
            {
                "Healthy" => LanguageService.T("Sys_DriveHealthy"),
                "Warning" => LanguageService.T("Sys_DriveWarning"),
                _ => LanguageService.T("Sys_DriveHealthUnknown"),
            };
            string HealthColor(string h) => h switch { "Healthy" => "#FF4CAF50", "Warning" => "#FFE53935", _ => "#FF9E9E9E" };

            ListDrivesInfo.ItemsSource = d.Drives.Select(dr => new DriveRow(
                $"{dr.Letter}: {(dr.Label == "(No label)" ? "" : dr.Label)}".Trim(), HealthText(dr.Health), HealthColor(dr.Health),
                $"{S(dr.Model)} | {dr.BusType} | {dr.FileSystem}",
                FormatReliability(dr.Reliability, LanguageService.T, na),
                $"{dr.FreeGb:0.#} GB {LanguageService.T("Sys_DrivesFreeOf")} {dr.TotalGb:0.#} GB",
                dr.TotalGb > 0 ? (dr.TotalGb - dr.FreeGb) / dr.TotalGb * 100 : 0)).ToList();

            // ΝΕΟ - roadmap "Τάση υγείας δίσκου" - στιγμιότυπο (το πολύ 1/ημέρα ανά δίσκο), εμφανίζεται
            // στην καρτέλα Υγεία & Συντήρηση (βλ. HealthView).
            DiskHealthHistoryService.RecordIfNeeded(d.Drives.Select(dr => (dr.Letter, dr.Health, dr.FreeGb, dr.TotalGb)));

            var os = d.Os;
            ListOsInfo.ItemsSource = new[]
            {
                new InfoRow(LanguageService.T("Sys_OsCaption"), $"{S(os.Caption)} ({S(os.Architecture)})"),
                new InfoRow(LanguageService.T("Sys_OsBuild"), $"{S(os.Version)} (Build {S(os.Build)})"),
                new InfoRow(LanguageService.T("Sys_OsComputerName"), S(os.ComputerName)),
                new InfoRow(LanguageService.T("Sys_OsWorkgroup"), S(os.Workgroup)),
                new InfoRow(LanguageService.T("Sys_OsUsers"), $"{os.UsersTotal} ({os.UsersEnabled} {LanguageService.T("Sys_OsEnabled")})"),
                new InfoRow(LanguageService.T("Sys_OsAdmins"), os.LocalAdmins >= 0 ? $"{os.LocalAdmins} {LanguageService.T("Sys_OsMembers")}" : na),
                new InfoRow(LanguageService.T("Sys_OsInstalled"), os.InstallDate?.ToString("yyyy-MM-dd") ?? na),
                new InfoRow(LanguageService.T("Sys_OsLastBoot"), os.LastBoot?.ToString("yyyy-MM-dd HH:mm") ?? na),
                new InfoRow(LanguageService.T("Sys_OsHotfix"), S(os.LatestHotfix)),
                new InfoRow(LanguageService.T("Sys_OsActivation"), S(os.Activation)),
                new InfoRow(LanguageService.T("Sys_OsSecureBoot"), os.SecureBoot ? LanguageService.T("Sys_Enabled") : LanguageService.T("Sys_Disabled")),
                new InfoRow("BitLocker (C:)", S(os.BitLocker)),
                new InfoRow("Defender", S(os.DefenderStatus)),
                new InfoRow(LanguageService.T("Sys_OsPendingReboot"), os.PendingReboot ? LanguageService.T("Sys_Yes") : LanguageService.T("Sys_No")),
                new InfoRow(LanguageService.T("Sys_OsLocale"), S(os.Locale)),
            };

            ListNetInfo.ItemsSource = d.NetworkAdapters.Count == 0
                ? new[] { new InfoRow(LanguageService.T("Sys_NetNone"), "") }
                : d.NetworkAdapters.SelectMany((a, i) => new[]
                {
                    new InfoRow($"#{i + 1}", $"{a.Name} - {(a.Connected ? LanguageService.T("Sys_Connected") : LanguageService.T("Sys_Disconnected"))}"),
                    new InfoRow(LanguageService.T("Sys_NetSpeed"), a.SpeedBps > 0 ? $"{a.SpeedBps / 1_000_000_000.0:0.#} Gbps" : na),
                    new InfoRow("IPv4", S(a.Ipv4)),
                    new InfoRow(LanguageService.T("Sys_NetGateway"), S(a.Gateway)),
                    new InfoRow("DNS", S(a.Dns)),
                    new InfoRow("MAC", S(a.Mac)),
                    new InfoRow(LanguageService.T("Sys_NetTraffic"), $"RX {a.BytesReceived / 1024.0 / 1024.0:0.#} MB / TX {a.BytesSent / 1024.0 / 1024.0:0.#} MB"),
                }).ToList();

            var cpu = d.Cpu;
            ListCpuInfo.ItemsSource = new[]
            {
                new InfoRow(LanguageService.T("Sys_CpuName"), S(cpu.Name)),
                new InfoRow(LanguageService.T("Sys_CpuVendor"), S(cpu.Vendor)),
                new InfoRow(LanguageService.T("Sys_CpuSocket"), S(cpu.Socket)),
                new InfoRow(LanguageService.T("Sys_CpuCores"), $"{cpu.Cores}C / {cpu.Threads}T"),
                new InfoRow(LanguageService.T("Sys_CpuClock"), $"{cpu.BaseClockMhz:0} / {cpu.MaxClockMhz:0} MHz"),
                new InfoRow("L2 / L3", $"{S(cpu.L2Cache)} / {S(cpu.L3Cache)}"),
                new InfoRow(LanguageService.T("Sys_CpuVirt"), cpu.VirtualizationFirmware ? LanguageService.T("Sys_Enabled") : LanguageService.T("Sys_Disabled")),
            };

            var bat = d.Battery;
            ListBatteryInfo.ItemsSource = bat.Present
                ? new[]
                {
                    new InfoRow(LanguageService.T("Sys_BatteryCharge"), $"{bat.ChargePercent}%"),
                    new InfoRow(LanguageService.T("Sys_BatteryStatus"), S(bat.Status)),
                    new InfoRow(LanguageService.T("Sys_BatteryPlan"), S(bat.PowerPlan)),
                }
                : new[]
                {
                    new InfoRow(LanguageService.T("Sys_BatteryStatus"), S(bat.Status)),
                    new InfoRow(LanguageService.T("Sys_BatteryPlan"), S(bat.PowerPlan)),
                };

            var ram = d.Ram;
            ListRamInfo.ItemsSource = new[]
            {
                new InfoRow(LanguageService.T("Sys_RamTotal"), ram.InventoryComplete ? $"{ram.TotalGb} GB" : na),
                new InfoRow(LanguageService.T("Sys_RamModules"), ram.InventoryComplete ? ram.Modules.Count.ToString() : na),
            }.Concat(ram.Modules.Select(m => new InfoRow(m.Location,
                $"{(m.CapacityBytes.HasValue ? $"{m.CapacityGb} GB" : na)}, {S(m.Type)}" +
                $" | {(LanguageService.T("Sys_RamRatedSpeed"))}: {(m.SpeedMhz > 0 ? $"{m.SpeedMhz:0} MHz" : na)}" +
                $" | {(LanguageService.T("Sys_RamConfiguredSpeed"))}: {(m.ConfiguredSpeed.HasValue ? $"{m.ConfiguredSpeed:0} MHz" : na)}" +
                (m.Manufacturer != null ? $" | {m.Manufacturer}" : "") +
                (m.Bank != null && m.Bank != m.Location ? $" | {m.Bank}" : "") +
                (m.PartNumber != null ? $" | {m.PartNumber}" : ""))))
                .Concat(new[] { new InfoRow(LanguageService.T("Sys_RamSensorSnapshot"),
                    ram.ThermalReadings.Count == 0 ? na : ram.ThermalReadings.Count.ToString()) })
                .Concat(ram.ThermalReadings.Select(sensor => new InfoRow(
                    $"{sensor.HardwareName} · {sensor.SensorName} [{sensor.HardwareId}]", $"{sensor.Celsius} °C")))
                .ToList();

            // ΝΕΟ - roadmap "Σήμανση ξεπερασμένων drivers" - απλή ηλικία-βασισμένη σημείωση (>18 μήνες
            // από το DriverDate) απευθείας στην κάρτα υλικού, όχι αυστηρή σύγκριση με "τελευταία
            // διαθέσιμη" έκδοση (αυτό το κάνει ήδη ο πολυ-πηγαίος Driver Updater στη Βελτιστοποίηση).
            ListGpuInfo.ItemsSource = d.Gpus.Count == 0
                ? new[] { new GpuRow(na, "") }
                : d.Gpus.Select(g =>
                {
                    var outdated = System.DateTime.TryParse(g.DriverDate, out var driverDate) &&
                                   (System.DateTime.Now - driverDate).TotalDays > 548;
                    return new GpuRow(g.Name,
                        $"{S(g.Vendor)} | VRAM: {(g.VramGb.HasValue ? $"{g.VramGb} GB" : na)} | {LanguageService.T("Sys_GpuDriver")}: {S(g.DriverVersion)} ({S(g.DriverDate)}) | {S(g.Status)}{(g.Resolution != null ? $" | {g.Resolution}" : "")}",
                        outdated, outdated ? LanguageService.T("Sys_GpuDriverOutdatedHint") : "");
                }).ToList();
            if (d.Gpus.Count > 0) _ = ShowLiveGpuAsync(d.Gpus, (List<GpuRow>)ListGpuInfo.ItemsSource, na, token);

            // ΝΕΟ - roadmap "Εξαγωγή Η Συσκευή Μου" - το ίδιο κείμενο που δείχνουν οι κάρτες παραπάνω,
            // μαζεμένο σε ένα απλό .txt (βλ. BtnExportDevice_Click) - καμία επανάληψη WMI queries.
            _deviceExportText =
                BuildExportSection(LanguageService.T("Sys_MbTitle"), (IReadOnlyList<InfoRow>)ListMotherboard.ItemsSource) +
                BuildExportSection(LanguageService.T("Sys_OsTitle"), (IReadOnlyList<InfoRow>)ListOsInfo.ItemsSource) +
                BuildExportSection(LanguageService.T("Sys_CpuTitle"), (IReadOnlyList<InfoRow>)ListCpuInfo.ItemsSource) +
                BuildExportSection(LanguageService.T("Sys_RamTitle"), (IReadOnlyList<InfoRow>)ListRamInfo.ItemsSource) +
                BuildExportSection(LanguageService.T("Sys_NetTitle"), (IReadOnlyList<InfoRow>)ListNetInfo.ItemsSource) +
                BuildExportSection(LanguageService.T("Sys_BatteryTitle"), (IReadOnlyList<InfoRow>)ListBatteryInfo.ItemsSource) +
                $"=== {LanguageService.T("Sys_DrivesTitle")} ===\n" +
                string.Join("\n\n", d.Drives.Select(dr => $"{dr.Letter}: {dr.Label} - {dr.Model} | {dr.BusType} | {dr.FileSystem} | {dr.FreeGb:0.#}/{dr.TotalGb:0.#} GB | {HealthText(dr.Health)}\n" + FormatReliability(dr.Reliability, LanguageService.T, na))) + "\n\n" +
                $"=== {LanguageService.T("Sys_GpuTitle")} ===\n" +
                string.Join("\n", d.Gpus.Select(g => $"{g.Name} - {S(g.Vendor)}, {LanguageService.T("Sys_GpuDriver")} {S(g.DriverVersion)}"));
        }

        // Added after the inventory is on screen: it needs two counter samples one second apart.
        private async System.Threading.Tasks.Task ShowLiveGpuAsync(IReadOnlyList<GpuFullInfo> gpus,
            List<GpuRow> rows, string na, System.Threading.CancellationToken token)
        {
            try
            {
                var live = await GpuAdapterService.ReadAsync(gpus.Select(g => (g.Name, g.PnpDeviceId)).ToArray(), token);
                if (token.IsCancellationRequested || !ReferenceEquals(ListGpuInfo.ItemsSource, rows) || live.Count != gpus.Count) return;
                if (ReferenceEquals(_hardwareSceneSnapshot?.Gpus, gpus))
                {
                    _hardwareSceneGpu = live;
                    if (HardwareSceneExpander.IsExpanded) UpdateHardwareScene();
                }
                ListGpuInfo.ItemsSource = rows.Select((row, i) => row with
                {
                    Details = row.Details + "\n" + (!live[i].Matched && live[i].TemperatureCelsius == null && live[i].Volts == null
                        ? LanguageService.T("Gpu_LiveUnmatched")
                        : string.Format(LanguageService.T("Gpu_Live"),
                            live[i].UsagePercent is int usage ? usage + "%" : na,
                            live[i].DedicatedUsedBytes is long used ? $"{used / 1073741824.0:0.0} GB" : na,
                            live[i].TemperatureCelsius is int celsius ? celsius + " °C" : na,
                            live[i].Volts is double volts ? $"{volts:0.000} V" : na)),
                }).ToList();
            }
            catch (System.OperationCanceledException) { }
            catch (System.Exception ex) { System.Diagnostics.Trace.TraceWarning("Live GPU readings: " + ex.Message); }
        }

        private static string BuildExportSection(string title, IReadOnlyList<InfoRow> rows) =>
            $"=== {title} ===\n" + string.Join("\n", rows.Select(r => $"{r.Label}: {r.Value}")) + "\n\n";

        private string _deviceExportText = "";

        // ΝΕΟ - βλ. σχόλιο στο MyDeviceService.ClearCache() και στο κουμπί στο SystemView.xaml -
        // ρητή διέξοδος για πραγματικά φρέσκια σάρωση, αφού η cache δεν ανιχνεύει μόνη της αλλαγές
        // υλικού που έγιναν εκτός εφαρμογής μέσα στο ίδιο session.
        private async void BtnRefreshDevice_Click(object sender, RoutedEventArgs e)
        {
            if (_deviceLoading || _viewLifetime == null) return;
            if (sender is Button button) button.IsEnabled = false;
            try { MyDeviceService.ClearCache(); await LoadMyDeviceAsync(); }
            finally { if (sender is Button b) b.IsEnabled = true; }
        }

        // ΔΙΟΡΘΩΣΗ - ρητό αίτημα χρήστη: "η εξαγωγή των πληροφοριών συστήματος να γίνεται σε αρχείο
        // PDF" (πριν ήταν απλό .txt) - βλ. PdfExportService (νέο). Ίδιο _deviceExportText περιεχόμενο
        // (ήδη σε "=== Τίτλος ===" format), απλά renders τώρα σε πραγματικό PDF αντί για Notepad.
        private void BtnExportDevice_Click(object sender, RoutedEventArgs e)
        {
            var path = System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory), "MyDevice_Export.pdf");
            try
            {
                PdfExportService.ExportTextReport(path, LanguageService.T("Sys_DeviceExportTitle"), _deviceExportText);
                OptimizerWpf.Services.ShellLauncher.Open(path);
            }
            catch (System.Exception ex)
            {
                ThemedMessageBox.Show($"{LanguageService.T("Sys_ExportFailedPrefix")}{UserError.Text(ex)}", LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private record InfoRow(string Label, string Value);
        internal static string FormatReliability(StorageTemperatureService.ReliabilityReading? reading, bool greek, string unavailable) =>
            FormatReliability(reading, key => LanguageService.AllTranslations[greek ? "el" : "en"][key], unavailable);

        internal static string FormatReliability(StorageTemperatureService.ReliabilityReading? reading, System.Func<string, string> translate, string unavailable)
        {
            if (reading == null) return translate("Sys_ReliabilityCounters") + ": " + unavailable;
            string Number(ulong? value) => value?.ToString("N0") ?? unavailable;
            string Temperature(int? value) => value.HasValue ? $"{value.Value} °C" : unavailable;
            string Wear(int? value) => value.HasValue ? $"{value.Value}%" : unavailable;
            if (reading.IsNvmeLog)
                return "NVMe SMART / Health Log\n" +
                    translate("Sys_ReliabilityTemperature") + ": " + Temperature(reading.Temperature) + " · " +
                    translate("Sys_ReliabilityEnduranceUsed") + ": " +
                    (reading.WearPercent == 255 ? "≥255%" : Wear(reading.WearPercent)) + "\n" +
                    translate("Sys_ReliabilityPowerOnHours") + ": " + Number(reading.PowerOnHours) + " · " +
                    translate("Sys_ReliabilityAvailableSpare") + ": " + Wear(reading.AvailableSpare) + "\n" +
                    translate("Sys_ReliabilityMediaErrors") + ": " + Number(reading.MediaErrors) + " · " +
                    translate("Sys_ReliabilityUnsafeShutdowns") + ": " + Number(reading.UnsafeShutdowns) + "\n" +
                    translate("Sys_ReliabilityCriticalWarnings") + ": " +
                    (reading.CriticalWarning is byte warning ? $"0x{warning:X2}" : unavailable);
            return translate("Sys_ReliabilityWindowsCounters") + "\n" +
                translate("Sys_ReliabilityTemperature") + ": " + Temperature(reading.Temperature) + " · " +
                translate("Sys_ReliabilityWear") + ": " + Wear(reading.WearPercent) + "\n" +
                translate("Sys_ReliabilityPowerOnHours") + ": " + Number(reading.PowerOnHours) + "\n" +
                translate("Sys_ReliabilityUncorrectedErrors") + ": " +
                Number(reading.ReadErrorsUncorrected) + " / " + Number(reading.WriteErrorsUncorrected);
        }

        private record DriveRow(string Header, string Health, string HealthColor, string Details, string ReliabilityDetails, string SpaceLine, double UsedPercent);
        private record GpuRow(string Name, string Details, bool IsOutdated = false, string OutdatedHint = "");

        // ΝΕΟ - roadmap "Ιστορικό χρήσης πόρων" - κάθε ανανέωση καταγράφει ένα δείγμα μνήμης ανά
        // διεργασία (βλ. ProcessHistoryService), ώστε το sparkline να χτίζεται σταδιακά όσο ο χρήστης
        // ξαναεπισκέπτεται/ανανεώνει την καρτέλα, χωρίς φόντο-timer (ίδιο πνεύμα "ελαφρύτερη εφαρμογή").
        private bool _processLoading;
        private System.Threading.CancellationTokenSource? _viewLifetime;

        private async System.Threading.Tasks.Task LoadProcessesAsync()
        {
            if (_processLoading || _viewLifetime == null) return;
            _processLoading = true;
            var token = _viewLifetime.Token;
            try
            {
                var snapshot = await SystemService.LoadProcessesAsync().WaitAsync(token);
                if (token.IsCancellationRequested) return;
                IncidentObservationHistory.RecordProcesses(snapshot);
                var rows = new List<ProcessRowVm>(snapshot.Count);
                foreach (var p in snapshot)
                {
                    ProcessHistoryService.RecordSample(p.Name, p.WorkingSetMb);
                    rows.Add(new ProcessRowVm(p));
                }
                _processes = new ObservableCollection<ProcessRowVm>(rows);
                ListProcesses.ItemsSource = _processes;
            }
            catch (System.OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (System.Exception ex) { StatusService.ReportBackgroundParts(UserError.StatusParts(ex)); }
            finally { _processLoading = false; }
        }

        private async void BtnRefreshProcesses_Click(object sender, RoutedEventArgs e) => await LoadProcessesAsync();

        private async void BtnFreeMemory_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Sys_FreeMemoryConfirm"), LanguageService.T("Sys_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
            using var busy = StatusService.BeginKeyScope("Sys_FreeingMemory");
            try
            {
                var result = await MemoryCleanerService.CleanAsync();
                var parts = MemoryCleanerService.DescribeParts(result);
                busy.EndParts(parts);
                await LoadProcessesAsync();
                if (IsLoaded) ThemedMessageBox.Show(StatusService.RenderParts(parts),
                    LanguageService.T("Sys_ConfirmTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { busy.EndParts(UserError.StatusParts(ex)); if (IsLoaded) ThemedMessageBox.Show(UserError.Text(ex), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private async void BtnKillProcess_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: ProcessRowVm row } button || !row.CanKill) return;
            if (ThemedMessageBox.Show($"{LanguageService.T("Sys_KillConfirmPrefix")}{row.Row.Name}{LanguageService.T("Sys_KillConfirmMid")}{row.Row.Pid}{LanguageService.T("Sys_KillConfirmSuffix")}",
                    LanguageService.T("Sys_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            // ΔΙΟΡΘΩΣΗ (εξονυχιστικός έλεγχος εντόπισε): σιωπηλό no-op σε αποτυχία.
            button.IsEnabled = false;
            bool terminated = false;
            try { terminated = await System.Threading.Tasks.Task.Run(() => SystemService.TerminateObservedProcess(row.Row)); }
            finally { button.IsEnabled = true; }
            await LoadProcessesAsync();
            if (!terminated && IsLoaded) ThemedMessageBox.Show($"{LanguageService.T("Sys_KillFailedPrefix")}{row.Row.Name}{LanguageService.T("Sys_KillConfirmMid")}{row.Row.Pid}{LanguageService.T("Sys_KillFailedSuffix")}", LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private System.Threading.CancellationTokenSource? _duplicateScan;
        private bool _duplicateReviewBusy;

        private void BtnCancelDuplicates_Click(object sender, RoutedEventArgs e) => _duplicateScan?.Cancel();

        private async void BtnFindDuplicates_Click(object sender, RoutedEventArgs e)
        {
            if (_duplicateScan != null || _duplicateReviewBusy || _viewLifetime == null || !IsLoaded) return;
            var picker = new Microsoft.Win32.OpenFolderDialog { Multiselect = false,
                Title = LanguageService.T("Advanced_ChooseFolder") };
            var lifetime = _viewLifetime;
            if (picker.ShowDialog() != true || !IsLoaded ||
                !ReferenceEquals(_viewLifetime, lifetime) || _duplicateScan != null || _duplicateReviewBusy) return;
            using var cancel = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            _duplicateScan = cancel;
            ListDuplicateGroups.ItemsSource = null;
            BtnCopyDuplicatePaths.IsEnabled = false;
            BtnReviewDuplicate.IsEnabled = false;
            ForgetReviewedCopy();
            BtnFindDuplicates.IsEnabled = false;
            BtnCancelDuplicates.IsEnabled = true;
            TxtDuplicateStatus.Text = LanguageService.T("Sys_SearchingDuplicates");
            using var busy = StatusService.BeginKeyScope("Sys_SearchingDuplicates");
            try
            {
                var progress = new Progress<int>(count =>
                {
                    if (!cancel.IsCancellationRequested && ReferenceEquals(_duplicateScan, cancel) && ReferenceEquals(_viewLifetime, lifetime) && IsLoaded)
                        TxtDuplicateStatus.Text = string.Format(LanguageService.T("Sys_DupProgress"), count);
                });
                var result = await DuplicateFileService.ScanFolderDetailedAsync(picker.FolderName, progress, cancel.Token);
                if (!IsLoaded || !ReferenceEquals(_viewLifetime, lifetime)) { busy.EndKey("Sys_DupCanceled"); return; }
                if (cancel.IsCancellationRequested)
                {
                    busy.EndKey("Sys_DupCanceled");
                    TxtDuplicateStatus.Text = LanguageService.T("Sys_DupCanceled");
                    return;
                }
                // Keep the visual tree bounded; retain no hidden duplicate
                // list across navigation. Nothing is selected for deletion.
                var groups = result.Groups.Take(200).Select(group => new DuplicateGroupVm(group)).ToArray();
                ListDuplicateGroups.ItemsSource = groups;
                BtnCopyDuplicatePaths.IsEnabled = groups.Length > 0;
                BtnReviewDuplicate.IsEnabled = groups.Length > 0;
                TxtDuplicateStatus.Text = string.Format(LanguageService.T("Sys_DupSummary"), result.Groups.Count, result.ObservedFiles);
                if (result.Incomplete)
                    TxtDuplicateStatus.Text += " " + LanguageService.T("Sys_DupPartial");
                if (result.LimitReached)
                    TxtDuplicateStatus.Text += " " + LanguageService.T("Sys_DupLimit");
                if (result.Incomplete || result.LimitReached)
                {
                    var partial = new List<StatusService.Part>();
                    if (result.Incomplete) partial.Add(StatusService.Part.Key("Sys_DupPartial"));
                    if (result.LimitReached) { partial.Add(StatusService.Part.Literal(" ")); partial.Add(StatusService.Part.Key("Sys_DupLimit")); }
                    busy.EndParts(partial);
                }
                else busy.EndFormat("Sys_DupSummary", result.Groups.Count.ToString("N0"), result.ObservedFiles.ToString("N0"));
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                busy.EndKey("Sys_DupCanceled");
                if (IsLoaded && ReferenceEquals(_viewLifetime, lifetime))
                    TxtDuplicateStatus.Text = LanguageService.T("Sys_DupCanceled");
            }
            catch (Exception ex)
            {
                busy.EndParts(UserError.StatusParts(ex));
                if (IsLoaded && ReferenceEquals(_viewLifetime, lifetime)) TxtDuplicateStatus.Text = UserError.Text(ex);
            }
            finally
            {
                _duplicateScan = null;
                BtnFindDuplicates.IsEnabled = true;
                BtnCancelDuplicates.IsEnabled = false;
            }
        }

        private void BtnCopyDuplicatePaths_Click(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded || _viewLifetime == null || _duplicateReviewBusy || _duplicateScan != null ||
                ListDuplicateGroups.SelectedItem is not DuplicateGroupVm group) return;
            try
            {
                Clipboard.SetText(string.Join(Environment.NewLine, group.Files.Select(f => f.Path)));
                TxtDuplicateStatus.Text = LanguageService.T("Sys_DupCopied");
            }
            catch (Exception ex) { TxtDuplicateStatus.Text = UserError.Text(ex); }
        }

        private (DuplicateGroup Group, string Keep, string Original, string Reviewed)? _reviewedCopy;

        private void ForgetReviewedCopy()
        {
            _reviewedCopy = null;
            BtnRecycleReviewed.IsEnabled = false;
        }

        private async void BtnRecycleReviewed_Click(object sender, RoutedEventArgs e)
        {
            if (_duplicateReviewBusy || _duplicateScan != null || _viewLifetime == null || _reviewedCopy is not { } copy) return;
            var lifetime = _viewLifetime;
            if (ThemedMessageBox.Show(string.Format(LanguageService.T("Sys_DupKeepPath"), copy.Keep) + "\n\n" +
                string.Format(LanguageService.T("Sys_DupRecycleConfirm"), copy.Reviewed),
                LanguageService.T("Advanced_DuplicateFinder"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (!IsLoaded || !ReferenceEquals(_viewLifetime, lifetime) || _duplicateReviewBusy || _reviewedCopy != copy) return;
            _duplicateReviewBusy = true;
            ForgetReviewedCopy();
            BtnFindDuplicates.IsEnabled = false;
            using var busy = StatusService.BeginKeyScope("Sys_DupVerifying");
            try
            {
                bool done = await DuplicateFileService.RecycleReviewedAsync(copy.Group, copy.Keep, copy.Original, copy.Reviewed, lifetime.Token);
                if (IsLoaded && ReferenceEquals(_viewLifetime, lifetime))
                    TxtDuplicateStatus.Text = string.Format(LanguageService.T(done ? "Sys_DupRecycled" : "Sys_DupRecycleFailed"), copy.Reviewed);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (IsLoaded && ReferenceEquals(_viewLifetime, lifetime)) TxtDuplicateStatus.Text = UserError.Text(ex);
            }
            finally
            {
                _duplicateReviewBusy = false;
                BtnFindDuplicates.IsEnabled = true;
            }
        }

        private async void BtnReviewDuplicate_Click(object sender, RoutedEventArgs e)
        {
            if (_duplicateReviewBusy || _duplicateScan != null || _viewLifetime == null ||
                ListDuplicateGroups.SelectedItem is not DuplicateGroupVm group ||
                CmbKeepDuplicate.SelectedItem is not DuplicateFileRow keep ||
                CmbReviewDuplicate.SelectedItem is not DuplicateFileRow target) return;
            if (string.Equals(keep.Path, target.Path, StringComparison.OrdinalIgnoreCase))
            {
                TxtDuplicateStatus.Text = LanguageService.T("Sys_DupDifferent");
                return;
            }
            var lifetime = _viewLifetime;
            string destination = DuplicateFileService.ReviewDestination(target.Path);
            if (ThemedMessageBox.Show(string.Format(LanguageService.T("Sys_DupKeepPath"), keep.Path) +
                "\n" + string.Format(LanguageService.T("Sys_DupRenamePath"), target.Path) + "\n→ " + destination +
                "\n\n" + LanguageService.T("Sys_DuplicateRenameWarning"),
                LanguageService.T("Advanced_DuplicateFinder"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (!IsLoaded || !ReferenceEquals(_viewLifetime, lifetime) || _duplicateReviewBusy ||
                _duplicateScan != null || !ReferenceEquals(ListDuplicateGroups.SelectedItem, group) ||
                !ReferenceEquals(CmbKeepDuplicate.SelectedItem, keep) ||
                !ReferenceEquals(CmbReviewDuplicate.SelectedItem, target)) return;
            _duplicateReviewBusy = true;
            var token = lifetime.Token;
            BtnFindDuplicates.IsEnabled = BtnReviewDuplicate.IsEnabled = BtnCopyDuplicatePaths.IsEnabled = false;
            using var busy = StatusService.BeginKeyScope("Sys_DupVerifying");
            try
            {
                var outcome = await DuplicateFileService.MoveForReviewAsync(group.Group, keep.Path, target.Path, destination, token);
                if (!IsLoaded || !ReferenceEquals(_viewLifetime, lifetime)) return;
                TxtDuplicateStatus.Text = outcome switch
                {
                    DuplicateFileService.ReviewOutcome.Renamed => string.Format(LanguageService.T("Sys_DupRenamed"), destination),
                    DuplicateFileService.ReviewOutcome.RenameUnconfirmed => string.Format(LanguageService.T("Sys_DupUnconfirmed"), destination),
                    _ => LanguageService.T("Sys_DupRejected")
                };
                if (outcome == DuplicateFileService.ReviewOutcome.Renamed)
                {
                    _reviewedCopy = (group.Group, keep.Path, target.Path, destination);
                    BtnRecycleReviewed.IsEnabled = true;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                if (IsLoaded && ReferenceEquals(_viewLifetime, lifetime))
                    TxtDuplicateStatus.Text = LanguageService.T("Sys_DupReviewCanceled");
            }
            catch (Exception ex)
            {
                if (IsLoaded && ReferenceEquals(_viewLifetime, lifetime)) TxtDuplicateStatus.Text = UserError.Text(ex);
            }
            finally
            {
                // Invalidate all old group evidence after an attempted action.
                ListDuplicateGroups.ItemsSource = null;
                BtnCopyDuplicatePaths.IsEnabled = BtnReviewDuplicate.IsEnabled = false;
                _duplicateReviewBusy = false;
                BtnFindDuplicates.IsEnabled = true;
            }
        }

        private QuickCleanService.DiagnosticPreview? _diagnosticPreview;
        private bool _diagnosticBusy;

        // The underlying scan does not report a reliable denominator. Show activity, never a fabricated percentage.
        private static void ShowCleanupActivity(ProgressBar bar, bool active)
        {
            var animate = active && SystemParameters.ClientAreaAnimation;
            bar.IsIndeterminate = animate;
            bar.Visibility = animate ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void BtnScanDiagnosticDumps_Click(object sender, RoutedEventArgs e)
        {
            if (_diagnosticBusy || _viewLifetime == null || !IsLoaded) return;
            _diagnosticBusy = true;
            _diagnosticPreview = null;
            ListDiagnosticDumps.ItemsSource = null;
            BtnScanDiagnosticDumps.IsEnabled = BtnCleanDiagnosticDumps.IsEnabled = false;
            var lifetime = _viewLifetime;
            var ct = lifetime.Token;
            using var busy = StatusService.BeginKeyScope("Sys_DiagnosticScanning");
            TxtDiagnosticStatus.Text = LanguageService.T("Sys_DiagnosticScanning");
            ShowCleanupActivity(DiagnosticCleanupProgress, true);
            try
            {
                var preview = await QuickCleanService.ScanDiagnosticDumpsAsync(ct);
                if (!IsLoaded || !ReferenceEquals(_viewLifetime, lifetime) || ct.IsCancellationRequested) return;
                _diagnosticPreview = preview;
                ListDiagnosticDumps.ItemsSource = preview.Files;
                TxtDiagnosticStatus.Text = string.Format(LanguageService.T("Sys_DiagnosticPreviewSummary"),
                    preview.Files.Count, QuickCleanService.FormatSize(preview.Bytes));
                if (preview.Incomplete)
                    TxtDiagnosticStatus.Text += LanguageService.T("Sys_DiagnosticIncomplete");
                BtnCleanDiagnosticDumps.IsEnabled = !preview.Incomplete && preview.Files.Count > 0;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (IsLoaded && ReferenceEquals(_viewLifetime, lifetime)) TxtDiagnosticStatus.Text = UserError.Text(ex);
            }
            finally { ShowCleanupActivity(DiagnosticCleanupProgress, false); _diagnosticBusy = false; BtnScanDiagnosticDumps.IsEnabled = true; }
        }

        private async void BtnCleanDiagnosticDumps_Click(object sender, RoutedEventArgs e)
        {
            if (_diagnosticBusy || !IsLoaded || _viewLifetime == null ||
                _diagnosticPreview is not { Incomplete: false } preview || preview.Files.Count == 0) return;
            var lifetime = _viewLifetime;
            if (ThemedMessageBox.Show(string.Format(LanguageService.T("Sys_DiagnosticDeleteConfirm"),
                preview.Files.Count, QuickCleanService.FormatSize(preview.Bytes)), LanguageService.T("Sys_DiagnosticCleanupTitle"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            // A modal dialog can pump WPF messages; consent is only valid for this live preview.
            if (!IsLoaded || !ReferenceEquals(_viewLifetime, lifetime) ||
                !ReferenceEquals(_diagnosticPreview, preview) || _diagnosticBusy) return;
            _diagnosticPreview = null;
            _diagnosticBusy = true;
            BtnScanDiagnosticDumps.IsEnabled = BtnCleanDiagnosticDumps.IsEnabled = false;
            using var busy = StatusService.BeginKeyScope("Sys_DiagnosticCleaning");
            TxtDiagnosticStatus.Text = LanguageService.T("Sys_DiagnosticCleaning");
            ShowCleanupActivity(DiagnosticCleanupProgress, true);
            try
            {
                var removed = await QuickCleanService.CleanDiagnosticDumpsAsync(preview);
                if (IsLoaded && ReferenceEquals(_viewLifetime, lifetime))
                    TxtDiagnosticStatus.Text = string.Format(LanguageService.T("Sys_DiagnosticRemovedSummary"),
                        QuickCleanService.FormatSize(removed));
            }
            catch (Exception ex)
            {
                if (IsLoaded && ReferenceEquals(_viewLifetime, lifetime)) TxtDiagnosticStatus.Text = UserError.Text(ex);
            }
            finally
            {
                ListDiagnosticDumps.ItemsSource = null;
                ShowCleanupActivity(DiagnosticCleanupProgress, false);
                _diagnosticBusy = false;
                BtnScanDiagnosticDumps.IsEnabled = true;
            }
        }

        private bool _extraCleanBusy;

        // A user-picked rule file: preview, show the folders, then delete exactly the reviewed files.
        private async void BtnRuleFile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Winapp2 (*.ini)|*.ini" };
            if (dialog.ShowDialog() != true) return;
            await RunExtraCleanAsync(async (ct, activity) =>
            {
                var rules = await Task.Run(() => ExternalCleanupRules.Load(dialog.FileName), ct);
                var preview = await QuickCleanService.ScanExternalAsync(rules.Rules, ct);
                ct.ThrowIfCancellationRequested();
                TxtExtraCleanStatus.Text = string.Format(LanguageService.T("Sys_RulePreview"),
                    rules.Rules.Count, rules.Rejected, preview.Files.Count, QuickCleanService.FormatSize(preview.Bytes));
                if (preview.Incomplete) TxtExtraCleanStatus.Text += LanguageService.T("Sys_DiagnosticIncomplete");
                if (preview.Incomplete) { activity.EndKey("Sys_DiagnosticIncomplete"); return; }
                if (preview.Files.Count == 0)
                {
                    activity.EndFormat("Sys_RulePreview", rules.Rules.Count.ToString(), rules.Rejected.ToString(), "0", QuickCleanService.FormatSize(preview.Bytes));
                    return;
                }
                ct.ThrowIfCancellationRequested();
                var folders = string.Join("\n", preview.Parts.Select(p => p.Rule.Root + "  [" + p.Rule.Pattern + "]").Distinct().Take(15));
                if (ThemedMessageBox.Show(string.Format(LanguageService.T("Sys_RuleConfirm"), preview.Files.Count,
                        QuickCleanService.FormatSize(preview.Bytes)) + "\n\n" + folders,
                        LanguageService.T("Sys_RuleFile"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                { activity.EndKey("Err_Cancelled"); return; }
                ct.ThrowIfCancellationRequested();
                TxtExtraCleanStatus.Text = LanguageService.T("Sys_DiagnosticCleaning");
                var removed = await QuickCleanService.CleanExternalAsync(preview);
                activity.EndFormat("Sys_DiagnosticRemovedSummary", QuickCleanService.FormatSize(removed));
                TxtExtraCleanStatus.Text = string.Format(LanguageService.T("Sys_DiagnosticRemovedSummary"), QuickCleanService.FormatSize(removed));
            });
        }

        private async void BtnCompactDatabases_Click(object sender, RoutedEventArgs e) => await RunExtraCleanAsync(async (ct, activity) =>
        {
            var databases = await BrowserDatabaseService.ScanAsync(ct);
            ct.ThrowIfCancellationRequested();
            if (databases.Count == 0) { activity.EndKey("Sys_DbNone"); TxtExtraCleanStatus.Text = LanguageService.T("Sys_DbNone"); return; }
            ct.ThrowIfCancellationRequested();
            if (ThemedMessageBox.Show(string.Format(LanguageService.T("Sys_DbConfirm"), databases.Count,
                    string.Join(", ", databases.Select(d => d.Browser).Distinct()), QuickCleanService.FormatSize(databases.Sum(d => d.Bytes))),
                    LanguageService.T("Sys_DbCompact"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            { activity.EndKey("Err_Cancelled"); return; }
            ct.ThrowIfCancellationRequested();
            TxtExtraCleanStatus.Text = LanguageService.T("Sys_DbCompact");
            var result = await BrowserDatabaseService.CompactAllAsync(databases);
            activity.EndFormat("Sys_DbDone", result.Compacted.ToString(), QuickCleanService.FormatSize(result.Saved), result.InUse.ToString(), result.Unsupported.ToString());
            TxtExtraCleanStatus.Text = string.Format(LanguageService.T("Sys_DbDone"), result.Compacted,
                QuickCleanService.FormatSize(result.Saved), result.InUse, result.Unsupported);
        });

        private async Task RunExtraCleanAsync(System.Func<System.Threading.CancellationToken, StatusService.Scope, Task> run)
        {
            if (_extraCleanBusy || _viewLifetime == null || !IsLoaded) return;
            _extraCleanBusy = true;
            BtnRuleFile.IsEnabled = BtnCompactDatabases.IsEnabled = false;
            var ct = _viewLifetime.Token;
            using var busy = StatusService.BeginKeyScope("Sys_DiagnosticScanning");
            TxtExtraCleanStatus.Text = LanguageService.T("Sys_DiagnosticScanning");
            ShowCleanupActivity(ExtraCleanupProgress, true);
            try { await run(ct, busy); }
            catch (System.OperationCanceledException) when (ct.IsCancellationRequested) { busy.EndKey("Err_Cancelled"); }
            catch (System.Exception ex) { busy.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtExtraCleanStatus.Text = UserError.Text(ex); }
            finally
            {
                ShowCleanupActivity(ExtraCleanupProgress, false);
                _extraCleanBusy = false;
                BtnRuleFile.IsEnabled = BtnCompactDatabases.IsEnabled = true;
            }
        }

        private async void BtnFindLarge_Click(object sender, RoutedEventArgs e)
        {
            TxtStorageStatus.Text = LanguageService.T("Sys_SearchingLargeFiles");
            using var activity = StatusService.BeginKeyScope("Sys_SearchingLargeFiles");
            _storage.Clear();
            try
            {
                var results = await SystemService.FindLargeFilesAsync();
                var parts = new[] { StatusService.Part.Key("Sys_FoundPrefix"), StatusService.Part.Literal(results.Count.ToString()), StatusService.Part.Key("Sys_LargeFilesSuffix") };
                activity.EndParts(parts);
                foreach (var r in results) _storage.Add(new StorageResultRow(r.Path, r.SizeMb, r.LastWriteTime));
                TxtStorageStatus.Text = StatusService.RenderParts(parts);
                s_storageStatusCache = TxtStorageStatus.Text;
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex, "Opt_ScanFailed"));
                if (IsLoaded) TxtStorageStatus.Text = UserError.Text(ex);
            }
        }

        private void BtnHealthTimeline_Click(object sender, RoutedEventArgs e) =>
            new HealthTimelineWindow { Owner = Window.GetWindow(this) }.ShowDialog();

        private async void BtnOneDrive_Click(object sender, RoutedEventArgs e)
        {
            if (ThemedMessageBox.Show(LanguageService.T("Sys_OneDriveConfirm"),
                    LanguageService.T("Sys_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
            using var activity = StatusService.BeginKeyScope("Sys_OneDriveFreeing");
            try
            {
                var ok = await SystemService.OneDriveFreeUpSpaceAsync();
                var key = ok ? "Sys_Completed" : "Sys_OneDriveNotFound";
                activity.EndKey(key);
                TxtStorageStatus.Text = LanguageService.T(key);
                s_storageStatusCache = TxtStorageStatus.Text;
            }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtStorageStatus.Text = UserError.Text(ex); }
        }

        // ΝΕΑ v3.2.0 - βλ. σχόλιο στο SystemService.cs's FindDuplicatesInFolderAsync/
        // FindGoogleDriveFolder/FindDropboxFolder: εύρεση μεγάλων αρχείων ΜΕΣΑ στον τοπικό φάκελο
        // συγχρονισμού, ίδια λίστα αποτελεσμάτων (ListStorageResults) με τα Εύρεση Διπλότυπων/Μεγάλων.
        private async void BtnGoogleDrive_Click(object sender, RoutedEventArgs e)
        {
            var folder = SystemService.FindGoogleDriveFolder();
            if (folder == null) { StatusService.ReportKey("Sys_CloudNotFound"); TxtStorageStatus.Text = LanguageService.T("Sys_CloudNotFound"); return; }
            TxtStorageStatus.Text = LanguageService.T("Sys_SearchingLargeFiles");
            using var activity = StatusService.BeginKeyScope("Sys_SearchingLargeFiles");
            _storage.Clear();
            try
            {
                var results = await SystemService.FindLargeFilesInFolderAsync(folder);
                var parts = new[] { StatusService.Part.Key("Sys_FoundPrefix"), StatusService.Part.Literal(results.Count.ToString()), StatusService.Part.Key("Sys_LargeFilesSuffix") };
                activity.EndParts(parts);
                foreach (var r in results) _storage.Add(new StorageResultRow(r.Path, r.SizeMb, r.LastWriteTime));
                TxtStorageStatus.Text = StatusService.RenderParts(parts);
                s_storageStatusCache = TxtStorageStatus.Text;
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex, "Opt_ScanFailed"));
                if (IsLoaded) TxtStorageStatus.Text = UserError.Text(ex);
            }
        }

        private async void BtnDropbox_Click(object sender, RoutedEventArgs e)
        {
            var folder = SystemService.FindDropboxFolder();
            if (folder == null) { StatusService.ReportKey("Sys_CloudNotFound"); TxtStorageStatus.Text = LanguageService.T("Sys_CloudNotFound"); return; }
            TxtStorageStatus.Text = LanguageService.T("Sys_SearchingLargeFiles");
            using var activity = StatusService.BeginKeyScope("Sys_SearchingLargeFiles");
            _storage.Clear();
            try
            {
                var results = await SystemService.FindLargeFilesInFolderAsync(folder);
                var parts = new[] { StatusService.Part.Key("Sys_FoundPrefix"), StatusService.Part.Literal(results.Count.ToString()), StatusService.Part.Key("Sys_LargeFilesSuffix") };
                activity.EndParts(parts);
                foreach (var r in results) _storage.Add(new StorageResultRow(r.Path, r.SizeMb, r.LastWriteTime));
                TxtStorageStatus.Text = StatusService.RenderParts(parts);
                s_storageStatusCache = TxtStorageStatus.Text;
            }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex, "Opt_ScanFailed"));
                if (IsLoaded) TxtStorageStatus.Text = UserError.Text(ex);
            }
        }

        private void BtnRecycleFile_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: StorageResultRow row } button) return;
            if (ThemedMessageBox.Show($"{LanguageService.T("Sys_RecycleConfirmPrefix")}{row.Path};", LanguageService.T("Sys_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (SystemService.SendToRecycleBin(row.Path)) _storage.Remove(row);
        }

        // ΝΕΟ - roadmap "Ασφαλής καταστροφέας αρχείων" - μόνιμη διαγραφή με επικάλυψη αντί για απλή
        // μετακίνηση στον Κάδο Ανακύκλωσης, για ευαίσθητα αρχεία. Ρητή, έντονη προειδοποίηση πριν
        // (μη αναστρέψιμη ενέργεια, ΚΑΙ η επικάλυψη δεν είναι εγγυημένη σε SSD/NVMe).
        private async void BtnShredFile_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: StorageResultRow row } button) return;
            if (ThemedMessageBox.Show($"{LanguageService.T("Sys_ShredConfirmPrefix")}{row.Path}{LanguageService.T("Sys_ShredConfirmSuffix")}",
                    LanguageService.T("Sys_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

            button.IsEnabled = false;
            using var busy = StatusService.BeginPartsScope(StatusService.Part.Key("Sys_Shredding"), StatusService.Part.Literal(row.Path), StatusService.Part.Literal("..."));
            try
            {
                var outcome = await FileShredderService.ShredDetailedAsync(row.Path);
                if (outcome == FileShredderService.ShredOutcome.Removed)
                {
                    _storage.Remove(row);
                    busy.EndParts(new[] { StatusService.Part.Key("Sys_ShredButton"), StatusService.Part.Key("Health_ToolCompletedSuffix") });
                    return;
                }
                string key = outcome switch
                {
                    FileShredderService.ShredOutcome.ContentsPossiblyChanged => "Sys_ShredContentsChanged",
                    FileShredderService.ShredOutcome.RemovalUnconfirmed => "Sys_ShredRemovalUnconfirmed",
                    _ => "Sys_ShredFailed"
                };
                busy.EndKey(key);
                if (outcome != FileShredderService.ShredOutcome.Rejected) _storage.Remove(row);
                ThemedMessageBox.Show(LanguageService.T(key), LanguageService.T("Sys_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex) { busy.EndParts(UserError.StatusParts(ex)); }
            finally { button.IsEnabled = true; }
        }

        // ΝΕΟ - roadmap "κατανάλωση ενέργειας ανά εφαρμογή" - βλ. σχόλιο στο XAML: παραπομπή στην
        // επίσημη οθόνη ρυθμίσεων των Windows αντί για κατασκευασμένα/αναξιόπιστα νούμερα.
        private void BtnOpenBatteryUsage_Click(object sender, RoutedEventArgs e) =>
            OptimizerWpf.Services.ShellLauncher.Open("ms-settings:batterysaver-usagedetails");
    }

    public class StartupRow : INotifyPropertyChanged
    {
        public StartupItem Item { get; private set; }
        public string RegistrationEvidence => Item.Location + " · " + LanguageService.T(Item.IsDisabled ? "StartupEvidence_Parked" : "StartupEvidence_Run");
        public string AccessibleName => string.IsNullOrWhiteSpace(Item.Name)
            ? LanguageService.T("Center_TabStartup") : Item.Name;
        private bool _isEnabled;
        public bool IsEnabled { get => _isEnabled; set { _isEnabled = value; PropertyChanged?.Invoke(this, new(nameof(IsEnabled))); } }

        // ΝΕΟ - roadmap "Εκτίμηση χρόνου εκκίνησης" - βλ. SystemService.GetStartupDelayEstimates για
        // τη μεθοδολογία/ΣΗΜΕΙΩΣΗ ΕΙΛΙΚΡΙΝΕΙΑΣ. Κενό όταν η διεργασία δεν βρέθηκε τρέχουσα.
        public string DelayText { get; set; } = "";
        public bool HasDelay => !string.IsNullOrEmpty(DelayText);

        // ΝΕΟ - roadmap "Startup impact, όχι μόνο πλήθος" - βλ. LoadStartupAsync για τα κατώφλια.
        public string ImpactLabel { get; set; } = "";
        public Brush ImpactColor { get; set; } = Brushes.Transparent;

        public StartupRow(StartupItem item) { Item = item; _isEnabled = !item.IsDisabled; }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public record ProcessRowVm(ProcessRow Row)
    {
        public string Name => Row.Name;
        public double WorkingSetMb => Row.WorkingSetMb;
        public bool CanKill => Row.CanTerminate && !Row.IsCritical;
        public string IdentityEvidence => $"PID {Row.Pid} · {LanguageService.T("ProcessEvidence_Session")}: " +
            (Row.SessionId?.ToString() ?? LanguageService.T("Opt_Unknown")) + " · " +
            LanguageService.T("ProcessEvidence_Started") + ": " +
            (Row.StartedUtc?.ToLocalTime().ToString("g") ?? LanguageService.T("Opt_Unknown"));
        public string ResourceEvidence => LanguageService.T("ProcessEvidence_Private") + ": " +
            (Row.PrivateMemoryMb is double mb ? $"{mb:N1} MiB" : LanguageService.T("Opt_Unknown")) +
            " · " + LanguageService.T("ProcessEvidence_Cpu") + ": " +
            (Row.CpuTime is TimeSpan cpu ? $"{cpu.TotalSeconds:N1} s" : LanguageService.T("Opt_Unknown"));
        // ΝΕΟ - roadmap "Ιστορικό χρήσης πόρων".
        public string MemoryTrend => ProcessHistoryService.GetSparkline(Row.Name);
    }

    // ΝΕΟ - roadmap ""AI"-στυλ έξυπνες προτάσεις καθαρισμού" - ΟΧΙ πραγματικό ML (ίδιο πνεύμα
    // ειλικρίνειας με το Advanced SystemCare's "AI-powered", που στην πράξη είναι επίσης κανόνες) -
    // απλή βαθμολόγηση βάσει ηλικίας τελευταίας τροποποίησης + επέκτασης αρχείου, δείχνεται ως
    // "πιθανότητα ασφαλούς διαγραφής" (Χαμηλή/Μέτρια/Υψηλή), ΠΟΤΕ ως σιγουριά.
    public record StorageResultRow(string Path, double SizeMb, DateTime LastWriteTime)
    {
        private static readonly string[] LikelySafeExtensions = { ".tmp", ".temp", ".bak", ".old", ".log", ".cache", ".dmp", ".chk" };
        private static readonly string[] NeverSuggestExtensions = { ".exe", ".dll", ".msi", ".sys", ".bat", ".ps1", ".cmd" };

        internal int Score()
        {
            var days = (DateTime.Now - LastWriteTime).TotalDays;
            var score = days switch { >= 365 => 55, >= 180 => 40, >= 30 => 20, _ => 5 };
            var ext = System.IO.Path.GetExtension(Path).ToLowerInvariant();
            if (Array.IndexOf(LikelySafeExtensions, ext) >= 0) score += 35;
            else if (Array.IndexOf(NeverSuggestExtensions, ext) >= 0) score -= 40;
            return Math.Clamp(score, 0, 100);
        }

        public string SafetyLabel => Score() switch
        {
            >= 65 => LanguageService.T("Sys_SafetyHigh"),
            >= 35 => LanguageService.T("Sys_SafetyMedium"),
            _ => LanguageService.T("Sys_SafetyLow"),
        };

        public string SafetyColor => Score() switch
        {
            >= 65 => "#FF4CAF50",
            >= 35 => "#FFFF9800",
            _ => "#FF9E9E9E",
        };
    }

    public class ServiceRowVm : INotifyPropertyChanged
    {
        public ServiceRow Service { get; }
        public string ServiceEvidence => string.Join(" · ", new[]
        {
            string.IsNullOrWhiteSpace(Service.StartMode) ? LanguageService.T("Opt_Unknown") : Service.StartMode,
            string.IsNullOrWhiteSpace(Service.RuntimeState) ? LanguageService.T("Opt_Unknown") : Service.RuntimeState,
            Service.ProcessId is uint pid ? $"PID {pid}" : "",
            Service.DelayedAutoStart == true ? "DelayedAutoStart" : ""
        }.Where(s => s.Length > 0));
        private bool _isAutomatic;
        public bool IsAutomatic { get => _isAutomatic; set { _isAutomatic = value; PropertyChanged?.Invoke(this, new(nameof(IsAutomatic))); } }
        public ServiceRowVm(ServiceRow service) { Service = service; _isAutomatic = service.StartMode is "Auto" or "Automatic"; }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class DuplicateFileRow : INotifyPropertyChanged
    {
        public string Path { get; }
        private bool _isSelected;
        public bool IsSelected { get => _isSelected; set { _isSelected = value; PropertyChanged?.Invoke(this, new(nameof(IsSelected))); } }
        public DuplicateFileRow(string path, bool isSelected) { Path = path; _isSelected = isSelected; }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class DuplicateGroupVm
    {
        public string Header { get; }
        internal DuplicateGroup Group { get; }
        public ObservableCollection<DuplicateFileRow> Files { get; }

        // Read-only review: no file is preselected for removal.
        public DuplicateGroupVm(DuplicateGroup group)
        {
            Group = group;
            Header = $"{QuickCleanService.FormatSize(group.SizeBytes)} × {group.Paths.Count}";
            Files = new ObservableCollection<DuplicateFileRow>(
                group.Paths.Select(p => new DuplicateFileRow(p, false)));
        }
    }

    public record InstalledFontRow(string Name, FontFamily FontFamily);
}
