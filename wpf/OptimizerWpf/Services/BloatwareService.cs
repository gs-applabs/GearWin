using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    public record RecommendedApp(string Group, string Title, string WingetId);
    public record InstalledApp(string DisplayName, string? Publisher, string UninstallString)
    {
        internal string? MachineProductCode { get; init; }
        internal string? UsageExecutable { get; init; }
        public string? DisplayVersion { get; init; }
        internal string? IconPath { get; init; }
    }
    public record UwpAppInfo(string Name, string PackageFullName)
    {
        // 6.9.1: PackageFullName = "Name_1.2.3.0_x64__publisherid" -> έκδοση/αρχιτεκτονική για καλύτερη οπτικοποίηση της λίστας
        private string[] Parts => PackageFullName.Split('_');
        public string Version => Parts.Length > 1 ? Parts[1] : "";
        public string Architecture => Parts.Length > 2 ? Parts[2] : "";
        public string Details => string.Join(" · ", new[] { Version, Architecture }.Where(x => x.Length > 0));
        public string Initial => string.IsNullOrEmpty(Name) ? "?" : Name[..1].ToUpperInvariant();
    }

    internal sealed record PackagedInventoryApp(string Name, string PackageFullName, bool IsStore);
    internal sealed record PackagedInventoryScan(IReadOnlyList<PackagedInventoryApp> Apps, bool Incomplete);

    // Port του Optimizer.ps1's Εφαρμογές & Bloat καρτέλα (~14193-15000). Βλ. HANDOFF.md §0.4ιβ.
    public static class BloatwareService
    {
        // ===== Ενσωματωμένα Στοιχεία Windows =====

        // Only the four existing built-in package actions may use this path.
        // Match exact package names, not an arbitrary wildcard over all packages.
        internal static string? BuiltinPackageName(string key) => key switch
        {
            "Copilot" => "Microsoft.Copilot",
            "XboxGamingOverlay" => "Microsoft.XboxGamingOverlay",
            "BingNews" => "Microsoft.BingNews",
            "HEVCVideoExtensions" => "Microsoft.HEVCVideoExtension",
            _ => null
        };

        public static Task<bool> InstallAppxAsync(string namePattern, string wingetId)
        {
            var name = BuiltinPackageName(namePattern);
            var expectedId = namePattern switch
            {
                "Copilot" => "9NXTC3B7QF27",
                "XboxGamingOverlay" => "9NZKPSTSNW4P",
                "BingNews" => "9WZDNCRFHVFW",
                "HEVCVideoExtensions" => "9N4WGH0Z6VHQ",
                _ => null
            };
            if (name == null || wingetId != expectedId) return Task.FromResult(false);
            return RunPsForSuccessAsync(
                "$ErrorActionPreference='Stop'; $name='" + name + "'; " +
                "if (@(Get-AppxPackage -Name $name).Count -gt 0) { exit 0 }; " +
                "try { $p=Get-AppxPackage -AllUsers -Name $name | Where-Object { $_.InstallLocation } | Select-Object -First 1; " +
                "if (-not $p) { throw 'Package not staged' }; Add-AppxPackage -Register (Join-Path $p.InstallLocation 'AppxManifest.xml') -DisableDevelopmentMode -ErrorAction Stop } " +
                "catch { winget install --id " + wingetId + " --exact --source msstore --silent --accept-source-agreements --accept-package-agreements; if ($LASTEXITCODE -ne 0) { exit 1 } }; " +
                "if (@(Get-AppxPackage -Name $name).Count -gt 0) { exit 0 }; exit 1");
        }

        public static Task<bool> RemoveAppxAsync(string namePattern)
        {
            var name = BuiltinPackageName(namePattern);
            if (name == null) return Task.FromResult(false);
            // Use current-user scope, like the reviewed UWP manager. Do not
            // remove another user's package through a single-row action.
            return RunPsForSuccessAsync("$ErrorActionPreference='Stop'; $name='" + name + "'; " +
                "$p=@(Get-AppxPackage -Name $name); " +
                "if (@($p | Where-Object { $_.NonRemovable -or $_.IsFramework -or $_.IsResourcePackage }).Count -gt 0) { exit 1 }; " +
                "foreach ($item in $p) { Remove-AppxPackage -Package $item.PackageFullName -ErrorAction Stop }; " +
                "if (@(Get-AppxPackage -Name $name).Count -eq 0) { exit 0 }; exit 1");
        }

        // ΝΕΟ (εντοπίστηκε σε audit παλαιότητας WPF-έναντι-ps1 v2.8.2): το ps1 original δεν κάνει ΜΟΝΟ
        // enable του optional feature - ορίζει επίσης το WMP Legacy ως προεπιλογή για αρχεία μουσικής
        // ΚΑΙ το καρφιτσώνει στη γραμμή εργασιών (best-effort, βλ. Set-DefaultAppAssociations/
        // Add-TaskbarPin ~10817-10853). Και τα δύο βήματα είναι best-effort (δεν αποτυγχάνει η συνολική
        // εγκατάσταση αν αποτύχουν - ίδιο "μη-κρίσιμο" πνεύμα με το original).
        public static async Task<bool> InstallWindowsMediaPlayerAsync()
        {
            var ok = await RunPsForSuccessAsync(
                "$ErrorActionPreference='Stop'; Enable-WindowsOptionalFeature -Online -FeatureName MediaPlayback -All -NoRestart -ErrorAction Stop | Out-Null; " +
                "Enable-WindowsOptionalFeature -Online -FeatureName WindowsMediaPlayer -All -NoRestart -ErrorAction Stop | Out-Null; " +
                "if ((Get-WindowsOptionalFeature -Online -FeatureName WindowsMediaPlayer).State -eq 'Enabled') { exit 0 }; exit 1");
            if (!ok) return false;
            await SetDefaultAppAssociationsAsync(new Dictionary<string, string>
            {
                [".mp3"] = "Applications\\wmplayer.exe", [".wma"] = "Applications\\wmplayer.exe",
                [".wav"] = "Applications\\wmplayer.exe", [".m4a"] = "Applications\\wmplayer.exe",
            });
            await AddTaskbarPinAsync(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "wmplayer.exe"));
            return true;
        }

        // Port του K-Lite install script (~14731) - winget install + ορισμός WMP Legacy για μουσική,
        // MPC-HC για βίντεο (αν εντοπιστεί το exe του, η θέση εγκατάστασης διαφέρει ανά αρχιτεκτονική),
        // με καρφίτσωμα στη γραμμή εργασιών και για τα δύο (όλα best-effort, ίδιο με WMP παραπάνω).
        public static async Task<bool> InstallKLiteAsync()
        {
            var ok = await WingetInstallAsync("CodecGuide.K-LiteCodecPack.Mega");
            if (!ok) return false;

            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var mpcCandidates = new[]
            {
                Path.Combine(programFiles, "K-Lite Codec Pack", "MPC-HC64", "mpc-hc64.exe"),
                Path.Combine(programFilesX86, "K-Lite Codec Pack", "MPC-HC", "mpc-hc.exe"),
                Path.Combine(programFiles, "K-Lite Codec Pack", "MPC-HC", "mpc-hc.exe"),
            };
            var mpcPath = mpcCandidates.FirstOrDefault(File.Exists);

            var associations = new Dictionary<string, string>
            {
                [".mp3"] = "Applications\\wmplayer.exe", [".wma"] = "Applications\\wmplayer.exe",
                [".wav"] = "Applications\\wmplayer.exe", [".flac"] = "Applications\\wmplayer.exe",
            };
            if (mpcPath != null)
            {
                var mpcExeName = Path.GetFileName(mpcPath);
                foreach (var ext in new[] { ".mp4", ".mkv", ".avi", ".mov", ".wmv" }) associations[ext] = $"Applications\\{mpcExeName}";
            }
            await SetDefaultAppAssociationsAsync(associations);
            await AddTaskbarPinAsync(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "wmplayer.exe"));
            if (mpcPath != null) await AddTaskbarPinAsync(mpcPath);
            return true;
        }

        // Port του Set-DefaultAppAssociations (~10817) - DISM /Import-DefaultAppAssociations μέσω
        // προσωρινού XML, best-effort (δεν ρίχνει exception σε αποτυχία, απλά επιστρέφει false).
        private static async Task<bool> SetDefaultAppAssociationsAsync(Dictionary<string, string> associations)
        {
            var xmlLines = string.Join("\r\n", associations.Select(kv =>
                $"  <Association Identifier=\"{kv.Key}\" ProgId=\"{kv.Value}\" ApplicationName=\"\" />"));
            var xmlContent = $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<DefaultAssociations>\r\n{xmlLines}\r\n</DefaultAssociations>";
            // ΑΣΦΑΛΕΙΑ: το dism (elevated) διαβάζει αυτό το XML - γράφεται σε φάκελο μόνο-Administrators, όχι στο %TEMP%.
            var xmlPath = SecureStorage.NewPrivateTempFile("assoc", ".xml");
            try
            {
                await File.WriteAllTextAsync(xmlPath, xmlContent, System.Text.Encoding.UTF8);
                return await RunProcessForSuccessAsync(SystemExecutables.System32("dism.exe"), $"/Online /Import-DefaultAppAssociations:\"{xmlPath}\"");
            }
            catch { return false; }
            finally { try { Directory.Delete(Path.GetDirectoryName(xmlPath)!, true); } catch { } }
        }

        // Port του Add-TaskbarPin (~10837) - η Microsoft δεν προσφέρει επίσημο API για προγραμματιστικό
        // pin στη γραμμή εργασιών των Windows 11· χρησιμοποιείται το ίδιο "verb" του Explorer (shell
        // context-menu action) όπως το ps1 original - λειτουργεί σε πολλά builds, όχι εγγυημένο σε όλα.
        private static async Task<bool> AddTaskbarPinAsync(string exePath)
        {
            if (!File.Exists(exePath)) return false;
            var script = $@"
try {{
    $folder = Split-Path '{exePath.Replace("'", "''")}' -Parent
    $fileName = Split-Path '{exePath.Replace("'", "''")}' -Leaf
    $shellApp = New-Object -ComObject Shell.Application
    $ns = $shellApp.Namespace($folder)
    $item = $ns.ParseName($fileName)
    if (-not $item) {{ exit 1 }}
    $pinVerb = $item.Verbs() | Where-Object {{ ($_.Name -replace '&','') -match 'στη γραμμή εργασιών|to Tas' }}
    if ($pinVerb) {{ $pinVerb.DoIt(); exit 0 }} else {{ exit 1 }}
}} catch {{ exit 1 }}
";
            // ΑΣΦΑΛΕΙΑ: -EncodedCommand αντί για script στο %TEMP% (βλ. PowerShellArgs).
            return await BoundedProcessOutput.SucceedsAsync(BoundedProcessOutput.HiddenPowerShell(script));
        }

        public static Task<bool> RemoveWindowsMediaPlayerAsync() => RunPsForSuccessAsync(
            "$ErrorActionPreference='Stop'; Disable-WindowsOptionalFeature -Online -FeatureName WindowsMediaPlayer -NoRestart -ErrorAction Stop | Out-Null; " +
            "if ((Get-WindowsOptionalFeature -Online -FeatureName WindowsMediaPlayer).State -eq 'Disabled') { exit 0 }; exit 1");

        private const string PhotoViewerKey = @"SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations";
        private const string PhotoViewerExtension = ".jpg";
        private const string PhotoViewerProgId = "PhotoViewer.FileAssoc.Tiff";

        public static bool InstallPhotoViewer() => ChangePhotoViewer(true);
        public static bool RemovePhotoViewer() => ChangePhotoViewer(false);

        private static bool ChangePhotoViewer(bool install)
        {
            try { return SetPhotoViewerAssociation(Registry.LocalMachine, PhotoViewerKey, install); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                System.Diagnostics.Trace.TraceError("Photo Viewer association: " + ex.Message);
                return false;
            }
        }

        // Only the one value GearWin adds is touched. Windows lists other formats in the same key
        // (.tif, .tiff), and an existing association of another program is never overwritten.
        internal static bool SetPhotoViewerAssociation(RegistryKey hive, string path, bool install)
        {
            using var key = install ? hive.CreateSubKey(path, writable: true) : hive.OpenSubKey(path, writable: true);
            if (key == null) return !install;
            var current = key.GetValue(PhotoViewerExtension);
            if (install)
            {
                if (current != null) return PhotoViewerProgId.Equals(current as string, StringComparison.Ordinal);
                key.SetValue(PhotoViewerExtension, PhotoViewerProgId, RegistryValueKind.String);
                return PhotoViewerProgId.Equals(key.GetValue(PhotoViewerExtension) as string, StringComparison.Ordinal);
            }
            if (!PhotoViewerProgId.Equals(current as string, StringComparison.Ordinal)) return current == null;
            key.DeleteValue(PhotoViewerExtension, throwOnMissingValue: false);
            return key.GetValue(PhotoViewerExtension) == null;
        }

        // ===== Προτεινόμενες Εφαρμογές (winget) =====

        // Group είναι πλέον ένα σταθερό, ουδέτερο-ως-προς-γλώσσα κλειδί (όχι το ελληνικό εμφανιζόμενο
        // όνομα) - το GroupHeaderIconConverter στο BloatwareView.xaml.cs μεταφράζει το κλειδί σε
        // εμφανιζόμενο κείμενο τη στιγμή της εμφάνισης, ώστε η ομαδοποίηση/κεφαλίδα να ακολουθεί την
        // τρέχουσα γλώσσα (ρητό αίτημα χρήστη: "μετάφρασε τα όλα").
        public static readonly IReadOnlyList<RecommendedApp> RecommendedApps = new[]
        {
            new RecommendedApp("Browsers", "Google Chrome", "Google.Chrome"),
            new RecommendedApp("Browsers", "Mozilla Firefox", "Mozilla.Firefox"),
            new RecommendedApp("Browsers", "Opera", "Opera.Opera"),
            new RecommendedApp("Browsers", "Microsoft Edge", "Microsoft.Edge"),
            // ΝΕΟ - ROADMAP.md REQ-570-07 (ρητό αίτημα χρήστη: "επιπλέον προτεινόμενες εφαρμογές") -
            // ήδη ανιχνεύεται/καθαρίζεται στο Health tab's Browser Cache (HealthCleanupService) αλλά
            // δεν υπήρχε καθόλου εδώ ως επιλογή εγκατάστασης.
            new RecommendedApp("Browsers", "Brave", "BraveSoftware.BraveBrowser"),
            new RecommendedApp("Compression", "7-Zip", "7zip.7zip"),
            new RecommendedApp("Compression", "WinRAR", "RARLab.WinRAR"),
            new RecommendedApp("Multimedia", "VLC", "VideoLAN.VLC"),
            new RecommendedApp("Multimedia", "Spotify", "Spotify.Spotify"),
            new RecommendedApp("Multimedia", "GOM Player", "GOMLab.GOMPlayer"),
            new RecommendedApp("Multimedia", "Winamp", "Winamp.Winamp"),
            new RecommendedApp("Multimedia", "K-Lite Codec Pack", "CodecGuide.K-LiteCodecPack.Mega"),
            // ΝΕΟ - REQ-570-07 - δημοφιλές δωρεάν/ανοιχτού κώδικα εργαλείο εγγραφής/streaming οθόνης.
            new RecommendedApp("Multimedia", "OBS Studio", "OBSProject.OBSStudio"),
            new RecommendedApp("Communication", "Zoom", "Zoom.Zoom"),
            new RecommendedApp("Communication", "Discord", "Discord.Discord"),
            new RecommendedApp("Communication", "Microsoft Teams", "Microsoft.Teams"),
            // ΔΙΟΡΘΩΣΗ (χρήστης ανέφερε: "του viber θέλει διόρθωση") - "Viber.Viber" δεν υπάρχει στο
            // winget repository, η εγκατάσταση απέτυχε πάντα σιωπηλά - το σωστό ID είναι "Rakuten.Viber".
            new RecommendedApp("Communication", "Viber", "Rakuten.Viber"),
            // ΝΕΟ - REQ-570-07 - πολύ δημοφιλής εφαρμογή μηνυμάτων, έλειπε εντελώς από τη λίστα.
            new RecommendedApp("Communication", "Telegram Desktop", "Telegram.TelegramDesktop"),
            new RecommendedApp("Tools", "AnyDesk", "AnyDeskSoftwareGmbH.AnyDesk"),
            new RecommendedApp("Tools", "TeamViewer", "TeamViewer.TeamViewer"),
            new RecommendedApp("Tools", "PowerToys", "Microsoft.PowerToys"),
            // ΝΕΟ - REQ-570-07 - δύο πολύ δημοφιλή δωρεάν εργαλεία (αναζήτηση αρχείων/screenshot).
            new RecommendedApp("Tools", "Everything", "voidtools.Everything"),
            new RecommendedApp("Tools", "ShareX", "ShareX.ShareX"),
            new RecommendedApp("Documents", "OpenOffice", "Apache.OpenOffice"),
            // ΝΕΟ - REQ-570-07 - πιο ενεργά συντηρημένη, πιο δημοφιλής εναλλακτική του OpenOffice σήμερα.
            new RecommendedApp("Documents", "LibreOffice", "TheDocumentFoundation.LibreOffice"),
            new RecommendedApp("Documents", "Adobe Acrobat Reader", "Adobe.Acrobat.Reader.64-bit"),
            new RecommendedApp("SystemLibs", ".NET Desktop Runtime 8", "Microsoft.DotNet.DesktopRuntime.8"),
            new RecommendedApp("SystemLibs", "DirectX Runtime", "Microsoft.DirectX"),
            new RecommendedApp("SystemLibs", "Visual C++ Redistributable x64", "Microsoft.VCRedist.2015+.x64"),
        };

        private static bool ValidRecommendationId(string id) => id != null && System.Text.RegularExpressions.Regex.IsMatch(id, @"^[A-Za-z0-9._+-]{1,120}$");

        internal static bool OutputContainsPackageId(string output, string packageId)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(packageId, @"^[A-Za-z0-9._+-]{1,120}$")) return false;
            return output.Split('\n').Any(line =>
                System.Text.RegularExpressions.Regex.IsMatch(line.TrimEnd('\r'),
                    @"(?<!\S)" + System.Text.RegularExpressions.Regex.Escape(packageId) + @"(?=\s|$)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        }

        public static async Task<bool> IsWingetAppInstalledAsync(string wingetId) => await ProbeInstalledAsync(wingetId) == true;

        internal static async Task<bool?> ProbeInstalledAsync(string wingetId)
        {
            if (WingetService.RecommendationProbeArguments(wingetId) == null) return null;
            using var lease = await GearWinCore.EnterAsync(CoreWork.UpdateScan).ConfigureAwait(false);
            try
            {
                var (output, exitCode, started) = await WingetService.ProbeRecommendationWithinLeaseAsync(wingetId).ConfigureAwait(false);
                return started ? InterpretProbe(output, exitCode, wingetId) : null;
            }
            catch { return null; }
        }

        internal static bool? InterpretProbe(string output, int exitCode, string id)
        {
            if (exitCode == 0 && OutputContainsPackageId(output, id)) return true;
            if (unchecked((uint)exitCode) == 0x8a150014u) return false;
            return null;
        }

        public static Task<bool> WingetInstallAsync(string wingetId) => !ValidRecommendationId(wingetId) ? Task.FromResult(false) : RunWingetForSuccessAsync(
            $"install --id {wingetId} --exact --silent --accept-source-agreements --accept-package-agreements");

        public static Task<bool> WingetUninstallAsync(string wingetId) => !ValidRecommendationId(wingetId) || BloatwareProtection.IsRuntimeId(wingetId) ? Task.FromResult(false) : RunWingetForSuccessAsync(
            $"uninstall --id {wingetId} --exact --silent");

        // ===== Διαχείριση UWP (Store apps only) =====

        public static async Task<IReadOnlyList<UwpAppInfo>> ScanUwpAppsAsync(System.Threading.CancellationToken ct = default)
        {
            var scan = await ScanPackagedAppsAsync(removableStoreOnly: true, ct: ct);
            if (scan.Incomplete) throw new InvalidDataException("Incomplete Store package inventory.");
            return scan.Apps.Where(a => a.IsStore).Select(a => new UwpAppInfo(a.Name, a.PackageFullName)).ToList();
        }

        // Migration only: include non-removable and non-Store current-user packages.
        // Never feed this broader inventory to the uninstall window or removal API.
        internal static Task<PackagedInventoryScan> ScanPackagedAppsForInventoryAsync() =>
            ScanPackagedAppsAsync(removableStoreOnly: false);

        private static async Task<PackagedInventoryScan> ScanPackagedAppsAsync(bool removableStoreOnly, System.Threading.CancellationToken ct = default)
        {
            using var lease = await GearWinCore.EnterAsync(CoreWork.UpdateScan, ct: ct).ConfigureAwait(false);
            return AdaptPackagedScan(await GearWin.Migration.WindowsPackagedInventory.ScanAsync(removableStoreOnly, ct).ConfigureAwait(false));
        }

        internal static string PackagedInventoryScript(bool removableStoreOnly) =>
            GearWin.Migration.WindowsPackagedInventory.PackagedInventoryScript(removableStoreOnly);

        internal static PackagedInventoryScan ParsePackagedInventory(string output, bool removableStoreOnly) =>
            AdaptPackagedScan(GearWin.Migration.WindowsPackagedInventory.ParsePackagedInventory(output, removableStoreOnly));

        private static PackagedInventoryScan AdaptPackagedScan(GearWin.Migration.WindowsPackagedScan scan) =>
            new(scan.Apps.Select(a => new PackagedInventoryApp(a.Name, a.PackageFullName, a.IsStore)).ToArray(), scan.Incomplete);

        internal static bool IsValidUwpPackageIdentity(string? name) =>
            GearWin.Migration.WindowsPackagedInventory.IsValidUwpPackageIdentity(name);

        public static Task<bool> RemoveUwpAppAsync(string packageFullName)
        {
            if (!IsValidUwpPackageIdentity(packageFullName) || UwpRemovalReview.IsProtectedIdentity(packageFullName)) return Task.FromResult(false);
            // Revalidate exact current-user package and eligibility inside the mutation.
            var script = $"$ErrorActionPreference = 'Stop'; $id = '{packageFullName}'; " +
                "$p = @(Get-AppxPackage | Where-Object { $_.PackageFullName -eq $id -and $_.SignatureKind -eq 'Store' -and -not $_.IsFramework -and -not $_.IsResourcePackage -and -not $_.NonRemovable }); " +
                "if ($p.Count -ne 1) { exit 1 }; Remove-AppxPackage -Package $p[0].PackageFullName -ErrorAction Stop; " +
                "if (@(Get-AppxPackage | Where-Object { $_.PackageFullName -eq $id }).Count -ne 0) { exit 1 }; exit 0";
            return RunPsForSuccessAsync(script);
        }

        // ===== Βαθιά Απεγκατάσταση =====

        public static Task<IReadOnlyList<InstalledApp>> LoadInstalledAppsAsync() => Task.Run(() =>
        {
            // Preserve the existing machine-first display-name selection and
            // strict scan failure; a partial registry read must not look complete.
            return ProjectInstalledApps(SystemInstallProbe.ReadInstalledRecords(strict: true));
        });

        internal static IReadOnlyList<InstalledApp> ProjectInstalledApps(IEnumerable<SystemInstallProbe.InstalledRecord> records)
        {
            return records.Where(row => !row.SystemComponent && !string.IsNullOrEmpty(row.Uninstall))
                .GroupBy(row => row.Title, StringComparer.OrdinalIgnoreCase)
                .Select(group =>
                {
                    var row = group.First();
                    var unique = group.Count() == 1;
                    var product = unique ? SafeUninstallService.MatchMachineMsi(row.KeyName, row.Uninstall!,
                        row.Hive == RegistryHive.LocalMachine, row.WindowsInstaller) : null;
                    return new InstalledApp(row.Title, row.Publisher, row.Uninstall!)
                    {
                        MachineProductCode = product,
                        // A collapsed duplicate name does not prove which version or icon applies.
                        DisplayVersion = unique ? row.Version : null,
                        IconPath = unique ? AppIconService.ParseInstalledIconPath(row.DisplayIcon) : null,
                        UsageExecutable = unique ? AppUsageReview.ParseDisplayIcon(row.DisplayIcon) : null
                    };
                }).OrderBy(row => row.DisplayName).ToList();
        }

        // Exact-name candidates are advisory only, never automatic deletion targets.
        internal static bool IsResidualNameMatch(string appName, string folderName) =>
            !string.IsNullOrWhiteSpace(appName) && appName.Trim().Length >= 4 &&
            string.Equals(appName.Trim(), folderName, StringComparison.OrdinalIgnoreCase);

        public static IReadOnlyList<string> FindResidualFolders(string appName)
        {
            if (string.IsNullOrWhiteSpace(appName)) return Array.Empty<string>();
            var roots = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            };
            var results = new List<string>();
            foreach (var root in roots.Where(Directory.Exists))
            {
                try
                {
                    if (!MaintenancePaths.IsOrdinaryLocalPath(root)) continue;
                    foreach (var candidate in Directory.EnumerateDirectories(root))
                    {
                        if (IsResidualNameMatch(appName, Path.GetFileName(candidate)) &&
                            MaintenancePaths.IsWithin(root, candidate) &&
                            MaintenancePaths.IsOrdinaryLocalPath(candidate))
                            results.Add(candidate);
                    }
                }
                catch { }
            }
            return results.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        // Intentionally no elevated recursive folder deletion from ambiguous app metadata.
        // Manual review in Explorer remains possible; exact ownership proof is a release gate.

        // ===== helpers =====

        // Win32Exception (λείπει το εκτελέσιμο, π.χ. winget.exe) → false αντί για exception: οι handlers των Views δεν
        // είχαν try/finally, οπότε μια εξαίρεση άφηνε τη γραμμή κατάστασης "busy" και τα κουμπιά απενεργοποιημένα.
        private static async Task<bool> RunPsForSuccessAsync(string command)
        {
            using var lease = await GearWinCore.EnterAsync(CoreWork.SoftwareChange);
            return await BoundedProcessOutput.SucceedsAsync(BoundedProcessOutput.HiddenPowerShell(command));
        }

        // Continue draining both pipes after the limit, without retaining excess
        // text, so a verbose child cannot deadlock on a full pipe.
        internal static Task<(string Text, bool Exceeded)> ReadInventoryOutputAsync(
            TextReader reader, int maxChars, System.Threading.CancellationToken token) =>
            BoundedProcessOutput.ReadAsync(reader, maxChars, token);

        private static Task<bool> RunWingetForSuccessAsync(string arguments) =>
            SystemExecutables.Winget() is { } winget ? RunProcessForSuccessAsync(winget, arguments) : Task.FromResult(false);

        private static async Task<bool> RunProcessForSuccessAsync(string fileName, string arguments)
        {
            using var lease = await GearWinCore.EnterAsync(CoreWork.SoftwareChange);
            return await BoundedProcessOutput.SucceedsAsync(BoundedProcessOutput.Hidden(fileName, arguments));
        }
    }
}
