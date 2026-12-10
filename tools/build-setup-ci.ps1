# Builds GearWin-Setup-<version>.exe on a CI runner: self-contained publish + Inno Setup (see ci-install-inno.ps1). Output: installer\Output\.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    # Release builds require the pinned application icon assets; never fetch them in the running app.
    & "$PSScriptRoot/prepare-recommended-icons.ps1"
    # The ordinary offline regression pass may precede asset preparation.
    # Rebuild the test project against the prepared embedded resources, and
    # require every icon to decode before publishing the installer.
    $previousIconRequirement = $env:GEARWIN_REQUIRE_RECOMMENDED_ICONS
    try {
        $env:GEARWIN_REQUIRE_RECOMMENDED_ICONS = '1'
        dotnet test wpf/OptimizerWpf.Tests -c Release --filter 'FullyQualifiedName=OptimizerWpf.Tests.RecommendedIconTests.RequiredBuildContainsAllDecodableProductIcons' --logger 'console;verbosity=normal' --blame-hang-timeout 4m --blame-hang-dump-type none
        if ($LASTEXITCODE -ne 0) { throw 'Required embedded recommendation icons failed validation' }
    } finally {
        $env:GEARWIN_REQUIRE_RECOMMENDED_ICONS = $previousIconRequirement
    }
    dotnet publish wpf/OptimizerWpf/OptimizerWpf.csproj -c Release -r win-x64 --self-contained true -o wpf/OptimizerWpf/publish/win-x64
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
    dotnet publish migration/GearWin.Migration.Cli -c Release -r win-x64 --self-contained true -o wpf/OptimizerWpf/publish/win-x64/migration
    if ($LASTEXITCODE -ne 0) { throw 'Migration CLI publish failed' }
    $shellHelper = Join-Path $root 'wpf/OptimizerWpf/publish/win-x64/Shell/ShellContextHelper.ps1'
    if (!(Test-Path -LiteralPath $shellHelper)) { throw 'Shell context helper missing from publish output' }
    $shellTokens = $null
    $shellErrors = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($shellHelper, [ref]$shellTokens, [ref]$shellErrors)
    if ($shellErrors.Count -gt 0) { throw ('Shell helper syntax invalid: ' + ($shellErrors -join '; ')) }
    $recoveryRoot = Join-Path $root 'wpf/OptimizerWpf/publish/win-x64/Recovery'
    foreach ($name in @('gearwin_clone.py', 'partclone_adapter.py', 'disk_layout.py', 'README.md')) {
        if (-not (Test-Path (Join-Path $recoveryRoot $name))) {
            throw "Recovery kit missing from publish output: $name"
        }
    }
    $migration = Join-Path $root 'wpf/OptimizerWpf/publish/win-x64/migration/GearWin.Migration.Cli.exe'
    foreach ($command in @('inspect', 'inventory')) {
        $result = & $migration $command
        if ($LASTEXITCODE -ne 0) { throw "Migration CLI $command failed" }
        $null = ($result -join "`n") | ConvertFrom-Json -ErrorAction Stop
    }
    Copy-Item migration/example-manifest.json (Split-Path $migration)
    $result = & $migration plan migration/example-manifest.json
    if ($LASTEXITCODE -ne 0) { throw 'Migration CLI plan failed' }
    $null = ($result -join "`n") | ConvertFrom-Json -ErrorAction Stop
    $iscc = @("$env:LOCALAPPDATA\Programs", $env:ProgramFiles, ${env:ProgramFiles(x86)}) | Where-Object { $_ -and (Test-Path $_) } |
        ForEach-Object { Get-ChildItem $_ -Directory -Filter 'Inno Setup*' -ErrorAction SilentlyContinue } | Sort-Object Name -Descending |
        ForEach-Object { Join-Path $_.FullName 'ISCC.exe' } | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw 'ISCC.exe not found' }
    # Select the exact declared version, never a stale executable by timestamp.
    [xml]$project = Get-Content -LiteralPath 'wpf/OptimizerWpf/OptimizerWpf.csproj' -Raw
    $versions = @($project.SelectNodes('/Project/PropertyGroup/Version'))
    if ($versions.Count -ne 1) { throw 'Expected exactly one application version' }
    $version = $versions[0].InnerText
    if ($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?(?:-[0-9A-Za-z.-]+)?    try { & $iscc OptimizerWpf.iss; if ($LASTEXITCODE -ne 0) { throw 'ISCC failed' } } finally { Pop-Location }
    $setup = Get-Item -LiteralPath $setupPath
    $aliasPath = Join-Path $root 'installer/Output/GearWin-Setup.exe'
    Copy-Item -LiteralPath $setup.FullName -Destination $aliasPath -Force
    $hash = (Get-FileHash -LiteralPath $setup.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    if ((Get-FileHash -LiteralPath $aliasPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $hash) { throw 'Installer copy hash mismatch' }
    "$hash  GearWin-Setup.exe" | Set-Content installer/Output/GearWin-Setup.exe.sha256
    $commit = git rev-parse HEAD
    if ($LASTEXITCODE -ne 0 -or $commit -notmatch '^[0-9a-f]{40}
} finally { Pop-Location }
) { throw 'Invalid application version' }
    $setupPath = Join-Path $root "installer/Output/GearWin-Setup-$version.exe"
    if (Test-Path -LiteralPath $setupPath) { Remove-Item -LiteralPath $setupPath -Force }
    Push-Location installer
    try { & $iscc OptimizerWpf.iss; if ($LASTEXITCODE -ne 0) { throw 'ISCC failed' } } finally { Pop-Location }
    $setup = Get-ChildItem installer/Output -Filter 'GearWin-Setup-*.exe' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    Copy-Item $setup.FullName (Join-Path $root 'installer/Output/GearWin-Setup.exe') -Force
    (Get-FileHash $setup.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  GearWin-Setup.exe' | Set-Content installer/Output/GearWin-Setup.exe.sha256
    "Built $($setup.Name)"
} finally { Pop-Location }
) { throw 'Cannot identify installer source commit' }
    if ($env:GITHUB_SHA -and $env:GITHUB_SHA -ne $commit) { throw 'Installer source does not match workflow commit' }
    [ordered]@{ version = $version; commit = $commit; file = 'GearWin-Setup.exe'; sha256 = $hash; bytes = $setup.Length; runId = $env:GITHUB_RUN_ID } |
        ConvertTo-Json | Set-Content installer/Output/GearWin-Setup.provenance.json
    "Built $($setup.Name)"
} finally { Pop-Location }
) { throw 'Invalid application version' }
    $setupPath = Join-Path $root "installer/Output/GearWin-Setup-$version.exe"
    if (Test-Path -LiteralPath $setupPath) { Remove-Item -LiteralPath $setupPath -Force }
    Push-Location installer
    try { & $iscc OptimizerWpf.iss; if ($LASTEXITCODE -ne 0) { throw 'ISCC failed' } } finally { Pop-Location }
    $setup = Get-ChildItem installer/Output -Filter 'GearWin-Setup-*.exe' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    Copy-Item $setup.FullName (Join-Path $root 'installer/Output/GearWin-Setup.exe') -Force
    (Get-FileHash $setup.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  GearWin-Setup.exe' | Set-Content installer/Output/GearWin-Setup.exe.sha256
    "Built $($setup.Name)"
} finally { Pop-Location }
