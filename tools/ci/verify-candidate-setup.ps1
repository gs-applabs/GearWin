# Reuse the build's existing provenance and sidecar, checking the exact frozen
# installer before every full acceptance scenario. No publishing or rebuilding.
param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or -not $env:GITHUB_RUN_ID) { throw 'CI only' }
$dir = (Resolve-Path -LiteralPath $Directory).Path
$setup = Get-Item -LiteralPath (Join-Path $dir 'GearWin-Setup.exe')
$provenance = Get-Content -LiteralPath (Join-Path $dir 'GearWin-Setup.provenance.json') -Raw | ConvertFrom-Json
$sidecar = (Get-Content -LiteralPath (Join-Path $dir 'GearWin-Setup.exe.sha256') -Raw).Trim()
if ($sidecar -notmatch '^([0-9a-fA-F]{64})  GearWin-Setup\.exe$') { throw 'Invalid installer checksum sidecar' }
$expected = $Matches[1].ToLowerInvariant()
$actual = (Get-FileHash -LiteralPath $setup.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
$commit = (git rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $commit -notmatch '^[0-9a-f]{40}$') { throw 'Missing checkout identity' }
[xml]$project = Get-Content -LiteralPath 'wpf/OptimizerWpf/OptimizerWpf.csproj' -Raw
$versions = @($project.SelectNodes('/Project/PropertyGroup/Version'))
if ($versions.Count -ne 1) { throw 'Expected one declared application version' }
if ($actual -ne $expected -or $actual -ne $provenance.sha256 -or
    $provenance.commit -ne $commit -or [string]$provenance.runId -ne $env:GITHUB_RUN_ID -or
    $provenance.file -cne 'GearWin-Setup.exe' -or [long]$provenance.bytes -ne $setup.Length -or
    $setup.Length -le 0 -or $provenance.version -cne $versions[0].InnerText) {
    throw 'Frozen installer identity or provenance mismatch'
}
Write-Host "Verified exact setup: $commit / $($provenance.version) / $actual / $($setup.Length) bytes"
