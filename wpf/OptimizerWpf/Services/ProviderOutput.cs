using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OptimizerWpf.Services;

// Parsers for the outdated reports of the optional package managers. Anything that is not a
// recognised report marks the scan incomplete instead of becoming an update or "nothing to do".
internal static class ProviderOutput
{
    private static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()! : "";

    // npm and pnpm print an object keyed by package name; npm lists a package found in several
    // places as an array. Older pnpm printed an array. No output at all means nothing is outdated.
    internal static List<WingetUpdate> Node(string output, string source, Action incomplete)
    {
        var list = new List<WingetUpdate>();
        var text = output.Trim();
        if (text.Length == 0) return list;
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            IEnumerable<(string Name, JsonElement Value)> entries;
            if (root.ValueKind == JsonValueKind.Object)
                entries = root.EnumerateObject().Select(p => (p.Name, p.Value));
            else if (root.ValueKind == JsonValueKind.Array)
                entries = root.EnumerateArray().Select(e => (Text(e, "name"), e));
            else { incomplete(); return list; }
            foreach (var group in entries.GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
            {
                // A package can appear at several installation locations. The
                // current update identity does not include that location, so
                // selecting the first result would silently guess the target.
                if (group.Count() != 1) { incomplete(); continue; }
                var (name, value) = group.Single();
                var rowValue = value;
                if (rowValue.ValueKind == JsonValueKind.Array)
                {
                    if (rowValue.GetArrayLength() != 1) { incomplete(); continue; }
                    rowValue = rowValue[0];
                }
                // {"error": ...} is npm's failure report, not a package.
                if (name.Length == 0 || rowValue.ValueKind != JsonValueKind.Object ||
                    (name == "error" && rowValue.TryGetProperty("code", out _))) { incomplete(); continue; }
                list.Add(new WingetUpdate(name, name, Text(rowValue, "current"), Text(rowValue, "latest"), source));
            }
        }
        catch (JsonException) { incomplete(); }
        return list;
    }

    internal static List<WingetUpdate> Composer(string output, Action incomplete)
    {
        var list = new List<WingetUpdate>();
        try
        {
            using var document = JsonDocument.Parse(output.Trim());
            var root = document.RootElement;
            // Nothing installed globally is reported as an empty array.
            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() == 0) return list;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("installed", out var installed) ||
                installed.ValueKind != JsonValueKind.Array) { incomplete(); return list; }
            foreach (var package in installed.EnumerateArray())
            {
                var name = Text(package, "name");
                if (name.Length == 0) { incomplete(); continue; }
                list.Add(new WingetUpdate(name, name, Text(package, "version"), Text(package, "latest"), "composer"));
            }
        }
        catch (JsonException) { incomplete(); }
        return list;
    }

    // "scoop status" mixes warnings and sentences with a table. Only rows under the table's
    // dashed ruler count; without a table only the "everything installed" report is empty.
    internal static List<WingetUpdate> Scoop(string output, Action incomplete)
    {
        var list = new List<WingetUpdate>();
        bool header = false, table = false, settled = false;
        foreach (var raw in output.Split('\n'))
        {
            var line = Regex.Replace(raw, "\u001b\\[[0-9;]*m", "").Trim();
            // The documented stale-bucket advisory can accompany a valid status
            // report. Other diagnostics are not rows or evidence of completeness.
            if (line.StartsWith("WARN ", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("WARNING:", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("ERROR ", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
            {
                if (!line.StartsWith("WARN  Scoop bucket(s) out of date.", StringComparison.OrdinalIgnoreCase))
                    incomplete();
                continue;
            }
            if (Regex.IsMatch(line, @"\AName\s+Installed Version\s+Latest Version(?:\s|$)", RegexOptions.IgnoreCase))
            {
                header = true;
                table = false;
                continue;
            }
            if (Regex.IsMatch(line, @"\A-{4}[- ]*\z"))
            {
                if (!header) incomplete();
                table = header;
                header = false;
                continue;
            }
            if (line.StartsWith("Latest versions for all apps are installed", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("Everything is ok", StringComparison.OrdinalIgnoreCase))
            {
                settled = true;
                table = false;
                continue;
            }
            if (!table) continue;
            if (line.Length == 0) { table = false; continue; }
            var parts = Regex.Split(line, @"\s+");
            // A removed manifest is not an available update.
            if (parts.Length >= 4 && parts[2].Equals("Manifest", StringComparison.OrdinalIgnoreCase) &&
                parts[3].Equals("removed", StringComparison.OrdinalIgnoreCase))
            {
                settled = true;
                continue;
            }
            if (parts.Length >= 3 && WingetService.IsSafePackageId(parts[0], "scoop") &&
                parts[1].Any(char.IsDigit) && parts[2].Any(char.IsDigit))
            {
                var row = new WingetUpdate(parts[0], parts[0], parts[1], parts[2], "scoop");
                if (WingetService.IsVerifiedProviderRow(row)) list.Add(row);
                else incomplete();
                settled = true;
            }
            else incomplete();
        }
        // A bare ruler/header or diagnostics-only output cannot confirm an empty scan.
        if (!settled) incomplete();
        return list;
    }

    // A fresh Windows lists "python.exe" in WindowsApps even without Python: it only offers the
    // Store. A real Store Python also registers its own package folder beside that alias.
    internal static bool IsPythonPlaceholder(string path, string windowsApps, Func<string, string, bool> anyFolder) =>
        Path.GetFileName(path).StartsWith("python", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Path.GetDirectoryName(path), windowsApps.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) &&
        !anyFolder(windowsApps, "PythonSoftwareFoundation.Python*");

    internal static bool ToolExists(string path)
    {
        if (!File.Exists(path)) return false;
        var windowsApps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps");
        try { return !IsPythonPlaceholder(path, windowsApps, (folder, pattern) => Directory.EnumerateDirectories(folder, pattern).Any()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    // Packages GearWin does not update itself, because their source or scope cannot be proved,
    // get the command the user can run in a normal, non-administrator terminal.
    internal static string? ManualCommand(string source, string id) => !WingetService.IsSafePackageId(id, source) ? null : source switch
    {
        "npm" => $"npm update {id}",
        "pnpm" => $"pnpm update {id}",
        "cargo" => $"cargo install {id} --force",
        "dotnet" => $"dotnet tool update --global {id}",
        "psmodule" => $"Update-Module -Name {id} -Scope CurrentUser",
        _ => null,
    };
}
