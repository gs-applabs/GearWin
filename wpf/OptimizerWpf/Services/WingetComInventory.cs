using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace OptimizerWpf.Services;

internal sealed record WingetComRow(string Id, string Source, string Installed, string[] Versions)
{
    public bool UpdateAvailable { get; init; } = true;
}
internal sealed record WingetComComparison(int Matched, int CliOnly, int ComOnly, int Conflicts);

internal static class WingetComInventory
{
    // Do not import an arbitrary user module into the elevated GearWin process.
    // Only the already installed machine module is eligible; no download or repair.
    private const string Query = @"
$roots = @([IO.Path]::Combine([Environment]::GetFolderPath('ProgramFiles'),'WindowsPowerShell','Modules'),
           [IO.Path]::Combine([Environment]::GetFolderPath('ProgramFiles'),'PowerShell','Modules'))
$env:PSModulePath = $roots -join ';'
$m = Get-Module -ListAvailable -Name Microsoft.WinGet.Client | Sort-Object Version -Descending | Select-Object -First 1
if ($null -eq $m) { throw 'Machine WinGet client unavailable' }
$path = [IO.Path]::GetFullPath($m.Path)
if (-not ($roots | Where-Object { $path.StartsWith($_ + '\',[StringComparison]::OrdinalIgnoreCase) })) { throw 'Untrusted module path' }
$p = Get-Item -LiteralPath $path
while ($null -ne $p) {
    if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse module path' }
    if ($p -is [IO.FileInfo]) { $p = $p.Directory } else { $p = $p.Parent }
}
Import-Module -Name $path -ErrorAction Stop
$rows = @(Microsoft.WinGet.Client\Get-WinGetPackage | Where-Object { $_.Source -eq 'winget' } |
    ForEach-Object { [PSCustomObject]@{ Id=[string]$_.Id; Source=[string]$_.Source; Installed=[string]$_.InstalledVersion; Versions=@($_.AvailableVersions); UpdateAvailable=[bool]$_.IsUpdateAvailable } })
ConvertTo-Json -InputObject $rows -Depth 4 -Compress
";
    internal static async Task<IReadOnlyList<WingetComRow>?> ReadAsync(CancellationToken ct)
    {
        try
        {
            var result = await RecoveryMetadataProbe.ReadPowerShellQueryAsync(Query, TimeSpan.FromSeconds(45), 262144, ct).ConfigureAwait(false);
            return result.Success ? Parse(result.Output) : null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return null; }
    }

    internal static IReadOnlyList<WingetComRow>? Parse(string json)
    {
        try
        {
            var rows = JsonSerializer.Deserialize<WingetComRow[]>(json);
            if (rows == null || rows.Length > 4096) return null;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                if (row == null || row.Source != "winget" || !Safe(row.Id, 256) ||
                    !Safe(row.Installed, 128) || row.Versions == null || row.Versions.Length > 1024 || (row.UpdateAvailable && row.Versions.Length == 0) ||
                    row.Versions.Any(v => !Safe(v, 128)) || !seen.Add(row.Id)) return null;
            }
            return rows;
        }
        catch (JsonException) { return null; }
    }
    private static bool Safe(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Length <= max && !value.Any(char.IsControl);

    // COM lists versions, not necessarily the applicable/pin-eligible target.
    // Publish discrepancies as review-only rows, never invent a target.
    internal static IReadOnlyList<WingetUpdate> Reconcile(IEnumerable<WingetUpdate> cli, IReadOnlyList<WingetComRow> com)
    {
        var native = com.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<WingetUpdate>();
        foreach (var row in cli)
        {
            if (row.Source != "winget") { rows.Add(row); continue; }
            seen.Add(row.Id);
            bool conflict = native.TryGetValue(row.Id, out var item) &&
                (!item.UpdateAvailable || !string.Equals(item.Installed, row.CurrentVersion, StringComparison.OrdinalIgnoreCase) ||
                 !item.Versions.Contains(row.AvailableVersion, StringComparer.OrdinalIgnoreCase));
            rows.Add(conflict ? row with { ReviewOnly = true } : row);
        }
        foreach (var row in com.Where(x => x.UpdateAvailable))
            if (!seen.Contains(row.Id) && WingetService.IsSafePackageId(row.Id, "winget"))
                rows.Add(new WingetUpdate(row.Id, row.Id, row.Installed, "—", "winget") { ReviewOnly = true });
        return rows;
    }

    internal static WingetComComparison Compare(IEnumerable<WingetUpdate> cli, IReadOnlyList<WingetComRow> com)
    {
        var native = com.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int matched = 0, cliOnly = 0, conflicts = 0;
        foreach (var row in cli.Where(x => x.Source == "winget"))
        {
            if (!seen.Add(row.Id)) continue;
            if (!native.TryGetValue(row.Id, out var item)) { cliOnly++; continue; }
            if (item.UpdateAvailable && string.Equals(item.Installed, row.CurrentVersion, StringComparison.OrdinalIgnoreCase) &&
                item.Versions.Contains(row.AvailableVersion, StringComparer.OrdinalIgnoreCase)) matched++;
            else conflicts++;
        }
        return new(matched, cliOnly, native.Values.Count(x => x.UpdateAvailable && !seen.Contains(x.Id)), conflicts);
    }
}
