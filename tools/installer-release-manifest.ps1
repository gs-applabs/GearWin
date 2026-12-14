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
        # Read the admitted bytes, not an unbounded decoded string. Accept
        # only strict UTF-8 (optional UTF-8 BOM for older PowerShell output).
        if ($MaxBytes -le 0 -or $MaxBytes -gt 65536) { throw 'Invalid manifest input budget' }
        $buffer = [byte[]]::new([int]($MaxBytes + 1))
        $length = 0
        while ($length -lt $buffer.Length) {
            $read = $stream.Read($buffer, $length, $buffer.Length - $length)
            if ($read -eq 0) { break }
            $length += $read
        }
        if ($length -le 0 -or $length -gt $MaxBytes -or $stream.Length -ne $length) { throw 'Invalid manifest input size' }
        $offset = 0
        if ($length -ge 3 -and $buffer[0] -eq 239 -and $buffer[1] -eq 187 -and $buffer[2] -eq 191) { $offset = 3 }
        ([Text.UTF8Encoding]::new($false, $true)).GetString($buffer, $offset, ($length - $offset))
    } finally { $stream.Dispose() }
}
# Length and digest are observations of the same locked file, not two paths
# that could refer to different installer contents during validation.
function Get-GearWinInstallerIdentity([string]$Path) {
    $item = Get-Item -LiteralPath $Path -ErrorAction Stop
    if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Invalid candidate installer'
    }
    $stream = [IO.File]::Open($item.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        $length = $stream.Length
        if ($length -le 0) { throw 'Invalid candidate installer size' }
        $sha = [Security.Cryptography.SHA256]::Create()
        try {
            $hash = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '').ToLowerInvariant()
            if ($stream.Position -ne $length -or $stream.Length -ne $length) { throw 'Candidate installer changed during hashing' }
            [pscustomobject]@{ bytes = $length; sha256 = $hash }
        } finally { $sha.Dispose() }
    } finally { $stream.Dispose() }
}
function Assert-GearWinReleaseManifest([string]$Directory, [string]$Version, [string]$Commit, [string]$RunId, [switch]$LocalCandidate) {
    $ErrorActionPreference = 'Stop'
    $name = Get-GearWinCandidateName $Version
    if ($Commit -cnotmatch '\A[0-9a-f]{40}\z') { throw 'Invalid candidate commit' }
    $channel = 'candidate'
    if ($LocalCandidate) {
        if ($RunId -cnotmatch '\Alocal-[0-9a-f]{32}\z') { throw 'Invalid local candidate ID' }
        $channel = 'local-candidate'
    } elseif ($RunId -cnotmatch '\A[1-9][0-9]{0,19}\z') { throw 'Invalid candidate run ID' }
    $raw = Get-GearWinManifestInput (Join-Path $Directory 'GearWin-release-manifest.json') 65536
    # Candidate schema is a closed ASCII scalar contract. No valid field
    # contains escapes. Detect duplicates before ConvertFrom-Json can coerce them.
    $expectedKeys = @('schema','product','channel','publishAuthorized','version','commit','runId','platform','installer','name','bytes','sha256','checksum')
    if ($raw.Contains('\') -or $raw.TrimStart()[0] -ne '{') { throw 'Noncanonical candidate manifest' }
    $keys = [regex]::Matches($raw, '"([A-Za-z][A-Za-z0-9]*)"\s*:') | ForEach-Object { $_.Groups[1].Value }
    if (@($keys).Count -ne $expectedKeys.Count) { throw 'Candidate manifest field count mismatch' }
    foreach ($key in $expectedKeys) {
        if (@($keys | Where-Object { $_ -ceq $key }).Count -ne 1) { throw 'Duplicate or missing candidate manifest field' }
    }
    $m = $raw | ConvertFrom-Json
    if (@($m.PSObject.Properties.Name).Count -ne 9 -or @($m.installer.PSObject.Properties.Name).Count -ne 4) {
        throw 'Candidate manifest object shape mismatch'
    }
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
    if ($m.schema -ne 1 -or $m.product -cne 'GearWin' -or $m.channel -cne $channel -or
        $m.publishAuthorized -isnot [bool] -or $m.publishAuthorized -ne $false -or
        $m.version -cne $Version -or $m.commit -cne $Commit -or [string]$m.runId -cne $RunId -or
        $m.platform -cne 'win-x64' -or $m.installer.name -cne $name -or
        $m.installer.checksum -cne "$name.sha256" -or $m.installer.sha256 -cnotmatch '\A[0-9a-f]{64}\z') {
        throw 'Candidate release manifest identity mismatch'
    }
    $identity = Get-GearWinInstallerIdentity (Join-Path $Directory $name)
    if ($identity.bytes -ne $m.installer.bytes) { throw 'Candidate installer size mismatch' }
    $hash = $identity.sha256
    if ($hash -cne $m.installer.sha256) { throw 'Candidate installer hash mismatch' }
    $sum = (Get-GearWinManifestInput (Join-Path $Directory "$name.sha256") 4096).Trim()
    if ($sum -cne "$hash  $name") { throw 'Candidate checksum sidecar mismatch' }
    $m
}
# Write each sidecar through a same-directory staging file. The manifest is
# published last; a mismatched pair after interruption cannot pass validation.
function Write-GearWinCandidateSidecar([string]$Path, [string]$Text) {
    $stage = $Path + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
    $owned = $false
    try {
        $bytes = ([Text.UTF8Encoding]::new($false, $true)).GetBytes($Text)
        $stream = [IO.File]::Open($stage, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        $owned = $true
        try {
            $stream.Write($bytes, 0, $bytes.Length)
            $stream.Flush($true)
        } finally { $stream.Dispose() }
        $existing = Get-Item -LiteralPath $Path -ErrorAction SilentlyContinue
        if ($existing) {
            if ($existing.PSIsContainer -or ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Unsafe candidate sidecar'
            }
            [IO.File]::Replace($stage, $Path, [NullString]::Value)
        } else {
            [IO.File]::Move($stage, $Path)
        }
        $owned = $false
    } finally {
        if ($owned) { Remove-Item -LiteralPath $stage -Force -ErrorAction SilentlyContinue }
    }
}
function New-GearWinReleaseManifest([string]$Directory, [string]$Version, [string]$Commit, [string]$RunId, [switch]$LocalCandidate) {
    $ErrorActionPreference = 'Stop'
    $name = Get-GearWinCandidateName $Version
    if ($Commit -cnotmatch '\A[0-9a-f]{40}\z') { throw 'Invalid candidate commit' }
    $channel = 'candidate'
    if ($LocalCandidate) {
        if ($RunId -cnotmatch '\Alocal-[0-9a-f]{32}\z') { throw 'Invalid local candidate ID' }
        $channel = 'local-candidate'
    } elseif ($RunId -cnotmatch '\A[1-9][0-9]{0,19}\z') { throw 'Invalid candidate run ID' }
    $identity = Get-GearWinInstallerIdentity (Join-Path $Directory $name)
    foreach ($sidecar in @("$name.sha256", 'GearWin-release-manifest.json')) {
        $existing = Get-Item -LiteralPath (Join-Path $Directory $sidecar) -ErrorAction SilentlyContinue
        if ($existing -and ($existing.PSIsContainer -or ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
            throw 'Unsafe candidate sidecar'
        }
    }
    $hash = $identity.sha256
    Write-GearWinCandidateSidecar (Join-Path $Directory "$name.sha256") "$hash  $name"
    $json = [ordered]@{
        schema = 1; product = 'GearWin'; channel = $channel; publishAuthorized = $false
        version = $Version; commit = $Commit; runId = $RunId; platform = 'win-x64'
        installer = [ordered]@{ name = $name; bytes = $identity.bytes; sha256 = $hash; checksum = "$name.sha256" }
    } | ConvertTo-Json -Depth 4
    Write-GearWinCandidateSidecar (Join-Path $Directory 'GearWin-release-manifest.json') $json
    Assert-GearWinReleaseManifest $Directory $Version $Commit $RunId -LocalCandidate:$LocalCandidate
}

# The same immutable alias contract is consumed by build and all existing
# downstream certification scenarios. No separate untyped provenance reader.
function Assert-GearWinCandidateAlias([string]$Directory, [string]$Version, [string]$Commit, [string]$RunId) {
    $ErrorActionPreference = 'Stop'
    $null = Get-GearWinCandidateName $Version
    if ($Commit -cnotmatch '\A[0-9a-f]{40}\z' -or $RunId -cnotmatch '\A[1-9][0-9]{0,19}\z') {
        throw 'Invalid alias provenance identity'
    }
    $raw = Get-GearWinManifestInput (Join-Path $Directory 'GearWin-Setup.provenance.json') 65536
    $expectedKeys = @('version','commit','file','sha256','bytes','runId')
    if ($raw.Contains('\') -or $raw.TrimStart()[0] -ne '{') { throw 'Noncanonical alias provenance' }
    $keys = [regex]::Matches($raw, '"([A-Za-z][A-Za-z0-9]*)"\s*:') | ForEach-Object { $_.Groups[1].Value }
    if (@($keys).Count -ne $expectedKeys.Count) { throw 'Alias provenance field count mismatch' }
    foreach ($key in $expectedKeys) {
        if (@($keys | Where-Object { $_ -ceq $key }).Count -ne 1) { throw 'Duplicate or missing alias provenance field' }
    }
    $p = $raw | ConvertFrom-Json
    if ($p -isnot [System.Management.Automation.PSCustomObject] -or @($p.PSObject.Properties.Name).Count -ne 6) {
        throw 'Invalid alias provenance object'
    }
    foreach ($key in @('version','commit','file','sha256','runId')) {
        if ($p.$key -isnot [string]) { throw 'Invalid alias provenance string field' }
    }
    if (($p.bytes -isnot [int] -and $p.bytes -isnot [long]) -or $p.bytes -le 0 -or
        $p.version -cne $Version -or $p.commit -cne $Commit -or $p.runId -cne $RunId -or
        $p.file -cne 'GearWin-Setup.exe' -or $p.sha256 -cnotmatch '\A[0-9a-f]{64}\z') {
        throw 'Alias provenance identity mismatch'
    }
    $identity = Get-GearWinInstallerIdentity (Join-Path $Directory 'GearWin-Setup.exe')
    $sum = (Get-GearWinManifestInput (Join-Path $Directory 'GearWin-Setup.exe.sha256') 4096).Trim()
    if ($identity.bytes -ne $p.bytes -or $identity.sha256 -cne $p.sha256 -or $sum -cne "$($identity.sha256)  GearWin-Setup.exe") {
        throw 'Alias installer identity mismatch'
    }
    $p
}
function New-GearWinCandidateAlias([string]$Directory, [string]$Version, [string]$Commit, [string]$RunId) {
    $ErrorActionPreference = 'Stop'
    # Build the alias only from the already verified distribution candidate.
    $m = Assert-GearWinReleaseManifest $Directory $Version $Commit $RunId
    $source = Join-Path $Directory $m.installer.name
    $aliasPath = Join-Path $Directory 'GearWin-Setup.exe'
    foreach ($name in @('GearWin-Setup.exe','GearWin-Setup.exe.sha256','GearWin-Setup.provenance.json')) {
        $existing = Get-Item -LiteralPath (Join-Path $Directory $name) -ErrorAction SilentlyContinue
        if ($existing -and ($existing.PSIsContainer -or ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
            throw 'Unsafe alias output'
        }
    }
    $stage = $aliasPath + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
    $owned = $false
    try {
        $src = [IO.File]::Open($source, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
        try {
            $dst = [IO.File]::Open($stage, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
            $owned = $true
            try {
                $src.CopyTo($dst)
                $dst.Flush($true)
            } finally { $dst.Dispose() }
        } finally { $src.Dispose() }
        $identity = Get-GearWinInstallerIdentity $stage
        if ($identity.bytes -ne $m.installer.bytes -or $identity.sha256 -cne $m.installer.sha256) {
            throw 'Alias staging does not match distribution'
        }
        if ([IO.File]::Exists($aliasPath)) {
            [IO.File]::Replace($stage, $aliasPath, [NullString]::Value)
        } else {
            [IO.File]::Move($stage, $aliasPath)
        }
        $owned = $false
    } finally {
        if ($owned) { Remove-Item -LiteralPath $stage -Force -ErrorAction SilentlyContinue }
    }
    Write-GearWinCandidateSidecar (Join-Path $Directory 'GearWin-Setup.exe.sha256') "$($m.installer.sha256)  GearWin-Setup.exe"
    $json = [ordered]@{
        version = $Version; commit = $Commit; file = 'GearWin-Setup.exe'; sha256 = $m.installer.sha256
        bytes = $m.installer.bytes; runId = $RunId
    } | ConvertTo-Json
    Write-GearWinCandidateSidecar (Join-Path $Directory 'GearWin-Setup.provenance.json') $json
    $p = Assert-GearWinCandidateAlias $Directory $Version $Commit $RunId
    if ($p.sha256 -cne $m.installer.sha256 -or $p.bytes -ne $m.installer.bytes) { throw 'Distribution differs from alias' }
    $p
}
