$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Disposable CI test host only' }
. (Join-Path $PSScriptRoot 'home-heap-stat-parser.ps1')
Test-HomeHeapStatisticsParser
$out = Join-Path $env:RUNNER_TEMP 'gearwin-root-evidence'
$work = Join-Path $env:RUNNER_TEMP 'gearwin-root-private'
New-Item -ItemType Directory -Force $out,$work | Out-Null
$env:GEARWIN_NAV_PERF = Join-Path $out 'navigation-root-probe.json'
$env:GEARWIN_GC_ROOT_PROBE = $work
$toolPath = Join-Path $work 'tools'
$dump = Join-Path $work 'heap.dmp'
$proc = $null
try {
    dotnet tool install dotnet-dump --tool-path $toolPath
    if ($LASTEXITCODE -ne 0) { throw 'dotnet-dump installation failed' }
    $tool = Join-Path $toolPath 'dotnet-dump.exe'
    & $tool --version | Set-Content (Join-Path $out 'tool-version.txt')
    $proc = Start-Process dotnet -ArgumentList @('test','wpf/OptimizerWpf.Tests','-c','Release','--filter','FullyQualifiedName~NavigationPerformanceTests.MeasureNavigationAndResources','--logger','console;verbosity=normal') -PassThru -RedirectStandardOutput (Join-Path $work 'test-out.txt') -RedirectStandardError (Join-Path $work 'test-err.txt')
    $ready = Join-Path $work 'ready.txt'
    $deadline = (Get-Date).AddMinutes(8)
    while (!(Test-Path $ready) -and !$proc.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
    if (!(Test-Path $ready)) {
        # Publish only bounded compiler-error codes, not the private host output.
        $codes = @(Get-Content (Join-Path $work 'test-out.txt'),(Join-Path $work 'test-err.txt') -ErrorAction SilentlyContinue |
            Select-String -Pattern '\berror\s+(?:CS|MC|MSB|NU)\d+\b' -AllMatches |
            ForEach-Object { $_.Matches.Value } | Sort-Object -Unique | Select-Object -First 20)
        "No exact diagnostic host handshake; compiler codes: $($codes -join ', ')" | Set-Content (Join-Path $out 'handshake-failure.txt')
        throw 'No exact diagnostic host handshake'
    }
    $targetId = [int](Get-Content $ready -Raw)
    $target = Get-Process -Id $targetId
    if ($target.ProcessName -notmatch 'testhost|dotnet') { throw 'Unexpected diagnostic host' }
    & $tool collect --process-id $targetId --type Heap --output $dump
    if ($LASTEXITCODE -ne 0 -or !(Test-Path $dump)) { throw 'Heap collection failed' }
    New-Item -ItemType File -Force (Join-Path $work 'release.txt') | Out-Null
    $stat = & $tool analyze $dump -c 'dumpheap -type OptimizerWpf.Views.HomeView -stat' -c exit
    if ($LASTEXITCODE -ne 0) { throw 'Heap statistics failed' }
    $stat | Set-Content (Join-Path $out 'home-heap-stat.txt')
    $parsed = Read-HomeHeapStatistics $stat
    if ($parsed.ExactCount -gt 0) {
        $addresses = @(foreach ($row in $parsed.Exact) {
            $objects = & $tool analyze $dump -c "dumpheap -mt $($row.MT) -short" -c exit
            if ($LASTEXITCODE -ne 0) { throw 'Object enumeration failed' }
            $objects | ForEach-Object { "$_".Trim() } | Where-Object { $_ -match '^[0-9a-fA-F]{8,16}$' }
        })
        $addresses = @($addresses | Sort-Object -Unique)
        if ($addresses.Count -ne $parsed.ExactCount) { throw 'Exact HomeView address count mismatch' }
        $failures = @()
        & $tool analyze $dump -c 'help gcroot' -c exit | Set-Content (Join-Path $out 'gcroot-help.txt')
        foreach ($address in $addresses | Select-Object -First 16) {
            # The managed gcroot command in 10.0.750501 rejected the legacy -all
            # form. Try the documented plain address first, then explicit SOS.
            $lines = @(& $tool analyze $dump -c "gcroot $address" -c exit 2>&1)
            $code = $LASTEXITCODE
            $lines | Set-Content (Join-Path $out "gcroot-$address.txt")
            if ($code -ne 0 -or ($lines -join ' ') -match 'Unrecognized command|Unrecognized argument|Invalid argument') {
                $lines = @(& $tool analyze $dump -c "sos gcroot $address" -c exit 2>&1)
                $code = $LASTEXITCODE
                $lines | Set-Content (Join-Path $out "gcroot-$address-fallback.txt")
            }
            if ($code -ne 0 -or ($lines -join ' ') -match 'Unrecognized command|Unrecognized argument|Invalid argument' -or
                ($lines -join ' ') -notmatch 'root|Root') { $failures += $address }
        }
        "HomeView objects: $($addresses.Count); roots sampled: $([Math]::Min(16,$addresses.Count)); failures: $($failures.Count)" | Set-Content (Join-Path $out 'summary.txt')
        if ($failures.Count -gt 0) { throw "gcroot failed for: $($failures -join ', ')" }
    } else {
        "Exact HomeView objects: 0; filtered helper/other objects: $($parsed.FilteredCount)" | Set-Content (Join-Path $out 'summary.txt')
    }
    if (!$proc.WaitForExit(60000) -or $proc.ExitCode -ne 0) { throw 'Diagnostic navigation test did not complete successfully' }
} finally {
    New-Item -ItemType File -Force (Join-Path $work 'release.txt') | Out-Null
    if ($proc -and !$proc.HasExited) { [void]$proc.WaitForExit(15000); if (!$proc.HasExited) { $proc.Kill($true) } }
    # Never upload memory contents, raw dumps or private test-host output.
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
