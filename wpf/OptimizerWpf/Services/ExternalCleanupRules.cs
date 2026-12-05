using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace OptimizerWpf.Services;

internal sealed record ExternalRule(string Name, QuickCleanService.CleanupRule Rule);

internal sealed record ExternalRuleSet(IReadOnlyList<ExternalRule> Rules, int Rejected);

// A deliberately small subset of the Winapp2.ini format, read from a file the user picks.
// Only FileKey entries inside the user's profile, in folders whose name says they hold cache,
// log, temporary or crash data, are accepted. Anything the subset cannot honour exactly
// (exclusions, warnings, wildcard folders, whole-folder removal) rejects its whole section.
// Registry entries are never acted on. Nothing is downloaded and nothing is shipped.
internal static class ExternalCleanupRules
{
    internal const int MaxFileBytes = 1024 * 1024;
    private const int MaxSections = 500;
    private const int MaxRules = 200;
    private static readonly TimeSpan MinAge = TimeSpan.FromDays(2);

    private static readonly string[] Bases = { "LocalAppData", "AppData", "LocalLowAppData" };
    private static readonly string[] Disposable = { "cache", "log", "temp", "tmp", "crash", "dump" };

    internal static string? KnownBase(string name)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return name.ToLowerInvariant() switch
        {
            "localappdata" => local,
            "appdata" => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "locallowappdata" => Path.GetDirectoryName(local) is { } parent ? Path.Combine(parent, "LocalLow") : null,
            _ => null,
        };
    }

    internal static ExternalRuleSet Parse(string text, Func<string, string?> resolve)
    {
        if (text.Length > MaxFileBytes) throw new InvalidDataException("Oversized rule file.");
        var sections = new List<(string Name, List<(string Key, string Value)> Entries)>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim().TrimStart('﻿');
            if (line.Length == 0 || line[0] == ';') continue;
            if (line[0] == '[' && line[^1] == ']')
            {
                if (sections.Count == MaxSections) throw new InvalidDataException("Too many rule sections.");
                sections.Add((line[1..^1].Trim(), new()));
                continue;
            }
            int equals = line.IndexOf('=');
            if (equals > 0 && sections.Count > 0)
                sections[^1].Entries.Add((line[..equals].Trim(), line[(equals + 1)..].Trim()));
        }

        var rules = new List<ExternalRule>();
        int rejected = 0;
        foreach (var (name, entries) in sections)
        {
            var accepted = new List<ExternalRule>();
            bool refuse = name.Length is 0 or > 120 || name.Any(char.IsControl) ||
                entries.Any(e => e.Key.StartsWith("ExcludeKey", StringComparison.OrdinalIgnoreCase) ||
                    e.Key.Equals("Warning", StringComparison.OrdinalIgnoreCase));
            foreach (var (key, value) in entries)
            {
                if (refuse || !Regex.IsMatch(key, @"\AFileKey[0-9]{0,3}\z", RegexOptions.IgnoreCase)) continue;
                var parsed = ParseFileKey(name, value, resolve);
                if (parsed == null) refuse = true;
                else accepted.AddRange(parsed);
            }
            if (refuse || accepted.Count == 0 || rules.Count + accepted.Count > MaxRules) rejected++;
            else rules.AddRange(accepted);
        }
        return new(rules, rejected);
    }

    private static List<ExternalRule>? ParseFileKey(string name, string value, Func<string, string?> resolve)
    {
        var parts = value.Split('|');
        if (parts.Length is < 2 or > 3) return null;
        bool recursive = false;
        if (parts.Length == 3)
        {
            if (!parts[2].Equals("RECURSE", StringComparison.OrdinalIgnoreCase)) return null;
            recursive = true;
        }
        var match = Regex.Match(parts[0], @"\A%([A-Za-z]+)%\\(.+?)\\?\z");
        if (!match.Success || !Bases.Contains(match.Groups[1].Value, StringComparer.OrdinalIgnoreCase)) return null;
        var root = resolve(match.Groups[1].Value);
        if (string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(root)) return null;
        var components = match.Groups[2].Value.Split('\\');
        // At least "<application>\<folder>", every part a literal name.
        if (components.Length < 2 || components.Any(c => c.Length == 0 || c is "." or ".." || c.EndsWith('.') ||
                c.EndsWith(' ') || c.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) return null;
        if (!Disposable.Any(word => components[^1].Contains(word, StringComparison.OrdinalIgnoreCase))) return null;
        var folder = Path.Combine(new[] { root }.Concat(components).ToArray());
        if (MaintenancePaths.IsProtectedMaintenancePath(folder)) return null;
        var patterns = parts[1].Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (patterns.Length is 0 or > 16 || patterns.Any(p => p.Length > 100 || p.Contains("..") ||
                p.IndexOfAny(new[] { '\\', '/', ':', '"', '<', '>', '|', '%' }) >= 0 || p.Any(char.IsControl))) return null;
        return patterns.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => new ExternalRule(name, new("External", folder, MinAge, recursive, p == "*.*" ? "*" : p))).ToList();
    }

    internal static ExternalRuleSet Load(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length > MaxFileBytes) throw new InvalidDataException("Unsupported rule file.");
        return Parse(File.ReadAllText(path), KnownBase);
    }
}
