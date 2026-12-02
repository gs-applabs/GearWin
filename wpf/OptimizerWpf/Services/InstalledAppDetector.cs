using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace OptimizerWpf.Services
{
    public sealed record UninstallEntry(string DisplayName, string? DisplayVersion, string? InstallLocation);

    // Ό,τι χρειάζεται ο ανιχνευτής από το σύστημα - υλοποιείται από το SystemInstallProbe (πραγματικό) και από ψεύτικο στα tests.
    public interface IInstallProbe
    {
        string Expand(string path);
        bool FileExists(string path);
        string? FileVersion(string path);
        IEnumerable<UninstallEntry> UninstallEntries();
    }

    public enum SuiteInstallState { NotInstalled, Installed, UpdateAvailable, ThisApp }

    public sealed record InstalledInfo(bool Installed, ReleaseVersion? Version, string? ExePath);

    // Ανίχνευση ΜΟΝΟ-ΑΝΑΓΝΩΣΗΣ (κλειδιά Uninstall του μητρώου + γνωστές διαδρομές) - δεν γράφει τίποτα, δεν εκτελεί τίποτα.
    public static class InstalledAppDetector
    {
        public static InstalledInfo Detect(SuiteApp app, IInstallProbe probe)
        {
            // 1) γνωστές διαδρομές (δίνουν και διαδρομή για το κουμπί "Άνοιγμα")
            foreach (var raw in app.Paths)
            {
                string path;
                try { path = probe.Expand(raw); } catch { continue; }
                if (string.IsNullOrWhiteSpace(path) || path.Contains('%')) continue;
                if (!MatchesRequiredExecutable(app, path)) continue;
                if (!probe.FileExists(path)) continue;
                var v = ReleaseVersion.ParseOrNull(probe.FileVersion(path));
                return new InstalledInfo(true, v ?? UninstallVersion(app, probe), LaunchablePath(path));
            }
            // 2) μητρώο Uninstall (ακριβές όνομα· ΟΧΙ προθεματικό ταίριασμα - το "Opsis" δεν πρέπει να ταιριάζει με το "Opsis News Crawler")
            var entry = FindEntry(app, probe);
            if (entry != null)
            {
                string? exe = null;
                if (!string.IsNullOrWhiteSpace(entry.InstallLocation))
                {
                    foreach (var p in app.Paths)
                    {
                        var file = Path.GetFileName(p);
                        if (!MatchesRequiredExecutable(app, file)) continue;
                        var candidate = Path.Combine(entry.InstallLocation.Trim('"'), file);
                        if (probe.FileExists(candidate)) { exe = candidate; break; }
                    }
                }
                if (RequiredExecutable(app) != null && exe == null) return new InstalledInfo(false, null, null);
                return new InstalledInfo(true, (exe == null ? null : ReleaseVersion.ParseOrNull(probe.FileVersion(exe)))
                    ?? ReleaseVersion.ParseOrNull(entry.DisplayVersion), LaunchablePath(exe));
            }
            return new InstalledInfo(false, null, null);
        }

        // A legacy Waveframe executable is not evidence that Media Suite is installed.
        private static string? RequiredExecutable(SuiteApp app) => app.Id.ToLowerInvariant() switch
        {
            "opsis" => "Opsis.exe",
            "mediasuite" => "Opsis Media Suite.exe",
            _ => null
        };

        private static bool MatchesRequiredExecutable(SuiteApp app, string path) =>
            RequiredExecutable(app) is not string required ||
            string.Equals(Path.GetFileName(path), required, StringComparison.OrdinalIgnoreCase);

        // A plugin DLL can establish presence, but must never become an Open target.
        private static string? LaunchablePath(string? path) =>
            path != null && string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase) ? path : null;

        private static UninstallEntry? FindEntry(SuiteApp app, IInstallProbe probe) =>
            probe.UninstallEntries().FirstOrDefault(e => string.Equals(e.DisplayName?.Trim(), app.UninstallDisplayName, StringComparison.OrdinalIgnoreCase));

        private static ReleaseVersion? UninstallVersion(SuiteApp app, IInstallProbe probe) => ReleaseVersion.ParseOrNull(FindEntry(app, probe)?.DisplayVersion);

        // Κατάσταση για την κάρτα: η ίδια η εφαρμογή (isSelf) δεν ανιχνεύεται - είναι ΠΑΝΤΑ "εδώ είστε".
        public static SuiteInstallState StateFor(bool isSelf, InstalledInfo info, ReleaseVersion? latest)
        {
            if (isSelf) return SuiteInstallState.ThisApp;
            if (!info.Installed) return SuiteInstallState.NotInstalled;
            return latest != null && info.Version != null && latest > info.Version ? SuiteInstallState.UpdateAvailable : SuiteInstallState.Installed;
        }
    }

    public sealed class SystemInstallProbe : IInstallProbe
    {
        public string Expand(string path) => Environment.ExpandEnvironmentVariables(path);
        public bool FileExists(string path) { try { return File.Exists(path); } catch { return false; } }

        public string? FileVersion(string path)
        {
            try
            {
                var fvi = FileVersionInfo.GetVersionInfo(path);
                var v = fvi.ProductVersion ?? fvi.FileVersion;
                return string.IsNullOrWhiteSpace(v) ? null : v.Split(' ')[0];
            }
            catch { return null; }
        }

        public IEnumerable<UninstallEntry> UninstallEntries() =>
            ReadInstalledRecords(userFirst: true).Select(row =>
                new UninstallEntry(row.Title, row.Version, row.Location));

        // Metadata only: a registration never authorizes execution or removal.
        internal sealed record InstalledRecord(RegistryHive Hive, string KeyName, string Title,
            string? Version, string? Location, string? Publisher, string? Uninstall,
            string? DisplayIcon, bool SystemComponent, bool WindowsInstaller);

        internal static IEnumerable<InstalledRecord> ReadInstalledRecords(bool userFirst = false, bool strict = false) =>
            GearWin.Migration.WindowsRegistrationInventory.Read(userFirst, strict)
                .Select(row => new InstalledRecord(row.Hive, row.KeyName, row.Title, row.Version,
                    row.Location, row.Publisher, row.Uninstall, row.DisplayIcon,
                    row.SystemComponentPresent, row.WindowsInstaller));

        internal static (RegistryHive Hive, RegistryView View)[] RegistryLocations(bool is64Bit, bool userFirst) =>
            GearWin.Migration.WindowsRegistrationInventory.Locations(is64Bit, userFirst);

        // Compatibility adapter for other desktop projections; all traversal
        // and handle lifetime are owned by the shared core.
        internal static IEnumerable<T> ReadRegistrations<T>(Func<RegistryHive, string, RegistryKey, T?> project,
            bool userFirst = false, bool strict = false) where T : class =>
            GearWin.Migration.WindowsRegistrationInventory.ReadProjected(
                (hive, view, name, key) => project(hive, name, key), userFirst, strict);
    }
}
