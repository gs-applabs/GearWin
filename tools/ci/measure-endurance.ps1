# Measures one launch mode of an installed GearWin for the given number of minutes (after 60 s warmup), sampling
# every 15 seconds, and writes samples.csv and summary.json. Disposable GitHub runner only.
param([Parameter(Mandatory)][ValidateSet('normal', 'tray')][string]$Mode, [Parameter(Mandatory)][int]$Minutes, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Disposable runner required' }
New-Item -ItemType Directory -Force $Out | Out-Null
$exe = Join-Path $env:ProgramFiles 'GearWin - Complete PC Care\GearWin.exe'
$p = if ($Mode -eq 'tray') { Start-Process $exe -ArgumentList '--tray' -PassThru } else { Start-Process $exe -PassThru }
$rows = [System.Collections.Generic.List[object]]::new()
try {
    Start-Sleep -Seconds 60
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $last = $Minutes * 4
    for ($i = 0; $i -le $last; $i++) {
        $proc = Get-CimInstance Win32_Process -Filter "ProcessId=$($p.Id)"
        if (-not $proc) { throw "GearWin exited in $Mode mode after $([int]$clock.Elapsed.TotalMinutes) minutes" }
        $rows.Add([pscustomobject]@{
            elapsedSeconds = [math]::Round($clock.Elapsed.TotalSeconds, 1)
            cpu100ns = [double]$proc.KernelModeTime + [double]$proc.UserModeTime
            workingSetMiB = [math]::Round($proc.WorkingSetSize / 1MB, 2); privateMiB = [math]::Round($proc.PrivatePageCount / 1MB, 2)
            handles = $proc.HandleCount; threads = $proc.ThreadCount
            readBytes = $proc.ReadTransferCount; writeBytes = $proc.WriteTransferCount
        })
        if ($i -lt $last) {
            $wait = ($i + 1) * 15 - $clock.Elapsed.TotalSeconds
            if ($wait -gt 0) { Start-Sleep -Milliseconds ([int]($wait * 1000)) }
        }
    }
}
finally {
    $rows | Export-Csv (Join-Path $Out 'samples.csv') -NoTypeInformation
    Get-Process GearWin -ErrorAction SilentlyContinue | Stop-Process -Force
}
function Median($values) { $s = @($values | Sort-Object); $s[[int][math]::Floor($s.Count / 2)] }
$first = $rows[0]; $end = $rows[$rows.Count - 1]
$seconds = $end.elapsedSeconds - $first.elapsedSeconds
$window = [math]::Min(40, [int]($rows.Count / 4))
$head = $rows | Select-Object -First $window; $tail = $rows | Select-Object -Last $window
$middle = $rows | Select-Object -Skip ([int]($rows.Count / 2)) -First $window
$summary = [ordered]@{
    mode = $Mode; minutes = [math]::Round($seconds / 60, 1); samples = $rows.Count
    cpuMachinePercent = [math]::Round(100 * ($end.cpu100ns - $first.cpu100ns) / 1e7 / $seconds / [Environment]::ProcessorCount, 3)
    privateMedianStartMiB = Median $head.privateMiB; privateMedianMiddleMiB = Median $middle.privateMiB; privateMedianEndMiB = Median $tail.privateMiB
    privateMaxMiB = ($rows.privateMiB | Measure-Object -Maximum).Maximum; workingSetMaxMiB = ($rows.workingSetMiB | Measure-Object -Maximum).Maximum
    handlesMedianStart = Median $head.handles; handlesMedianEnd = Median $tail.handles; handlesMax = ($rows.handles | Measure-Object -Maximum).Maximum
    threadsMedianStart = Median $head.threads; threadsMedianEnd = Median $tail.threads
    readBytes = $end.readBytes - $first.readBytes; writeBytes = $end.writeBytes - $first.writeBytes
    note = 'Root process only; transfer bytes include non-disk I/O and are not physical SSD wear.'
}
$summary | ConvertTo-Json | Tee-Object -FilePath (Join-Path $Out 'summary.json')
if ($rows.Count -ne $Minutes * 4 + 1) { throw 'Endurance sample incomplete' }
# Growth limits for a run of this length: the second half must not keep climbing.
if ($summary.privateMedianEndMiB - $summary.privateMedianMiddleMiB -gt 20) { throw 'Private memory still grows in the second half of the run' }
if ($summary.handlesMedianEnd - $summary.handlesMedianStart -gt 150) { throw 'Handle count grew' }
