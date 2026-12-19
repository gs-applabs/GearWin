# End-to-end test of GearWin-Setup.exe on a CLEAN, DISPOSABLE Windows machine (a GitHub-hosted runner). It installs, upgrades, starts and uninstalls for
# real, so it REFUSES to run anywhere else (it would change the registry and Program Files of the machine it runs on).
#
#   -Scenario fresh        the new setup on a clean machine
#   -Scenario from-latest  the newest published release first (and started, so the upgrade runs while it is open), then the new setup
#
# Results: <Out>\report.md (also the job summary), the Inno logs, performance.log, a screenshot. Exit code 1 on any failed check.
param(
    [Parameter(Mandatory)][ValidateSet('fresh', 'from-latest', 'in-app')][string]$Scenario,
    [Parameter(Mandatory)][string]$NewSetup,
    [string]$Repository = 'gs-applabs/GearWin',
    [string]$Out = (Join-Path ([IO.Path]::GetTempPath()) 'gearwin-e2e'),
    [switch]$IAmADisposableMachine,
    [switch]$InAppOnly
)
$ErrorActionPreference = 'Stop'
if ($InAppOnly -and ($Scenario -ne 'in-app' -or $env:GITHUB_ACTIONS -ne 'true')) { throw 'InAppOnly is for isolated CI retries' }
if ($env:GITHUB_ACTIONS -ne 'true' -and -not $IAmADisposableMachine) {
    throw 'This script installs and uninstalls the program for real. Run it only on a GitHub-hosted runner or a disposable VM (-IAmADisposableMachine). Never on a PC that is in use.'
}
New-Item -ItemType Directory -Force $Out | Out-Null
$AppId = '{B7B4D3B0-7B2A-4B0C-9D5A-2F6C9A1E4D2A}_is1'
$UninstallKey = "SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\$AppId"
$MachineDir = Join-Path $env:ProgramFiles 'GearWin - Complete PC Care'
$DataDir = Join-Path $env:LOCALAPPDATA 'OptimizerWpf'
$Menu = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\GearWin - Complete PC Care'
$report = New-Object System.Collections.Generic.List[string]
$failures = 0
# Disposable-runner retention fixtures. No production settings migration changes.
$settingsPath = Join-Path $DataDir 'AppSettings.json'
$userDataFixture = Join-Path $DataDir 'ci-upgrade-user-data.json'
$fixtureHashExpected = $null
function Set-UpgradeDataFixture {
    New-Item -ItemType Directory -Force $DataDir | Out-Null
    $settings = if (Test-Path -LiteralPath $settingsPath) {
        Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
    } else { [pscustomobject]@{} }
    foreach ($entry in @(
        @{ Name = 'Language'; Value = 'de' },
        @{ Name = 'IsDarkMode'; Value = $false },
        @{ Name = 'HasSeenOnboarding'; Value = $true }
    )) {
        $settings | Add-Member -NotePropertyName $entry.Name -NotePropertyValue $entry.Value -Force
    }
    [IO.File]::WriteAllText($settingsPath, ($settings | ConvertTo-Json -Depth 30), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($userDataFixture, ('{"fixture":"' + [Guid]::NewGuid().ToString('N') + '"}'), [Text.UTF8Encoding]::new($false))
    $script:fixtureHashExpected = (Get-FileHash -LiteralPath $userDataFixture -Algorithm SHA256).Hash
}
function Check-UpgradeDataFixture([string]$Stage) {
    $settings = $null
    try { $settings = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json } catch { }
    Check ($null -ne $settings -and $settings.Language -ceq 'de' -and
        $settings.IsDarkMode -is [bool] -and !$settings.IsDarkMode -and $settings.HasSeenOnboarding -eq $true) "$Stage retained application language, light palette and onboarding preference"
    Check ((Test-Path -LiteralPath $userDataFixture) -and
        ((Get-FileHash -LiteralPath $userDataFixture -Algorithm SHA256).Hash -ceq $script:fixtureHashExpected)) "$Stage retained user-data fixture byte-for-byte"
}

function Check([bool]$ok, [string]$what) {
    $mark = if ($ok) { 'PASS' } else { 'FAIL' }
    if (-not $ok) { $script:failures++ }
    $script:report.Add("- **$mark** $what")
    Write-Host "$mark  $what"
}
function Run-Setup([string]$exe, [string[]]$arguments, [string]$logName) {
    $log = Join-Path $Out $logName
    # NOT Start-Process -Wait (it also waits for the uninstaller's helper processes) and never forever: 6.9.5 timeout per step
    $p = Start-Process -FilePath $exe -ArgumentList ($arguments + "/LOG=`"$log`"") -PassThru
    if (-not $p.WaitForExit(240000)) {
        $script:report.Add("- **FAIL** ${logName}: $exe did not finish within 4 minutes (killed); see the log in the artifact")
        $script:failures++
        Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -like 'unins*' -or $_.ProcessName -like '_unins*' } | Stop-Process -Force -ErrorAction SilentlyContinue
        try { $p.Kill() } catch { }
        return -1
    }
    return $p.ExitCode
}
# Verify the shipped payload against tracked source, not playback in silent CI.
function Check-IntroPayload {
    $source = Join-Path $PSScriptRoot '..\wpf\OptimizerWpf\Assets\intro'
    $installed = Join-Path $MachineDir 'Assets\intro'
    foreach ($name in 'intro.mp4', 'poster-clean.png') {
        $master = Join-Path $source $name
        $actual = Join-Path $installed $name
        $matches = (Test-Path -LiteralPath $master -PathType Leaf) -and
            (Test-Path -LiteralPath $actual -PathType Leaf) -and
            ((Get-FileHash -LiteralPath $master -Algorithm SHA256).Hash -eq
                (Get-FileHash -LiteralPath $actual -Algorithm SHA256).Hash)
        Check $matches "installed intro payload matches tracked source: $name"
    }
    Check (-not (Test-Path -LiteralPath (Join-Path $installed 'intro.webm'))) 'legacy WebM intro is absent'
}
function Check-ModHostPayload {
    $hostRoot = Join-Path $MachineDir 'ModHost'
    foreach ($name in @('GearWin.ModHost.exe','GearWin.ModHost.dll','GearWin.ModHost.runtimeconfig.json','GearWin.dll')) {
        Check (Test-Path -LiteralPath (Join-Path $hostRoot $name) -PathType Leaf) "installed ModHost payload: $name"
    }
    Check (-not (Test-Path -LiteralPath (Join-Path $hostRoot 'GearWin.exe'))) 'ModHost does not duplicate the main apphost'
}
function Reg-Key([string]$path) { Test-Path "HKLM:\$path" }
function Exe-Copies { @($MachineDir) | Where-Object { Test-Path $_ } | ForEach-Object { Get-ChildItem $_ -Filter 'GearWin.exe' -Recurse -ErrorAction SilentlyContinue } }
function Screenshot([string]$name) {
    try {
        Add-Type -AssemblyName System.Windows.Forms, System.Drawing
        $b = [Windows.Forms.SystemInformation]::VirtualScreen
        $bmp = New-Object Drawing.Bitmap $b.Width, $b.Height
        [Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
        $bmp.Save((Join-Path $Out $name)); $bmp.Dispose()
    } catch { Write-Host "screenshot not possible: $($_.Exception.Message)" }
}
function Stop-GearWin { Get-Process GearWin -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep -Seconds 2 }

$report.Add("# GearWin installer end-to-end: $Scenario on $([Environment]::OSVersion.VersionString), $([Environment]::ProcessorCount) logical processors")
$report.Add('')

# ---- 1. the old version ---------------------------------------------------------------------------------------------------------------
if ($Scenario -eq 'from-latest') {
    $tag = (& gh release view --repo $Repository --json tagName --jq .tagName)
    if ($LASTEXITCODE -ne 0 -or -not $tag) { throw 'Cannot identify published upgrade baseline' }
    $oldDir = Join-Path $Out 'old'
    New-Item -ItemType Directory -Force $oldDir | Out-Null
    $releaseJson = & gh api "repos/$Repository/releases/tags/$tag"
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read published upgrade baseline metadata' }
    $release = ($releaseJson -join "`n") | ConvertFrom-Json
    $assets = @($release.assets | Where-Object { $_.name -match '^GearWin-Setup-[0-9][0-9A-Za-z.-]*\.exe$' })
    if ($assets.Count -ne 1 -or $assets[0].digest -notmatch '^sha256:[0-9a-fA-F]{64}$') { throw 'Missing or ambiguous verified upgrade baseline' }
    $asset = $assets[0]
    if ($release.draft -ne $false -or $release.prerelease -ne $false -or
        $release.tag_name -cne $tag -or $tag -cnotmatch '^v?[0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?$' -or
        $asset.name -cne "GearWin-Setup-$($tag.TrimStart('v')).exe" -or
        $asset.size -le 0 -or $asset.size -gt 600MB) { throw 'Invalid stable upgrade baseline identity' }
    & gh release download $tag --repo $Repository --pattern $asset.name --dir $oldDir --clobber 2>&1 | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Published upgrade baseline download failed' }
    $oldSetup = Get-Item -LiteralPath (Join-Path $oldDir $asset.name)
    if ($oldSetup.Length -ne $asset.size) { throw 'Published upgrade baseline size mismatch' }
    if ((Get-FileHash -LiteralPath $oldSetup.FullName -Algorithm SHA256).Hash -ne $asset.digest.Substring(7)) { throw 'Published upgrade baseline hash mismatch' }
    $report.Add("- Upgrade baseline: $tag / $($asset.name) / $($asset.digest)")
    $code = Run-Setup $oldSetup.FullName @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') 'old-setup.log'
    Check ($code -eq 0) "the old setup ($tag) installed (exit code $code)"
    Check ((Exe-Copies).Count -ge 1) 'the old version is installed'
    Stop-GearWin
    Set-UpgradeDataFixture
    $old = Start-Process -FilePath (Join-Path $MachineDir 'GearWin.exe') -ArgumentList '--tray' -PassThru
    Start-Sleep -Seconds 10
    Check (-not $old.HasExited) 'the old program is running before the upgrade'
    Check-UpgradeDataFixture 'old version before upgrade'
}

# ---- 2. the new setup -----------------------------------------------------------------------------------------------------------------
$code = Run-Setup $NewSetup @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/CLOSEAPPLICATIONS', '/FORCECLOSEAPPLICATIONS') 'new-setup.log'
Check ($code -eq 0) "the new setup finished (exit code $code)"
Start-Sleep -Seconds 2
$exe = Join-Path $MachineDir 'GearWin.exe'
Check (Test-Path $exe) 'GearWin.exe is in Program Files'
Check (Test-Path (Join-Path $MachineDir 'Shell\ShellContextHelper.ps1')) 'protected shell action helper is included in Program Files'
Check (Test-Path (Join-Path $MachineDir 'Recovery\gearwin_clone.py')) 'offline cloning script is included in Program Files'
Check (Test-Path (Join-Path $MachineDir 'Recovery\partclone_adapter.py')) 'used-block partition imaging script is included in Program Files'
Check (Test-Path (Join-Path $MachineDir 'Recovery\disk_layout.py')) 'whole disk layout record script is included in Program Files'
Check (Test-Path (Join-Path $MachineDir 'Recovery\README.md')) 'offline cloning manual is included in Program Files'
$expected = (Get-Item -LiteralPath $NewSetup).VersionInfo.ProductVersion
if ($expected) { $expected = $expected.Split('+')[0].Trim() }
Check ([bool]$expected) 'the installer contains product version metadata'
if ($expected -and (Test-Path -LiteralPath $exe)) {
    $installed = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
    Check ($installed -and $installed.Split('+')[0].Trim() -ceq $expected) "the installed program is exactly version $expected"
    $displayVersion = (Get-ItemProperty -LiteralPath "HKLM:\$UninstallKey" -Name DisplayVersion -ErrorAction SilentlyContinue).DisplayVersion
    Check ($displayVersion -ceq $expected) "the registered uninstall display version is exactly $expected"
}
Check (Reg-Key $UninstallKey) 'the uninstall entry exists (HKLM)'
Check (@(Exe-Copies).Count -eq 1) "exactly one GearWin.exe is installed (found $(@(Exe-Copies).Count))"
Check ((Test-Path $Menu) -and @(Get-ChildItem $Menu -Filter '*.lnk' -ErrorAction SilentlyContinue).Count -ge 1) 'the all-users Start menu shortcut exists'
Check (Test-Path (Join-Path $MachineDir 'unins000.exe')) 'the uninstaller is there'
Check-IntroPayload
Check-ModHostPayload
if ($Scenario -eq 'from-latest') {
    $stray = @(Get-Process GearWin -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path -like "$MachineDir*" -and $_.StartTime -lt (Get-Date).AddSeconds(-2) })
    Write-Host "still running after the upgrade: $($stray.Count)"
    Check-UpgradeDataFixture 'installer upgrade'
}

if ($Scenario -eq 'fresh') {
    if ($failures -ne 0) { throw 'Refusing to damage failed fresh fixture' }
    Stop-GearWin
    Set-UpgradeDataFixture
    $beforeSettings=(Get-FileHash -LiteralPath $settingsPath -Algorithm SHA256).Hash
    $repairDll=Join-Path $MachineDir 'GearWin.dll'
    if (!(Test-Path -LiteralPath $repairDll)) { $repairDll=Join-Path $MachineDir 'ModHost/GearWin.ModHost.exe' }
    $beforeExe=(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    $beforeDll=(Get-FileHash -LiteralPath $repairDll -Algorithm SHA256).Hash
    [IO.File]::AppendAllText($exe,'disposable R41 repair corruption')
    Remove-Item -LiteralPath $repairDll -Force
    Check ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ne $beforeExe) 'repair corruption fixture applied'
    foreach ($phase in @('repair','repair-repeat')) {
        $code=Run-Setup $NewSetup @('/REPAIR','/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') "$phase.log"
        Check ($code -eq 0) "$phase exit code $code"
        Check ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -eq $beforeExe) "$phase restored exact executable"
        Check ((Get-FileHash -LiteralPath $repairDll -Algorithm SHA256).Hash -eq $beforeDll) "$phase restored missing owned component"
        Check ((Get-FileHash -LiteralPath $settingsPath -Algorithm SHA256).Hash -eq $beforeSettings) "$phase preserved exact settings bytes"
        Check-UpgradeDataFixture $phase
        Check (@(Exe-Copies).Count -eq 1 -and (Reg-Key $UninstallKey)) "$phase retained one installation"
        Check-IntroPayload
        Check-ModHostPayload
    }
}
if (-not $InAppOnly) {
# ---- 3. start it, once per tier ---------------------------------------------------------------------------------------------------------
Stop-GearWin
$log = Join-Path $DataDir 'performance.log'
Remove-Item $log -ErrorAction SilentlyContinue
$smoke = Start-Process -FilePath $exe -PassThru
Start-Sleep -Seconds 20
Check (-not $smoke.HasExited) 'the program starts and keeps running'
Screenshot 'running.png'
Stop-GearWin
$line = if (Test-Path $log) { (Select-String -Path $log -Pattern 'Performance tier:' | Select-Object -Last 1).Line } else { $null }
$hasTiers = [bool]$line
if ($hasTiers) { Check ($line -match 'Performance tier: (Low|Balanced) \(detected\)') "the runner is detected as a Low or Balanced PC (hosted runners have 4 vCPU / 16 GB): $line" }
else { $report.Add('- _NOT VERIFIED_ this build writes no performance.log (versions before 6.9.4 have no performance levels)') }
foreach ($tier in 'Low', 'Balanced', 'High') {
    $env:GEARWIN_FORCE_TIER = $tier
    $p = Start-Process -FilePath $exe -PassThru
    Start-Sleep -Seconds 12
    Check (-not $p.HasExited) "the program runs with the tier forced to $tier"
    Stop-GearWin
}
$env:GEARWIN_FORCE_TIER = ''
if ($hasTiers -and (Test-Path $log)) {
    foreach ($tier in 'Low', 'Balanced', 'High') { Check (@(Select-String -Path $log -Pattern "Performance tier: $tier \(forced\)").Count -ge 1) "performance.log shows the forced $tier tier" }
    Copy-Item $log (Join-Path $Out 'performance.log') -ErrorAction SilentlyContinue
}

} else { $report.Add('- Prior smoke and tier evidence retained; retry targets in-app only.') ; Stop-GearWin }

# ---- 3b. the REAL in-app update path: the running program starts the installer itself (child of GearWin.exe), the setup closes it, installs, relaunches ----------------------
if ($Scenario -eq 'in-app') {
    # Match the production SecureStorage trust boundary; do not weaken the
    # application checks to make a local CI fixture pass.
    $admin = [System.Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
    $system = [System.Security.Principal.SecurityIdentifier]::new('S-1-5-18')
    $users = [System.Security.Principal.SecurityIdentifier]::new('S-1-5-32-545')
    $trustedInstaller = 'S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464'
    $trusted = @($admin.Value, $system.Value, $trustedInstaller)
    $writeRights = [System.Security.AccessControl.FileSystemRights](
        'WriteData,AppendData,Delete,DeleteSubdirectoriesAndFiles,ChangePermissions,TakeOwnership,WriteAttributes,WriteExtendedAttributes')
    function Assert-ProtectedFixture([string]$path) {
        $item = Get-Item -LiteralPath $path -Force
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse fixture rejected: $path" }
        $acl = Get-Acl -LiteralPath $path
        if ($acl.GetOwner([System.Security.Principal.SecurityIdentifier]).Value -notin $trusted) {
            throw "Untrusted fixture owner: $path"
        }
        foreach ($rule in $acl.GetAccessRules($true,$true,[System.Security.Principal.SecurityIdentifier])) {
            if ($rule.AccessControlType -eq 'Allow' -and
                -not ($rule.PropagationFlags -band [System.Security.AccessControl.PropagationFlags]::InheritOnly) -and
                ($rule.FileSystemRights -band $writeRights) -and $rule.IdentityReference.Value -notin $trusted) {
                throw "Untrusted fixture writer: $path"
            }
        }
    }
    function New-ProtectedFixtureDirectory([string]$path) {
        if (-not (Test-Path -LiteralPath $path)) {
            $acl = [System.Security.AccessControl.DirectorySecurity]::new()
            $acl.SetOwner($admin)
            $acl.SetAccessRuleProtection($true,$false)
            $inherit = [System.Security.AccessControl.InheritanceFlags]'ContainerInherit,ObjectInherit'
            foreach ($sid in @($admin,$system,$users)) {
                $rights = if ($sid -eq $users) { 'ReadAndExecute' } else { 'FullControl' }
                $rule = [System.Security.AccessControl.FileSystemAccessRule]::new($sid,[System.Security.AccessControl.FileSystemRights]$rights,$inherit,'None','Allow')
                $acl.AddAccessRule($rule)
            }
            [void][System.IO.FileSystemAclExtensions]::CreateDirectory($acl,$path)
        }
        Assert-ProtectedFixture $path
    }
    $root = Join-Path $env:ProgramData 'GearWin'
    $updateDir = Join-Path $root 'Update'
    New-ProtectedFixtureDirectory $root
    New-ProtectedFixtureDirectory $updateDir
    $fixtureDir = Join-Path $updateDir ('ci-' + [Guid]::NewGuid().ToString('N'))
    New-ProtectedFixtureDirectory $fixtureDir
    $staged = Join-Path $fixtureDir 'GearWin-Setup-9.9.9.exe'
    Copy-Item -LiteralPath $NewSetup -Destination $staged
    $acl = Get-Acl -LiteralPath $staged
    $acl.SetOwner($admin)
    Set-Acl -LiteralPath $staged -AclObject $acl
    Assert-ProtectedFixture $staged
    Get-Acl -LiteralPath $staged | Select-Object Owner,Sddl | Format-List | Out-File (Join-Path $Out 'fixture-acl.txt')
    $upLog = Join-Path $updateDir 'last-update.log'
    Remove-Item $upLog -ErrorAction SilentlyContinue
    Set-UpgradeDataFixture
    $env:GEARWIN_FORCE_TIER = ''
    $fixtureHash = (Get-FileHash -LiteralPath $NewSetup -Algorithm SHA256).Hash
    if ((Get-FileHash -LiteralPath $staged -Algorithm SHA256).Hash -ne $fixtureHash) { throw 'Fixture copy hash mismatch' }
    $app = Start-Process -FilePath $exe -ArgumentList '--e2e-self-update', "`"$staged`"", $fixtureHash -PassThru
    $done = $false
    for ($i = 0; $i -lt 150; $i++) {
        Start-Sleep -Seconds 2
        if ((Test-Path $upLog) -and (Select-String -Path $upLog -Pattern 'Log closed' -Quiet)) { $done = $true; break }
        $app.Refresh()
        if ($app.HasExited -and -not (Test-Path $upLog)) {
            Write-Host "Fixture app exited before update log (exit $($app.ExitCode))"
            "Fixture app exit: $($app.ExitCode)" | Set-Content (Join-Path $Out 'fixture-exit.txt')
            break
        }
    }
    Check $done 'the in-app update started the installer and it finished (last-update.log is complete)'
    if (Test-Path $upLog) { Copy-Item $upLog (Join-Path $Out 'last-update.log') -ErrorAction SilentlyContinue }
    if ($done) {
        Check ((Select-String -Path $upLog -Pattern 'Installation process succeeded' -Quiet)) 'the installer log says: Installation process succeeded'
        Check (-not (Select-String -Path $upLog -Pattern 'Got EAbort|Setup aborted|Cancelling' -Quiet)) 'the installer was not aborted (no EAbort / cancel in the log)'
    }
    Start-Sleep -Seconds 12
    $again = @(Get-Process GearWin -ErrorAction SilentlyContinue | Where-Object { $_.Id -ne $app.Id })
    Check ($again.Count -ge 1) 'the program was started again by the installer (/RELAUNCH=1)'
    Check ((Test-Path $exe)) 'GearWin.exe is still in Program Files after the in-app update'
    Check-IntroPayload
    Check-ModHostPayload
    if (Test-Path -LiteralPath $exe) {
        $after = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
        Check ($after -and $after.Split('+')[0].Trim() -ceq $expected) 'in-app update retained the exact candidate version'
    }
    Stop-GearWin
}

if ($Scenario -eq 'in-app') { Check-UpgradeDataFixture 'in-app reinstall and relaunch' }
if ($Scenario -eq 'from-latest') { Check-UpgradeDataFixture 'upgrade and application restart' }

# ---- 4. uninstall ---------------------------------------------------------------------------------------------------------------------
$uninstaller = Join-Path $MachineDir 'unins000.exe'
$code = Run-Setup $uninstaller @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') 'uninstall.log'
Check ($code -eq 0) "the uninstaller completed successfully (exit $code)"
for ($i = 0; $i -lt 90 -and (Test-Path (Join-Path $MachineDir 'GearWin.exe')); $i++) { Start-Sleep -Seconds 1 }
for ($i = 0; $i -lt 60 -and (Test-Path $MachineDir); $i++) { Start-Sleep -Seconds 1 }   # the uninstaller's helper process removes the folder a moment after the first process exits
Check (-not (Test-Path (Join-Path $MachineDir 'GearWin.exe'))) 'the program file is gone after the uninstall'
Check (-not (Test-Path -LiteralPath (Join-Path $MachineDir 'ModHost\GearWin.ModHost.exe'))) 'ModHost executable is gone after uninstall'
Check (-not (Test-Path $MachineDir) -or @(Get-ChildItem $MachineDir -Recurse -File -ErrorAction SilentlyContinue).Count -eq 0) 'no files are left in the Program Files folder'
Check (-not (Reg-Key $UninstallKey)) 'the uninstall entry is gone (HKLM)'
Check (-not (Test-Path $Menu)) 'the Start menu folder is gone'
Check (@(Exe-Copies).Count -eq 0) 'no GearWin.exe is left in the program folder'
if ($Scenario -eq 'fresh') {
    $code=Run-Setup $NewSetup @('/REPAIR','/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') 'repair-absent.log'
    Check ($code -gt 0 -and -not (Reg-Key $UninstallKey) -and @(Exe-Copies).Count -eq 0) 'repair without installed identity refused'
}

$report.Add('')
$report.Add('- _NOT VERIFIED_ the UAC prompt (the runner is an administrator without prompts), SmartScreen, a real graphics card, several monitors and per-monitor DPI cannot be tested on a runner.')
$report.Add('')
$report.Add("**Result: $(if ($failures -eq 0) { 'all checks passed' } else { "$failures check(s) FAILED" })**")
$report | Set-Content (Join-Path $Out 'report.md')
if ($env:GITHUB_STEP_SUMMARY) { $report | Add-Content $env:GITHUB_STEP_SUMMARY }
if ($failures -gt 0) { exit 1 }
exit 0
