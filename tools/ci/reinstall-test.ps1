# Install, change the saved language, uninstall silently, install again: the user's settings must survive and the
# program must start both times. Also repairs over an existing installation. Disposable GitHub runner only.
param([Parameter(Mandatory)][string]$Setup, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Disposable runner required' }
New-Item -ItemType Directory -Force $Out | Out-Null
$dir = Join-Path $env:ProgramFiles 'GearWin - Complete PC Care'
$exe = Join-Path $dir 'GearWin.exe'
$settings = Join-Path $env:LOCALAPPDATA 'OptimizerWpf\AppSettings.json'
$report = [System.Collections.Generic.List[string]]::new()
$failures = 0
function Check([bool]$ok, [string]$what) {
    $line = "$(if ($ok) { 'PASS' } else { $script:failures++; 'FAIL' })  $what"
    $script:report.Add($line); Write-Host $line
}
function Run([string]$file, [string]$log) {
    $p = Start-Process $file -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$Out\$log`"" -PassThru
    if (-not $p.WaitForExit(240000)) { $p.Kill(); return -1 }
    return $p.ExitCode
}
function Start-And-Stop([string]$label) {
    $p = Start-Process $exe -PassThru
    Start-Sleep -Seconds 25
    Check (-not $p.HasExited) "$label : the program starts and keeps running"
    Get-Process GearWin -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 3
}
function Saved-Language { if (Test-Path $settings) { (Get-Content $settings -Raw | ConvertFrom-Json).Language } }

Check ((Run $Setup 'install.log') -eq 0) 'fresh silent install'
Start-And-Stop 'fresh'
# The program writes the file only when a setting changes, so create the smallest valid one when it is not there yet.
if (Test-Path $settings) { $json = Get-Content $settings -Raw | ConvertFrom-Json; $json.Language = 'de' }
else { New-Item -ItemType Directory -Force (Split-Path $settings) | Out-Null; $json = @{ Language = 'de' } }
$json | ConvertTo-Json -Depth 20 | Set-Content $settings -Encoding utf8
Start-And-Stop 'with the changed setting'
Check ((Saved-Language) -eq 'de') 'the program reads and keeps the changed setting'
Check ((Run $Setup 'repair.log') -eq 0) 'second run of the setup over the installation (repair)'
Check ((Saved-Language) -eq 'de') 'repair keeps the saved language'
Check ((Run (Join-Path $dir 'unins000.exe') 'uninstall.log') -eq 0) 'silent uninstall'
for ($i = 0; $i -lt 90 -and (Test-Path $exe); $i++) { Start-Sleep -Seconds 1 }
Check (-not (Test-Path $exe)) 'the program file is gone'
Check ((Saved-Language) -eq 'de') 'uninstall keeps the user settings'
Start-Sleep -Seconds 5
Check ((Run $Setup 'reinstall.log') -eq 0) 'reinstall'
Start-And-Stop 'reinstall'
Check ((Saved-Language) -eq 'de') 'reinstall and start keep the saved language'
Check ((Run (Join-Path $dir 'unins000.exe') 'uninstall2.log') -eq 0) 'final uninstall'
$report | Set-Content (Join-Path $Out 'reinstall-report.txt')
if ($failures) { exit 1 }
