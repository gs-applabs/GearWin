using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace OptimizerWpf.Services;

// GearWin runs elevated. Games, documents, web pages and other applications are handed to the
// Windows shell (explorer.exe) instead of being started with this process's administrator token.
internal static class ShellLauncher
{
    private static readonly string[] Schemes =
    {
        "https", "http", "steam", "com.epicgames.launcher", "uplay", "ms-settings",
        "ms-windows-store", "ms-screenclip", "windowsdefender", "microsoft.windows.camera"
    };

    internal static ProcessStartInfo? Prepare(string? target)
    {
        if (string.IsNullOrWhiteSpace(target) || target.Length > 2048 || target.Any(ch => char.IsControl(ch) || ch == '"'))
            return null;
        bool allowed;
        if (Path.IsPathFullyQualified(target))
            // Local items only; a network location is never opened on the user's behalf.
            allowed = !target.StartsWith(@"\\", StringComparison.Ordinal) && (File.Exists(target) || Directory.Exists(target));
        else
            allowed = Uri.TryCreate(target, UriKind.Absolute, out var uri) && Schemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase);
        return allowed
            ? new ProcessStartInfo(SystemExecutables.Explorer, "\"" + target + "\"") { UseShellExecute = false }
            : null;
    }

    // True means the request reached the shell, not that the target finished opening.
    internal static bool Open(string? target)
    {
        var start = Prepare(target);
        if (start == null) return false;
        try
        {
            using var process = Process.Start(start);
            return process != null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            Trace.TraceWarning("Shell open failed: " + ex.GetType().Name);
            return false;
        }
    }
}
