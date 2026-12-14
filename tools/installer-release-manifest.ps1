# Candidate distribution contract; never publishes.
function Get-GearWinCandidateName([string]$Version) {
    if ($Version.Length -gt 64 -or $Version -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?(?:-[0-9A-Za-z.-]+)?\z') { throw 'Invalid candidate version' }
    "GearWin-Setup-$Version.exe"
}
function Get-GearWinManifestInput([string]$Path, [long]$MaxBytes) {
    $item = Get-Item -LiteralPath $Path -ErrorAction Stop
    if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Length -le 0 -or $item.Length -gt $MaxBytes) {
        throw 'Invalid manifest input'
    }
    # Keep one read handle, reject growth beyond the admission budget.
    $stream = [IO.File]::Open($item.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        if ($stream.Length -le 0 -or $stream.Length -gt $MaxBytes) { throw 'Invalid manifest input size' }
        $reader = [IO.StreamReader]::new($stream, [Text.Encoding]::UTF8, $true)
        try {
            $text = $reader.ReadToEnd()
            if ($stream.Length -gt $MaxBytes) { throw 'Invalid manifest input size' }
            $text
        } finally { $reader.Dispose() }
    } finally { $stream.Dispose() }
}
function Assert-GearWinReleaseManifest([string]$Directory, [string]$Version, [string]$Commit, [string]$RunId) {
    $ErrorActionPreference = 'Stop'
    $name = Get-GearWinCandidateName $Version
    if ($Commit -cnotmatch '\A[0-9a-f]{40}\z') { throw 'Invalid candidate commit' }
    if ($RunId -cnotmatch '\A[1-9][0-9]{0,19}\z') { throw 'Invalid candidate run ID' }
    $m = Get-GearWinManifestInput (Join-Path $Directory 'GearWin-release-manifest.json') 65536 | ConvertFrom-Json
    if ($m -isnot [System.Management.Automation.PSCustomObject] -or
        $m.installer -isnot [System.Management.Automation.PSCustomObject] -or
        ($m.schema -isnot [int] -and $m.schema -isnot [long]) -or
        $m.runId -isnot [string] -or
        ($m.installer.bytes -isnot [int] -and $m.installer.bytes -isnot [long])) {
        throw 'Candidate release manifest field type mismatch'
    }
    foreach ($key in @('product','channel','version','commit','platform')) {
        if ($m.$key -isnot [string]) { throw 'Candidate release manifest string field mismatch' }
    }
    foreach ($key in @('name','checksum','sha256')) {
        if ($m.installer.$key -isnot [string]) { throw 'Candidate installer string field mismatch' }
    }
    if ($m.schema -ne 1 -or $m.product -cne 'GearWin' -or $m.channel -cne 'candidate' -or
        $m.publishAuthorized -isnot [bool] -or $m.publishAuthorized -ne $false -or
        $m.version -cne $Version -or $m.commit -cne $Commit -or [string]$m.runId -cne $RunId -or
        $m.platform -cne 'win-x64' -or $m.installer.name -cne $name -or
        $m.installer.checksum -cne "$name.sha256" -or $m.installer.sha256 -cnotmatch '\A[0-9a-f]{64}\z') {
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
    if ($Commit -cnotmatch '\A[0-9a-f]{40}\z') { throw 'Invalid candidate commit' }
    if ($RunId -cnotmatch '\A[1-9][0-9]{0,19}\z') { throw 'Invalid candidate run ID' }
    $file = Get-Item -LiteralPath (Join-Path $Directory $name)
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $file.Length -le 0) { throw 'Invalid candidate installer' }
    foreach ($sidecar in @("$name.sha256", 'GearWin-release-manifest.json')) {
        $existing = Get-Item -LiteralPath (Join-Path $Directory $sidecar) -ErrorAction SilentlyContinue
        if ($existing -and ($existing.PSIsContainer -or ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
            throw 'Unsafe candidate sidecar'
        }
    }
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name" | Set-Content -LiteralPath (Join-Path $Directory "$name.sha256") -Encoding ASCII
    [ordered]@{
        schema = 1; product = 'GearWin'; channel = 'candidate'; publishAuthorized = $false
        version = $Version; commit = $Commit; runId = $RunId; platform = 'win-x64'
        installer = [ordered]@{ name = $name; bytes = $file.Length; sha256 = $hash; checksum = "$name.sha256" }
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Directory 'GearWin-release-manifest.json') -Encoding UTF8
    Assert-GearWinReleaseManifest $Directory $Version $Commit $RunId
}
