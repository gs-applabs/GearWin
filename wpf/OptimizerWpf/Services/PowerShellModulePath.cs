using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OptimizerWpf.Services;

// Windows PowerShell loads a module by the name of a command, searching PSModulePath. The inherited
// value includes folders under the user profile, so a file placed in Documents would run inside
// GearWin's elevated PowerShell. An elevated GearWin gives its child processes only folders that
// need administrator rights to change.
internal static class PowerShellModulePath
{
    internal static string Build(string? machineValue, string systemDirectory, string programFiles, Func<string, bool> isProtected)
    {
        var folders = new List<string>
        {
            Path.Combine(systemDirectory, @"WindowsPowerShell\v1.0\Modules"),
            Path.Combine(programFiles, @"WindowsPowerShell\Modules")
        };
        // Machine-wide additions of installed products are kept when they are protected.
        foreach (var entry in (machineValue ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var folder = Path.TrimEndingDirectorySeparator(entry.Trim().Trim('"'));
            if (!Path.IsPathFullyQualified(folder) || folder.StartsWith(@"\\", StringComparison.Ordinal)) continue;
            if (!folders.Contains(folder, StringComparer.OrdinalIgnoreCase) && isProtected(folder)) folders.Add(folder);
        }
        return string.Join(';', folders);
    }

    internal static string Current() => Build(
        Environment.GetEnvironmentVariable("PSModulePath", EnvironmentVariableTarget.Machine),
        Environment.SystemDirectory,
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        SecureStorage.IsDirectoryAdminOnlyWritable);

    // Changes this process only; the stored user and machine settings stay as they are.
    internal static void RestrictForElevatedProcess()
    {
        if (AdminService.IsElevated) Environment.SetEnvironmentVariable("PSModulePath", Current());
    }
}
