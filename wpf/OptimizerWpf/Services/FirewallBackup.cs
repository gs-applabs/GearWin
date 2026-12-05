using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

internal enum FirewallOutcome { Done, BackupFailed, Failed, NoBackup }

// Import and reset replace the whole firewall policy, so the current policy is exported to an
// administrator-only folder first. No verified export means no change.
internal static class FirewallBackup
{
    internal const int Keep = 5;

    internal static string Root => Path.Combine(SecureStorage.RootDir, "firewall-backups-v1");

    internal static bool IsBackupName(string name) =>
        Regex.IsMatch(name, @"\Afirewall-[0-9]{8}-[0-9]{9}\.wfw\z", RegexOptions.CultureInvariant);

    internal static string NameFor(DateTime utc) =>
        "firewall-" + utc.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture) + ".wfw";

    // Newest first.
    internal static IReadOnlyList<string> List(string folder) =>
        Directory.Exists(folder)
            ? Directory.GetFiles(folder, "firewall-*.wfw").Where(f => IsBackupName(Path.GetFileName(f)))
                .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).ToArray()
            : Array.Empty<string>();

    internal static async Task<FirewallOutcome> ChangeAsync(string folder, DateTime utc,
        Func<string, Task<bool>> export, Func<string, bool> verify, Func<Task<bool>> change)
    {
        var path = Path.Combine(folder, NameFor(utc));
        if (File.Exists(path)) return FirewallOutcome.BackupFailed;
        if (!await export(path) || !File.Exists(path) || new FileInfo(path).Length == 0 || !verify(path))
            return FirewallOutcome.BackupFailed;
        bool done = await change();
        // Old copies are dropped only after a newer verified one exists.
        foreach (var old in List(folder).Skip(Keep)) File.Delete(old);
        return done ? FirewallOutcome.Done : FirewallOutcome.Failed;
    }

    // Puts back the newest saved policy. The policy being replaced is saved too, so this
    // can itself be undone.
    internal static async Task<FirewallOutcome> RestoreAsync(string folder, DateTime utc,
        Func<string, Task<bool>> export, Func<string, bool> verify, Func<string, Task<bool>> import)
    {
        var newest = List(folder).FirstOrDefault(verify);
        if (newest == null) return FirewallOutcome.NoBackup;
        return await ChangeAsync(folder, utc, export, verify, () => import(newest));
    }
}
