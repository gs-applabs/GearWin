using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    public static class BackupService
    {
        private static readonly SemaphoreSlim BackupGate = new(1, 1);

        internal sealed record BackupTarget(string Drive, string VolumeGuid, uint DiskNumber, string Label);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetVolumeNameForVolumeMountPoint(string mount, StringBuilder volume, uint length);

        internal static string NormalizeDrive(string? drive)
        {
            if (drive == null || drive.Length != 2 || !char.IsAsciiLetter(drive[0]) || drive[1] != ':')
                throw new ArgumentException("Select a local backup volume.");
            return char.ToUpperInvariant(drive[0]) + ":";
        }

        internal static string VolumeArgument(string volume)
        {
            const string prefix = @"\\?\Volume{";
            if (!volume.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !volume.EndsWith("}\\", StringComparison.Ordinal) ||
                !Guid.TryParseExact(volume.Substring(prefix.Length, volume.Length - prefix.Length - 2), "D", out var guid) ||
                guid == Guid.Empty)
                throw new IOException("Invalid volume GUID.");
            return prefix + guid.ToString("D") + "}";
        }

        internal static string ReadVolumeGuid(string drive)
        {
            var volume = new StringBuilder(128);
            if (!GetVolumeNameForVolumeMountPoint(drive + "\\", volume, (uint)volume.Capacity))
                throw new IOException("Could not identify the selected volume.", new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
            return VolumeArgument(volume.ToString());
        }

        private static BackupTarget PrepareTarget(string drive)
        {
            drive = NormalizeDrive(drive);
            string identity = ReadVolumeGuid(drive);
            var disk = SeparateBackupDisk(drive) ?? throw new IOException(
                "The backup volume must be on a separate physical disk from the Windows and boot partitions.");
            var volume = new DriveInfo(drive);
            if (!volume.IsReady || !string.Equals(volume.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
                throw new IOException("System image backup requires a ready NTFS destination.");
            if (StorageTemperatureService.ResolveDiskNumber(drive) != disk)
                throw new IOException("The backup volume physical identity could not be independently confirmed.");
            var label = volume.VolumeLabel;
            if (ReadVolumeGuid(drive) != identity) throw new IOException("Backup volume changed during identification.");
            return new BackupTarget(drive, identity, disk, label);
        }

        internal static Task<BackupTarget> PrepareTargetAsync(string drive) => Task.Run(() => PrepareTarget(drive));

        internal static bool SameTarget(BackupTarget expected, BackupTarget actual) =>
            expected.Drive == actual.Drive && expected.VolumeGuid == actual.VolumeGuid &&
            expected.DiskNumber == actual.DiskNumber && expected.Label == actual.Label;

        internal sealed record BackupOutcome(bool Success, string Output, string StatusKey);

        internal static async Task<(bool Success, string Output)> StartSystemImageBackupAsync(BackupTarget target)
        {
            var result = await StartSystemImageBackupWithEvidenceAsync(target);
            return (result.Success, result.Output);
        }

        internal static async Task<BackupOutcome> StartSystemImageBackupWithEvidenceAsync(BackupTarget target)
        {
            if (!await BackupGate.WaitAsync(0))
                return new(false, LanguageService.T("Bkp_AlreadyRunning"), "Bkp_AlreadyRunning");

            bool commandSucceeded = false;
            try
            {
                using var lease = await GearWinCore.EnterAsync(CoreWork.Backup);
                if (!SameTarget(target, await PrepareTargetAsync(target.Drive)))
                    return new(false, LanguageService.T("Bkp_VolumeChanged"), "Bkp_VolumeChanged");

                // Capture catalog IDs before backup; an unreadable baseline is not proof of no backups.
                var previous = await RecoveryMetadataProbe.CatalogAsync(target.Drive);
                if (!SameTarget(target, await PrepareTargetAsync(target.Drive)))
                    return new(false, LanguageService.T("Bkp_VolumeChangedBaseline"), "Bkp_VolumeChangedBaseline");

                // wbadmin accepts a volume GUID for the backup target. Do not rely on a
                // drive letter that can be reassigned by Windows while the job is queued.
                var backup = await RunBackupAsync("start", "backup", "-backupTarget:" + target.VolumeGuid,
                    "-allCritical", "-vssCopy", "-quiet");
                if (!backup.Success) return new(false, backup.Output, "Backup_Failed");
                commandSucceeded = true;
                if (!SameTarget(target, await PrepareTargetAsync(target.Drive)))
                    return new(false, LanguageService.T("Bkp_IdentityChanged"), "Bkp_IdentityChanged");
                var catalog = await RecoveryMetadataProbe.CatalogAsync(target.Drive);
                if (!SameTarget(target, await PrepareTargetAsync(target.Drive)) ||
                    !catalog.Success || string.IsNullOrWhiteSpace(catalog.Output))
                    return new(false, LanguageService.T("Bkp_CatalogUnchecked") + " " + catalog.Output, "Bkp_CatalogUnchecked");
                return ClassifyCompletedBackup(previous.Success, previous.Output, catalog.Success, catalog.Output);
            }
            catch (Exception ex) when (ex is ManagementException or IOException or UnauthorizedAccessException or
                System.Runtime.InteropServices.COMException or ArgumentException or OperationCanceledException or TimeoutException)
            {
                return new(false, ex.Message, commandSucceeded ? "Bkp_CatalogUnchecked" : "Backup_Failed");
            }
            finally { BackupGate.Release(); }
        }

        internal static BackupOutcome ClassifyCompletedBackup(bool baselineRead, string baseline, bool catalogRead, string catalog)
        {
            string key = !catalogRead || string.IsNullOrWhiteSpace(catalog) ? "Bkp_CatalogUnchecked" :
                !baselineRead || !HasNewCatalogVersion(baseline, catalog) ? "Bkp_NoNewId" : "Bkp_NewId";
            return new(key == "Bkp_NewId", LanguageService.T(key) + "\n" + catalog, key);
        }

        public static async Task<(bool Success, string Output)> GetBackupVersionsAsync(string targetDrive)
        {
            if (!await BackupGate.WaitAsync(0)) return (false, LanguageService.T("Bkp_QueryActive"));
            try
            {
                var drive = NormalizeDrive(targetDrive);
                var identity = ReadVolumeGuid(drive);
                var result = await RecoveryMetadataProbe.CatalogAsync(drive);
                return ReadVolumeGuid(drive) == identity ? result : (false, "Catalog volume changed during query.");
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                return (false, ex.Message);
            }
            finally { BackupGate.Release(); }
        }

        private static uint? SeparateBackupDisk(string targetDrive)
        {
            var volume = new DriveInfo(targetDrive);
            if (!volume.IsReady || volume.DriveType is not (DriveType.Fixed or DriveType.Removable))
                return null;

            using var searcher = new ManagementObjectSearcher(new ManagementScope(@"root\Microsoft\Windows\Storage"),
                new ObjectQuery("SELECT DiskNumber, DriveLetter, IsBoot, IsSystem FROM MSFT_Partition"),
                new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(15), ReturnImmediately = true });
            using var partitions = searcher.Get();
            var criticalDisks = new HashSet<uint>();
            uint? targetDisk = null;
            bool bootFound = false, systemFound = false;
            foreach (ManagementObject partition in partitions)
            {
                using (partition)
                {
                    if (partition["DiskNumber"] is not uint disk || partition["IsBoot"] is not bool || partition["IsSystem"] is not bool)
                        return null;

                    bool boot = partition["IsBoot"] is true;
                    bool system = partition["IsSystem"] is true;
                    bootFound |= boot;
                    systemFound |= system;
                    if (boot || system)
                        criticalDisks.Add(disk);

                    char letter = partition["DriveLetter"] switch
                    {
                        char value => value,
                        ushort value => (char)value,
                        string { Length: 1 } value => value[0],
                        _ => '\0',
                    };
                    if (char.ToUpperInvariant(letter) == char.ToUpperInvariant(targetDrive[0]))
                    {
                        if (targetDisk is not null)
                            return null;
                        targetDisk = disk;
                    }
                }
            }
            var systemDrive = Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\');
            uint? windowsDisk = systemDrive == null ? null : StorageTemperatureService.ResolveDiskNumber(systemDrive);
            return bootFound && systemFound && windowsDisk.HasValue && criticalDisks.Contains(windowsDisk.Value) &&
                targetDisk is uint number && !criticalDisks.Contains(number) && number != windowsDisk.Value ? number : null;
        }

        // Microsoft documents version identifiers as MM/DD/YYYY-HH:MM. Compare
        // actual IDs, not changed headers, whitespace, removal of old versions or error text.
        // An unknown/empty baseline is deliberately inconclusive, including first backup.
        internal static HashSet<string> CatalogIdentifiers(string? output)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(output) || output.Contains("[Output truncated]", StringComparison.Ordinal))
                return ids;
            foreach (var line in output.Split('\n'))
            {
                var match = System.Text.RegularExpressions.Regex.Match(line.Trim(),
                    @"^[^:]+:\s*(\d{2}/\d{2}/\d{4}-\d{2}:\d{2})$");
                if (match.Success && DateTime.TryParseExact(match.Groups[1].Value, "MM/dd/yyyy-HH:mm",
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _))
                    ids.Add(match.Groups[1].Value);
            }
            return ids;
        }

        internal static bool HasNewCatalogVersion(string? before, string? after)
        {
            var old = CatalogIdentifiers(before);
            var current = CatalogIdentifiers(after);
            if (old.Count == 0 || current.Count == 0) return false;
            current.ExceptWith(old);
            return current.Count != 0;
        }

        private static async Task<(bool Success, string Output)> RunBackupAsync(params string[] arguments)
        {
            var startInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wbadmin.exe"))
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            foreach (string argument in arguments)
                startInfo.ArgumentList.Add(argument);

            try
            {
                using var process = Process.Start(startInfo);
                if (process is null)
                    return (false, LanguageService.T("Bkp_NotStarted"));
                var stdout = HealthCleanupService.ReadBoundedOutputAsync(process.StandardOutput, 32768);
                var stderr = HealthCleanupService.ReadBoundedOutputAsync(process.StandardError, 32768);
                await process.WaitForExitAsync();
                return (process.ExitCode == 0, (await stdout + await stderr).Trim());
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                return (false, ex.Message);
            }
        }
    }
}
