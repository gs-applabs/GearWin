# Candidate distribution contract; never publishes.
function Get-GearWinCandidateName([string]$Version) {
    if ($Version -cnotmatch '^[0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?(?:-[0-9A-Za-z.-]+)?$') { throw 'Invalid candidate version' }
    "GearWin-Setup-$Version.exe"
}
function Get-GearWinManifestInput([string]$Path, [long]$MaxBytes) {
    $item = Get-Item -LiteralPath $Path -ErrorAction Stop
    if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Length -le 0 -or $item.Length -gt $MaxBytes) { throw "Invalid manifest input: $Path" }
    Get-Content -LiteralPath $item.FullName -Raw
}
function Assert-GearWinReleaseManifest([string]$Directory, [string]$Version, [string]$Commit, [string]$RunId) {
    $ErrorActionPreference = 'Stop'
    $name = Get-GearWinCandidateName $Version
    if ($Commit -cnotmatch '^[0-9a-f]{40}$') { throw 'Invalid candidate commit' }
    if ($RunId -cnotmatch '^[1-9][0-9]{0,19}
    if ($m.schema -ne 1 -or $m.product -cne 'GearWin' -or $m.channel -cne 'candidate' -or
        $m.publishAuthorized -isnot [bool] -or $m.publishAuthorized -ne $false -or
        $m.version -cne $Version -or $m.commit -cne $Commit -or [string]$m.runId -cne $RunId -or
        $m.platform -cne 'win-x64' -or $m.installer.name -cne $name -or
        $m.installer.checksum -cne "$name.sha256" -or $m.installer.sha256 -cnotmatch '^[0-9a-f]{64}$') {
        throw 'Candidate release manifest identity mismatch'
    }
    $file = Get-Item -LiteralPath (Join-Path $Directory $name)
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $file.Length -le 0 -or $file.Length -ne $m.installer.bytes) { throw 'Candidate installer size mismatch' }
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -cne $m.installer.sha256) { throw 'Candidate installer hash mismatch' }
    $sum = (Get-GearWinManifestInput (Join-Path $Directory "$name.sha256") 4096).Trim()
    if ($sum -cne "$hash  $name") { throw 'Candidate checksum sidecar mismatch' }
    $m
}
function New-GearWinReleaseManifest([string]$Directory, [string]$Version, [string]$Commit, [string]$RunId) {
    $ErrorActionPreference = 'Stop'
    $name = Get-GearWinCandidateName $Version
    if ($Commit -cnotmatch '^[0-9a-f]{40}$') { throw 'Invalid candidate commit' }
    if ($RunId -cnotmatch '^[1-9][0-9]{0,19} { throw 'Invalid candidate installer' }
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name" | Set-Content -LiteralPath (Join-Path $Directory "$name.sha256") -Encoding ASCII
    [ordered]@{
        schema = 1; product = 'GearWin'; channel = 'candidate'; publishAuthorized = $false
        version = $Version; commit = $Commit; runId = $RunId; platform = 'win-x64'
        installer = [ordered]@{ name = $name; bytes = $file.Length; sha256 = $hash; checksum = "$name.sha256" }
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Directory 'GearWin-release-manifest.json') -Encoding UTF8
    Assert-GearWinReleaseManifest $Directory $Version $Commit $RunId
}
) { throw 'Invalid candidate run ID' }
    $m = Get-GearWinManifestInput (Join-Path $Directory 'GearWin-release-manifest.json') 65536 | ConvertFrom-Json
    if ($m.schema -ne 1 -or $m.product -cne 'GearWin' -or $m.channel -cne 'candidate' -or
        $m.publishAuthorized -isnot [bool] -or $m.publishAuthorized -ne $false -or
        $m.version -cne $Version -or $m.commit -cne $Commit -or [string]$m.runId -cne $RunId -or
        $m.platform -cne 'win-x64' -or $m.installer.name -cne $name -or
        $m.installer.checksum -cne "$name.sha256" -or $m.installer.sha256 -cnotmatch '^[0-9a-f]{64}$') {
        throw 'Candidate release manifest identity mismatch'
    }
    $file = Get-Item -LiteralPath (Join-Path $Directory $name)
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $file.Length -le 0 -or $file.Length -ne $m.installer.bytes) { throw 'Candidate installer size mismatch' }
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -cne $m.installer.sha256) { throw 'Candidate installer hash mismatch' }
    $sum = (Get-Content -LiteralPath (Join-Path $Directory "$name.sha256") -Raw).Trim()
    if ($sum -cne "$hash  $name") { throw 'Candidate checksum sidecar mismatch' }
    $m
}
function New-GearWinReleaseManifest([string]$Directory, [string]$Version, [string]$Commit, [string]$RunId) {
    $ErrorActionPreference = 'Stop'
    $name = Get-GearWinCandidateName $Version
    if ($Commit -cnotmatch '^[0-9a-f]{40}$') { throw 'Invalid candidate commit' }
    $file = Get-Item -LiteralPath (Join-Path $Directory $name)
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $file.Length -le 0) { throw 'Invalid candidate installer' }
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name" | Set-Content -LiteralPath (Join-Path $Directory "$name.sha256") -Encoding ASCII
    [ordered]@{
        schema = 1; product = 'GearWin'; channel = 'candidate'; publishAuthorized = $false
        version = $Version; commit = $Commit; runId = $RunId; platform = 'win-x64'
        installer = [ordered]@{ name = $name; bytes = $file.Length; sha256 = $hash; checksum = "$name.sha256" }
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Directory 'GearWin-release-manifest.json') -Encoding UTF8
    Assert-GearWinReleaseManifest $Directory $Version $Commit $RunId
}
) { throw 'Invalid candidate run ID' }
    foreach ($sidecar in @("$name.sha256", 'GearWin-release-manifest.json')) {
        $existing = Get-Item -LiteralPath (Join-Path $Directory $sidecar) -ErrorAction SilentlyContinue
        if ($existing -and ($existing.PSIsContainer -or ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint))) { throw 'Unsafe candidate sidecar' }
    }
    $file = Get-Item -LiteralPath (Join-Path $Directory $name)
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $file.Length -le 0) { throw 'Invalid candidate installer' }
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name" | Set-Content -LiteralPath (Join-Path $Directory "$name.sha256") -Encoding ASCII
    [ordered]@{
        schema = 1; product = 'GearWin'; channel = 'candidate'; publishAuthorized = $false
        version = $Version; commit = $Commit; runId = $RunId; platform = 'win-x64'
        installer = [ordered]@{ name = $name; bytes = $file.Length; sha256 = $hash; checksum = "$name.sha256" }
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Directory 'GearWin-release-manifest.json') -Encoding UTF8
    Assert-GearWinReleaseManifest $Directory $Version $Commit $RunId
}
) { throw 'Invalid candidate run ID' }
    $m = Get-GearWinManifestInput (Join-Path $Directory 'GearWin-release-manifest.json') 65536 | ConvertFrom-Json
    if ($m.schema -ne 1 -or $m.product -cne 'GearWin' -or $m.channel -cne 'candidate' -or
        $m.publishAuthorized -isnot [bool] -or $m.publishAuthorized -ne $false -or
        $m.version -cne $Version -or $m.commit -cne $Commit -or [string]$m.runId -cne $RunId -or
        $m.platform -cne 'win-x64' -or $m.installer.name -cne $name -or
        $m.installer.checksum -cne "$name.sha256" -or $m.installer.sha256 -cnotmatch '^[0-9a-f]{64}$') {
        throw 'Candidate release manifest identity mismatch'
    }
    $file = Get-Item -LiteralPath (Join-Path $Directory $name)
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $file.Length -le 0 -or $file.Length -ne $m.installer.bytes) { throw 'Candidate installer size mismatch' }
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -cne $m.installer.sha256) { throw 'Candidate installer hash mismatch' }
    $sum = (Get-Content -LiteralPath (Join-Path $Directory "$name.sha256") -Raw).Trim()
    if ($sum -cne "$hash  $name") { throw 'Candidate checksum sidecar mismatch' }
    $m
}
function New-GearWinReleaseManifest([string]$Directory, [string]$Version, [string]$Commit, [string]$RunId) {
    $ErrorActionPreference = 'Stop'
    $name = Get-GearWinCandidateName $Version
    if ($Commit -cnotmatch '^[0-9a-f]{40}$') { throw 'Invalid candidate commit' }
    $file = Get-Item -LiteralPath (Join-Path $Directory $name)
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $file.Length -le 0) { throw 'Invalid candidate installer' }
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name" | Set-Content -LiteralPath (Join-Path $Directory "$name.sha256") -Encoding ASCII
    [ordered]@{
        schema = 1; product = 'GearWin'; channel = 'candidate'; publishAuthorized = $false
        version = $Version; commit = $Commit; runId = $RunId; platform = 'win-x64'
        installer = [ordered]@{ name = $name; bytes = $file.Length; sha256 = $hash; checksum = "$name.sha256" }
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Directory 'GearWin-release-manifest.json') -Encoding UTF8
    Assert-GearWinReleaseManifest $Directory $Version $Commit $RunId
}
