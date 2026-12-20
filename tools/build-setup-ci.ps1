#Requires -Version 7.0
# Builds GearWin-Setup-<version>.exe on a CI runner: self-contained publish + Inno Setup (see ci-install-inno.ps1). Output: installer\Output\.
param([switch]$LocalCandidate, [switch]$SkipTests)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    . "$PSScriptRoot/installer-release-manifest.ps1"
    $commit = git rev-parse HEAD
    if ($LASTEXITCODE -ne 0 -or $commit -cnotmatch '\A[0-9a-f]{40}\z') { throw 'Cannot identify installer source commit' }
    if ($LocalCandidate) {
        # Never kill a running instance: it may be completing a protected mutation.
        if (Get-Process GearWin -ErrorAction SilentlyContinue) { throw 'Close GearWin safely (tray > Exit) before a local build.' }
        $dirty = @(git status --porcelain --untracked-files=normal)
        if ($LASTEXITCODE -ne 0 -or $dirty.Count -ne 0) { throw 'Local candidate requires a clean committed source tree.' }
        $run = 'local-' + [Guid]::NewGuid().ToString('N')
    } else {
        $run = [string]$env:GITHUB_RUN_ID
        if ($run -cnotmatch '\A[1-9][0-9]{0,19}\z') { throw 'Missing CI run identity' }
        if ($env:GITHUB_SHA -and $env:GITHUB_SHA -cne $commit) { throw 'Installer source does not match workflow commit' }
        if ($SkipTests) { throw 'SkipTests is only a local build option' }
    }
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
    if ($LocalCandidate -and !$SkipTests) {
        dotnet test wpf/OptimizerWpf.Tests -c Release
        if ($LASTEXITCODE -ne 0) { throw 'Local tests failed; installer not built' }
    }
    # No stale migration or recovery payload can leak from an earlier build.
    $publish = Join-Path $root 'wpf/OptimizerWpf/publish/win-x64'
    if (Test-Path -LiteralPath $publish) {
        $item = Get-Item -LiteralPath $publish
        if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unsafe publish directory' }
        # Refuse linked descendants rather than recursively deleting them.
        $pending = [Collections.Generic.Stack[string]]::new()
        $pending.Push($item.FullName)
        while ($pending.Count -gt 0) {
            foreach ($child in (Get-ChildItem -LiteralPath ($pending.Pop()) -Force -ErrorAction Stop)) {
                if ($child.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unsafe linked publish payload' }
                if ($child.PSIsContainer) { $pending.Push($child.FullName) }
            }
        }
        Remove-Item -LiteralPath $publish -Recurse -Force
    }
    dotnet publish wpf/OptimizerWpf/OptimizerWpf.csproj -c Release -r win-x64 --self-contained true -o wpf/OptimizerWpf/publish/win-x64
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
    dotnet publish migration/GearWin.Migration.Cli -c Release -r win-x64 --self-contained true -o wpf/OptimizerWpf/publish/win-x64/migration
    if ($LASTEXITCODE -ne 0) { throw 'Migration CLI publish failed' }
    # Separate self-contained, asInvoker companion; no auto-run or elevation.
    $modHostRoot = Join-Path $publish 'ModHost'
    dotnet publish wpf/GearWin.ModHost/GearWin.ModHost.csproj -c Release -r win-x64 --self-contained true -o $modHostRoot
    if ($LASTEXITCODE -ne 0) { throw 'ModHost publish failed' }
    foreach ($name in @('GearWin.ModHost.exe','GearWin.ModHost.dll','GearWin.ModHost.runtimeconfig.json','GearWin.dll')) {
        $item = Get-Item -LiteralPath (Join-Path $modHostRoot $name) -ErrorAction Stop
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Unsafe ModHost payload: $name"
        }
    }
    # Fail before packaging if the separately published companion embeds the
    # actual checkout path or ships its own debug symbol file. The broader
    # release security scan still checks the entire portable distribution.
    $companionAssembly = Join-Path $modHostRoot 'GearWin.ModHost.dll'
    $companionBytes = [IO.File]::ReadAllBytes($companionAssembly)
    foreach ($text in @([Text.Encoding]::Latin1.GetString($companionBytes), [Text.Encoding]::Unicode.GetString($companionBytes))) {
        foreach ($checkoutPath in @($root, $root.Replace('\', '/'))) {
            if ($text.IndexOf($checkoutPath, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                throw 'ModHost assembly contains a local build path'
            }
        }
    }
    if (Test-Path -LiteralPath (Join-Path $modHostRoot 'GearWin.ModHost.pdb')) { throw 'ModHost release contains debug symbols' }
    # ProjectReference can copy the parent apphost; only the referenced DLL
    # belongs here. Retain the main install's single GearWin.exe.
    $extraMain = Join-Path $modHostRoot 'GearWin.exe'
    if (Test-Path -LiteralPath $extraMain) {
        $item = Get-Item -LiteralPath $extraMain
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unsafe duplicate apphost' }
        Remove-Item -LiteralPath $extraMain -Force
    }
    $usage = Start-Process -FilePath (Join-Path $modHostRoot 'GearWin.ModHost.exe') -ArgumentList '--help' -NoNewWindow -Wait -PassThru
    if ($usage.ExitCode -ne 2) { throw 'ModHost usage smoke failed' }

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
    if ($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?(?:-[0-9A-Za-z.-]+)?$') { throw 'Invalid application version' }
    $name = Get-GearWinCandidateName $version
    $output = Join-Path $root 'installer/Output'
    if ($LocalCandidate) { $output = Join-Path $output $run }
    if (!(Test-Path -LiteralPath $output)) { New-Item -ItemType Directory -Path $output | Out-Null }
    $setupPath = Join-Path $output $name
    if (Test-Path -LiteralPath $setupPath) { Remove-Item -LiteralPath $setupPath -Force }
    Push-Location installer
    try { & $iscc "/O$output" OptimizerWpf.iss; if ($LASTEXITCODE -ne 0) { throw 'ISCC failed' } } finally { Pop-Location }
    $setup = Get-Item -LiteralPath $setupPath
    $afterCommit = git rev-parse HEAD
    if ($LASTEXITCODE -ne 0 -or $afterCommit -cne $commit) { throw 'Source commit changed during build' }
    if ($LocalCandidate) {
        $dirty = @(git status --porcelain --untracked-files=normal)
        if ($LASTEXITCODE -ne 0 -or $dirty.Count -ne 0) { throw 'Source tree changed during local build' }
        $null = New-GearWinReleaseManifest $output $version $commit $run -LocalCandidate
        Write-Host "Local candidate only (not CI evidence): $($setup.FullName)"
    } else {
        $manifest = New-GearWinReleaseManifest $output $version $commit $run
        $alias = New-GearWinCandidateAlias $output $version $commit $run
        if ($manifest.installer.sha256 -cne $alias.sha256 -or $manifest.installer.bytes -ne $alias.bytes) { throw 'Distribution manifest does not match CI installer alias' }
    }
    "Built $($setup.Name)"
} finally { Pop-Location }
