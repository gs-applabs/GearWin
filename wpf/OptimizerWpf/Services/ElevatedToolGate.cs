using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace OptimizerWpf.Services;

// GearWin runs elevated, but package managers and SDI often live in folders any program of the
// user can modify. Such a tool runs only after the user has seen its full path and agreed.
// Files a batch wrapper or shim names literally are checked the same way. This informs the user;
// it is not a sandbox (paths a script computes while running are not known).
internal sealed class ElevatedToolGate
{
    private readonly Func<bool> _elevated;
    private readonly Func<string, bool> _protected;
    private readonly Func<string, IReadOnlyList<string>> _targets;
    private readonly ConcurrentDictionary<string, (string Stamp, bool Allowed)> _answers = new(StringComparer.OrdinalIgnoreCase);

    // Null result: nobody could be asked (no visible window). Nothing is remembered then.
    internal Func<string, bool?> Ask { get; set; }

    internal static ElevatedToolGate Current { get; } =
        new(() => AdminService.IsElevated, SecureStorage.IsProtectedFile, _ => null);

    internal ElevatedToolGate(Func<bool> elevated, Func<string, bool> isProtected, Func<string, bool?> ask,
        Func<string, IReadOnlyList<string>>? targets = null)
    {
        _targets = targets ?? WrapperTargets.Find;
        _elevated = elevated;
        _protected = isProtected;
        Ask = ask;
    }

    // Answers last for this session and for these exact file contents (size and write time).
    // A refusal is asked again only when the user starts an action that needs the tool.
    internal bool Allows(string path, bool userAction)
    {
        if (!_elevated()) return true;
        return AllowsFile(path, userAction) && _targets(path).All(target => AllowsFile(target, userAction));
    }

    private bool AllowsFile(string path, bool userAction)
    {
        if (_protected(path)) return true;
        var stamp = Stamp(path);
        if (_answers.TryGetValue(path, out var known) && known.Stamp == stamp && (known.Allowed || !userAction))
            return known.Allowed;
        var answer = Ask(path);
        if (answer == null) return false;
        _answers[path] = (stamp, answer.Value);
        return answer.Value;
    }

    private static string Stamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return "";
            // WinGet publishes portable tools such as SDI as links; the file behind the link counts.
            if (info.LinkTarget != null && info.ResolveLinkTarget(returnFinalTarget: true) is FileInfo { Exists: true } target)
                return target.FullName + ":" + target.Length + ":" + target.LastWriteTimeUtc.Ticks;
            return info.Length + ":" + info.LastWriteTimeUtc.Ticks;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    internal static bool? AskInWindow(string path)
    {
        var app = Application.Current;
        if (app == null) return null;
        return app.Dispatcher.Invoke<bool?>(() =>
        {
            if (!app.Windows.OfType<Window>().Any(w => w.IsVisible && w.WindowState != WindowState.Minimized)) return null;
            return ThemedMessageBox.Show(string.Format(LanguageService.T("Tool_UnprotectedWarning"), path),
                LanguageService.T("Tool_UnprotectedTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        });
    }

    // Resolves a tool the way a user shell would, but never from the current folder or a
    // relative PATH entry, so the file that is checked is the file that is started.
    internal static string? FindOnPath(string name, string? pathVariable, Func<string, bool> exists)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new[] { '\\', '/', ':', '"' }) >= 0) return null;
        var names = Path.HasExtension(name) ? new[] { name } : new[] { name + ".exe", name + ".cmd", name + ".bat" };
        foreach (var entry in (pathVariable ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var folder = entry.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(folder) || folder.StartsWith(@"\\", StringComparison.Ordinal)) continue;
            foreach (var candidate in names)
            {
                var full = Path.Combine(folder, candidate);
                if (exists(full)) return full;
            }
        }
        return null;
    }

    // Turns "cmd.exe /c tool args" or "tool.exe args" into a command naming the resolved file.
    // Null when the tool is not installed.
    internal static (string FileName, string Arguments, string Tool)? Pin(string fileName, string arguments, Func<string, string?> find)
    {
        bool shell = string.Equals(fileName, "cmd.exe", StringComparison.OrdinalIgnoreCase);
        var name = fileName;
        var rest = arguments;
        if (shell)
        {
            if (!arguments.StartsWith("/c ", StringComparison.Ordinal)) return null;
            var parts = arguments[3..].Split(' ', 2);
            name = parts[0];
            rest = parts.Length > 1 ? parts[1] : "";
        }
        var tool = find(name);
        if (tool == null) return null;
        var extension = Path.GetExtension(tool);
        if (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)) return (tool, rest, tool);
        // A path cmd.exe would reinterpret is not started at all.
        if (tool.IndexOfAny(new[] { '"', '%', '!', '^' }) >= 0) return null;
        return (SystemExecutables.System32("cmd.exe"), $"/d /s /c \"\"{tool}\" {rest}\"", tool);
    }
}
