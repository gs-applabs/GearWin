using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Security;
using Microsoft.Win32;

namespace OptimizerWpf.Services;

internal enum PageFileMode { Unknown, Automatic, SystemSized, Custom, None }

internal sealed record PageFileReport(PageFileMode Mode, IReadOnlyList<string> Entries);
internal sealed record PageFileUsageRow(string Path, uint Allocated, uint Current, uint Peak, bool Temporary)
{
    internal double? Percent => Allocated == 0 ? null : 100d * Current / Allocated;
}

// Read only. The page file is changed in Windows' own dialog, which validates the sizes and asks
// for the restart; GearWin never writes these values.
internal static class PageFileStatus
{
    internal const string KeyPath = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";

    // Each entry is "path [initialMB maximumMB]". "?:\pagefile.sys" means Windows manages every drive,
    // zero sizes mean Windows chooses the size on that drive, and no entry means no page file.
    internal static PageFileReport Parse(object? value)
    {
        if (value is not string[] raw) return new(PageFileMode.Unknown, Array.Empty<string>());
        var entries = raw.Select(line => line?.Trim() ?? "").Where(line => line.Length > 0).ToArray();
        if (entries.Length == 0) return new(PageFileMode.None, entries);
        var shown = new List<string>();
        bool automatic = false, custom = false;
        foreach (var entry in entries)
        {
            var parts = entry.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            long initial = 0, maximum = 0;
            int sizes = parts.Length >= 3
                && long.TryParse(parts[^2], NumberStyles.None, CultureInfo.InvariantCulture, out initial)
                && long.TryParse(parts[^1], NumberStyles.None, CultureInfo.InvariantCulture, out maximum) ? 2 : 0;
            var path = string.Join(' ', parts.Take(parts.Length - sizes));
            if (path.StartsWith(@"\??\", StringComparison.Ordinal)) path = path[4..];
            if (!path.EndsWith("pagefile.sys", StringComparison.OrdinalIgnoreCase))
                return new(PageFileMode.Unknown, entries);
            if (path.StartsWith("?:", StringComparison.Ordinal)) automatic = true;
            if (initial != 0 || maximum != 0)
            {
                custom = true;
                shown.Add($"{path}  {initial}–{maximum} MB");
            }
            else shown.Add(path);
        }
        return new(custom ? PageFileMode.Custom : automatic ? PageFileMode.Automatic : PageFileMode.SystemSized, shown);
    }

    internal static PageFileUsageRow? ParseUsage(string? path, object? allocated, object? current, object? peak, object? temporary)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 1024 || path.Any(char.IsControl) ||
            allocated is not uint a || current is not uint c || peak is not uint p ||
            temporary is not bool t || c > a || p < c) return null;
        return new(path, a, c, p, t);
    }

    // Runtime measurements are separate from next-boot configuration.
    // Null means the provider could not give a complete observation; empty is valid.
    internal static IReadOnlyList<PageFileUsageRow>? ReadUsage()
    {
        try
        {
            var rows = new List<PageFileUsageRow>();
            using var searcher = new ManagementObjectSearcher("SELECT Name, AllocatedBaseSize, CurrentUsage, PeakUsage, TempPageFile FROM Win32_PageFileUsage");
            searcher.Options.Timeout = TimeSpan.FromSeconds(10);
            using var found = searcher.Get();
            foreach (ManagementBaseObject item in found)
            {
                using (item)
                {
                    var row = ParseUsage(item["Name"] as string, item["AllocatedBaseSize"], item["CurrentUsage"], item["PeakUsage"], item["TempPageFile"]);
                    if (row == null || rows.Count >= 64 ||
                        rows.Any(x => string.Equals(x.Path, row.Path, StringComparison.OrdinalIgnoreCase))) return null;
                    rows.Add(row);
                }
            }
            return rows;
        }
        catch { return null; }
    }

    internal static PageFileReport Read()
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = root.OpenSubKey(KeyPath);
            var report = Parse(key?.GetValue("PagingFiles"));
            // The automatic placeholder names no drive; show the files Windows actually created.
            if (report.Mode == PageFileMode.Automatic && key?.GetValue("ExistingPageFiles") is string[] existing)
            {
                var real = existing.Select(path => path.StartsWith(@"\??\", StringComparison.Ordinal) ? path[4..] : path)
                    .Where(path => path.Length > 0).ToArray();
                if (real.Length > 0) return report with { Entries = real };
            }
            return report;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return new(PageFileMode.Unknown, Array.Empty<string>());
        }
    }
}
