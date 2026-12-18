# Reuse the build's exact alias contract for every existing acceptance scenario.
param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or -not $env:GITHUB_RUN_ID) { throw 'CI only' }
. "$PSScriptRoot/../installer-release-manifest.ps1"
$dir = (Resolve-Path -LiteralPath $Directory).Path
$commit = git rev-parse HEAD
if ($LASTEXITCODE -ne 0 -or $commit -cnotmatch '\A[0-9a-f]{40}\z') { throw 'Missing checkout identity' }
if ($env:GITHUB_SHA -and $env:GITHUB_SHA -cne $commit) { throw 'Checkout differs from workflow commit' }
[xml]$project = Get-Content -LiteralPath 'wpf/OptimizerWpf/OptimizerWpf.csproj' -Raw
$versions = @($project.SelectNodes('/Project/PropertyGroup/Version'))
if ($versions.Count -ne 1) { throw 'Expected one declared application version' }
$p = Assert-GearWinCandidateAlias $dir $versions[0].InnerText $commit ([string]$env:GITHUB_RUN_ID)
Write-Host "Verified exact setup: $commit / $($p.version) / $($p.sha256) / $($p.bytes) bytes"
