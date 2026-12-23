using System;
using System.IO;

namespace OptimizerWpf.Services;

// GearWin runs elevated. A bare executable name is resolved through the application
// folder, the current folder and PATH, so every Windows tool is named by full path.
internal static class SystemExecutables
{
    internal static string System32(string fileName) => Path.Combine(Environment.SystemDirectory, fileName);

    internal static string Windows(string fileName) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), fileName);

    internal static string PowerShell => System32(@"WindowsPowerShell\v1.0\powershell.exe");

    internal static string Explorer => Windows("explorer.exe");

    // winget is an App Execution Alias in the user's profile. It is named by that exact path,
    // never searched for, and an ordinary file left at the path is not started.
    internal static string? Winget() => AppExecutionAlias(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "winget.exe", File.GetAttributes);

    internal static string? AppExecutionAlias(string localAppData, string name, Func<string, FileAttributes> attributes)
    {
        if (!Path.IsPathFullyQualified(localAppData)) return null;
        var path = Path.Combine(localAppData, "Microsoft", "WindowsApps", name);
        try { return (attributes(path) & FileAttributes.ReparsePoint) != 0 ? path : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    // Optional vendor tool. Null when it is not installed in a protected program folder.
    internal static string? DellCommandUpdateUi()
    {
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var candidate = Path.Combine(Environment.GetFolderPath(folder), "Dell", "CommandUpdate", "dcu-ui.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
