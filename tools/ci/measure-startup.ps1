# Starts the installed GearWin ten times and records the time until its first visible window and the private memory
# 20 seconds later. Run once per installed version on the same disposable runner.
param([Parameter(Mandatory)][string]$Label, [Parameter(Mandatory)][string]$Out, [int]$Runs = 10)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Disposable runner required' }
New-Item -ItemType Directory -Force $Out | Out-Null
$exe = Join-Path $env:ProgramFiles 'GearWin - Complete PC Care\GearWin.exe'
$rows = foreach ($run in 0..$Runs) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process $exe -PassThru
    while ($clock.Elapsed.TotalSeconds -lt 60) { $p.Refresh(); if ($p.HasExited -or $p.MainWindowHandle -ne 0) { break }; Start-Sleep -Milliseconds 50 }
    if ($p.HasExited -or $p.MainWindowHandle -eq 0) { throw "$Label run $run : no window" }
    $window = [int]$clock.ElapsedMilliseconds
    Start-Sleep -Seconds 20
    $p.Refresh()
    $private = [math]::Round($p.PrivateMemorySize64 / 1MB, 1)
    Get-Process GearWin -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 5
    # Run 0 is the first start after installation and is reported separately.
    [pscustomobject]@{ run = $run; windowMs = $window; privateMiB = $private }
}
$rows | Export-Csv (Join-Path $Out "startup-$Label.csv") -NoTypeInformation
$warm = @($rows | Where-Object run -gt 0)
$times = @($warm.windowMs | Sort-Object); $memory = @($warm.privateMiB | Sort-Object)
"$Label : first=$($rows[0].windowMs) ms, median=$($times[[int]($times.Count / 2)]) ms, worst=$($times[-1]) ms, private median=$($memory[[int]($memory.Count / 2)]) MiB" |
    Tee-Object -FilePath (Join-Path $Out "startup-$Label.txt")
