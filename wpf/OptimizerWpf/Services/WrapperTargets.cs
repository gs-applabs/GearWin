using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace OptimizerWpf.Services;

// The files a batch wrapper or a Scoop shim names literally. Paths the script computes while
// running (loop variables, values it assigns itself) cannot be known and are not listed.
internal static class WrapperTargets
{
    private const int MaxBytes = 65536;
    private const int MaxTargets = 32;
    private const int MaxDepth = 2;

    private static readonly Regex Literal = new(
        @"(?<path>(?:%~dp0|%dp0%|(?<![A-Za-z])[A-Za-z]:\\|%(?:APPDATA|LOCALAPPDATA|USERPROFILE|ProgramData|ProgramFiles|ProgramFiles\(x86\)|SystemRoot)%\\)" +
        @"[^""\r\n|<>*?%]*?\.(?:exe|cmd|bat|ps1|js|dll))(?=[""\s)&]|\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline);

    internal static IReadOnlyList<string> Find(string tool) => Find(tool, File.Exists, ReadBounded, Environment.GetEnvironmentVariable);

    internal static IReadOnlyList<string> Find(string tool, Func<string, bool> exists, Func<string, string?> read,
        Func<string, string?> variable)
    {
        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { tool };
        var pending = new Queue<(string File, int Depth)>();
        pending.Enqueue((tool, 0));
        while (pending.Count > 0)
        {
            var (file, depth) = pending.Dequeue();
            if (depth >= MaxDepth) continue;
            foreach (var target in Named(file, read, variable))
            {
                if (found.Count >= MaxTargets) return found;
                if (!seen.Add(target) || !exists(target)) continue;
                found.Add(target);
                pending.Enqueue((target, depth + 1));
            }
        }
        return found;
    }

    private static IEnumerable<string> Named(string file, Func<string, string?> read, Func<string, string?> variable)
    {
        var extension = Path.GetExtension(file);
        var folder = Path.GetDirectoryName(file);
        if (string.IsNullOrEmpty(folder)) yield break;
        if (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            // Scoop starts the file named in "<tool>.shim" next to the executable.
            var shim = read(Path.ChangeExtension(file, ".shim"));
            if (shim == null) yield break;
            var match = Regex.Match(shim, @"^\s*path\s*=\s*""?(?<path>[^""\r\n]+?)""?\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (match.Success && Full(match.Groups["path"].Value) is { } target) yield return target;
            yield break;
        }
        if (!extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".bat", StringComparison.OrdinalIgnoreCase)) yield break;
        var text = read(file);
        if (text == null) yield break;
        text = Regex.Replace(text, @"^\s*@?(?:rem\b|::)[^\r\n]*", "", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        foreach (Match match in Literal.Matches(text.Replace("\r", "")))
        {
            var raw = match.Groups["path"].Value;
            raw = Regex.Replace(raw, @"\A(?:%~dp0|%dp0%)", _ => folder + "\\", RegexOptions.IgnoreCase);
            var variableMatch = Regex.Match(raw, @"\A%([^%]+)%");
            if (variableMatch.Success)
            {
                var value = variable(variableMatch.Groups[1].Value);
                if (string.IsNullOrEmpty(value)) continue;
                raw = value + raw[variableMatch.Length..];
            }
            if (Full(raw) is { } target) yield return target;
        }
    }

    private static string? Full(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal)) return null;
        try { return Path.GetFullPath(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }

    private static string? ReadBounded(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length <= MaxBytes ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
