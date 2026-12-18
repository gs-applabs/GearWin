$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/installer-release-manifest.ps1"
$dir = Join-Path ([IO.Path]::GetTempPath()) ('gw-manifest-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
try {
    $version = '7.5.0-dev.1'; $commit = '0123456789abcdef0123456789abcdef01234567'; $run = '123'
    $name = Get-GearWinCandidateName $version
    $file = Join-Path $dir $name
    [IO.File]::WriteAllBytes($file, [byte[]](1,2,3,4))
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    $null = Assert-GearWinReleaseManifest $dir $version $commit $run
    function Reject([scriptblock]$Action, [string]$Label) {
        $rejected = $false
        try { & $Action | Out-Null } catch { $rejected = $true }
        if (!$rejected) { throw "Expected rejection: $Label" }
        Write-Host "PASS reject $Label"
    }
    Reject { Assert-GearWinReleaseManifest $dir '7.3.1' $commit $run } 'wrong version'
    Reject { Assert-GearWinReleaseManifest $dir ($version) ('f' * 40) $run } 'wrong commit'
    Reject { Assert-GearWinReleaseManifest $dir $version $commit '999' } 'wrong run'
    Reject { New-GearWinReleaseManifest $dir ($version + "`n") $commit $run } 'version trailing newline'
    Reject { New-GearWinReleaseManifest $dir $version ($commit + "`n") $run } 'commit trailing newline'
    Reject { New-GearWinReleaseManifest $dir $version $commit ($run + "`n") } 'run trailing newline'
    [IO.File]::WriteAllBytes($file, [byte[]](1,2,3,5))
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'same-length tampering'
    [IO.File]::WriteAllBytes($file, [byte[]](1,2,3))
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'truncation'
    [IO.File]::WriteAllBytes($file, [byte[]]@())
    Reject { New-GearWinReleaseManifest $dir $version $commit $run } 'empty installer'
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'empty installer on validation'
    [IO.File]::WriteAllBytes($file, [byte[]](1,2,3,4))
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    $sumPath = Join-Path $dir "$name.sha256"
    (Get-Content -LiteralPath $sumPath -Raw).Replace($name,'other.exe') | Set-Content -LiteralPath $sumPath
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'wrong sidecar filename'
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    $manifestPath = Join-Path $dir 'GearWin-release-manifest.json'
    $m = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $m.publishAuthorized = $true
    $m | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestPath
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'publication flag'
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    $m = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $m.installer.name = '..\other.exe'
    $m | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestPath
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'path substitution'
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    ('x' * 4097) | Set-Content -LiteralPath $sumPath
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'oversized checksum'
    Reject { New-GearWinReleaseManifest $dir $version $commit 'not-a-run' } 'invalid run ID'
    Reject { New-GearWinReleaseManifest $dir $version $commit '0123' } 'noncanonical run ID'
    Reject { Assert-GearWinReleaseManifest $dir $version $commit '0' } 'zero run ID'
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    ('x' * 65537) | Set-Content -LiteralPath $manifestPath
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'oversized manifest'
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    Remove-Item -LiteralPath $sumPath
    New-Item -ItemType Directory -Path $sumPath | Out-Null
    Reject { New-GearWinReleaseManifest $dir $version $commit $run } 'directory sidecar'
    Remove-Item -LiteralPath $sumPath
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    $null = Assert-GearWinReleaseManifest $dir $version $commit $run
    $m = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $m.runId = 123
    $m | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestPath
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'numeric run ID field'
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    $m = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $m.installer.bytes = '4'
    $m | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestPath
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'string size field'
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    $m = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $m.product = @('GearWin')
    $m | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestPath
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'array product field'
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    $raw = Get-Content -LiteralPath $manifestPath -Raw
    ('{"publishAuthorized":true,' + $raw.TrimStart().Substring(1)) | Set-Content -LiteralPath $manifestPath
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'duplicate publication flag'
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    $raw = Get-Content -LiteralPath $manifestPath -Raw
    $raw.Replace('"runId"', '"run\u0049d"') | Set-Content -LiteralPath $manifestPath
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'escaped identity field'
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    $raw = Get-Content -LiteralPath $manifestPath -Raw
    [IO.File]::WriteAllText($manifestPath, $raw, [Text.Encoding]::Unicode)
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'UTF-16 manifest'
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    [IO.File]::WriteAllBytes($manifestPath, [byte[]](255, 254, 253))
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $run } 'invalid UTF-8 manifest'
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    $null = Assert-GearWinReleaseManifest $dir $version $commit $run
    if (@(Get-ChildItem -LiteralPath $dir -Filter '*.tmp').Count -ne 0) { throw 'Orphan candidate sidecar staging file' }
    $alias = New-GearWinCandidateAlias $dir $version $commit $run
    if ($alias.sha256 -cne (Get-GearWinInstallerIdentity $file).sha256) { throw 'Alias hash mismatch' }
    $null = Assert-GearWinCandidateAlias $dir $version $commit $run
    $aliasFile = Join-Path $dir 'GearWin-Setup.exe'
    $aliasMeta = Join-Path $dir 'GearWin-Setup.provenance.json'
    Reject { Assert-GearWinCandidateAlias $dir $version $commit '999' } 'alias wrong run'
    [IO.File]::WriteAllBytes($aliasFile, [byte[]](4,3,2,1))
    Reject { Assert-GearWinCandidateAlias $dir $version $commit $run } 'alias tampering'
    $null = New-GearWinCandidateAlias $dir $version $commit $run
    $p = Get-Content -LiteralPath $aliasMeta -Raw | ConvertFrom-Json
    $p.bytes = '4'
    $p | ConvertTo-Json | Set-Content -LiteralPath $aliasMeta
    Reject { Assert-GearWinCandidateAlias $dir $version $commit $run } 'alias string byte count'
    $null = New-GearWinCandidateAlias $dir $version $commit $run
    $raw = Get-Content -LiteralPath $aliasMeta -Raw
    ('{"runId":"999",' + $raw.TrimStart().Substring(1)) | Set-Content -LiteralPath $aliasMeta
    Reject { Assert-GearWinCandidateAlias $dir $version $commit $run } 'alias duplicate run ID'
    $null = New-GearWinCandidateAlias $dir $version $commit $run
    $null = Assert-GearWinCandidateAlias $dir $version $commit $run
    if (@(Get-ChildItem -LiteralPath $dir -Filter '*.tmp').Count -ne 0) { throw 'Orphan alias staging file' }
    # A local build has a separate channel and cannot supply CI provenance.
    $localId = 'local-' + [Guid]::NewGuid().ToString('N')
    $local = New-GearWinReleaseManifest $dir $version $commit $localId -LocalCandidate
    if ($local.channel -cne 'local-candidate' -or $local.publishAuthorized) { throw 'Invalid local candidate channel' }
    $null = Assert-GearWinReleaseManifest $dir $version $commit $localId -LocalCandidate
    Reject { Assert-GearWinReleaseManifest $dir $version $commit $localId } 'local candidate as CI evidence'
    Reject { New-GearWinCandidateAlias $dir $version $commit $localId } 'local candidate as CI alias'
    Reject { New-GearWinReleaseManifest $dir $version $commit $run -LocalCandidate } 'CI run as local ID'
    $null = New-GearWinReleaseManifest $dir $version $commit $run
    $null = New-GearWinCandidateAlias $dir $version $commit $run
    Write-Host 'PASS candidate manifest fixture'
} finally { Remove-Item -LiteralPath $dir -Recurse -Force }
