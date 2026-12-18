using System;
using System.IO;

namespace OptimizerWpf.Services;

// Fixed installed companion only; never derive an executable or arguments
// from game metadata, receipt content, ZIP files or user input.
internal static class ModHostAccess
{
    internal static string? Candidate(string applicationDirectory, Func<string, bool> isOrdinaryFile)
    {
        try
        {
            if (!Path.IsPathFullyQualified(applicationDirectory)) return null;
            var root = Path.GetFullPath(applicationDirectory);
            if (string.Equals(Path.TrimEndingDirectorySeparator(root),
                Path.TrimEndingDirectorySeparator(Path.GetPathRoot(root)!), StringComparison.OrdinalIgnoreCase))
                return null;
            var path = Path.Combine(root, "ModHost", "GearWin.ModHost.exe");
            return MaintenancePaths.IsWithin(root, path) && isOrdinaryFile(path) ? path : null;
        }
        catch { return null; }
    }

    internal static string? InstalledTarget() => Candidate(AppContext.BaseDirectory,
        p => MaintenancePaths.IsOrdinaryLocalPath(p) && File.Exists(p));

    // Explorer handoff only. The companion itself refuses elevated execution.
    // Success here means a shell request, not completion of any mod operation.
    internal static bool Open() => InstalledTarget() is string target && ShellLauncher.Open(target);
}
