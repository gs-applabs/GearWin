# Parse the SOS substring filter as exact types, not the aggregate count.
# No runtime/dump access here, so fixtures can run before the expensive probe.
function Read-HomeHeapStatistics {
    param([string[]] $Lines)
    $rows = [System.Collections.Generic.List[object]]::new()
    $header = $false
    $totalSeen = $false
    [long] $totalCount = 0
    [long] $totalBytes = 0
    foreach ($line in (($Lines -join "`n") -split '\r?\n')) {
        if ($line -match '^\s*MT\s+Count\s+TotalSize\s+Class Name\s*$') {
            if ($header -or $totalSeen) { throw 'Duplicate SOS statistics header' }
            $header = $true
            continue
        }
        if ($line -match '^\s*Total\s+([\d,]+)\s+objects?,\s+([\d,]+)\s+bytes?\s*$') {
            if ($totalSeen) { throw 'Duplicate SOS statistics total' }
            $totalCount = [long]($Matches[1] -replace ',','')
            $totalBytes = [long]($Matches[2] -replace ',','')
            $totalSeen = $true
            continue
        }
        if ($header -and !$totalSeen -and $line.Trim().Length -gt 0) {
            if ($line -notmatch '^\s*([0-9a-fA-F]+)\s+([\d,]+)\s+([\d,]+)\s+(.+?)\s*$') {
                throw 'Unrecognized SOS statistics row'
            }
            $mt = $Matches[1]
            $count = [long]($Matches[2] -replace ',','')
            $bytes = [long]($Matches[3] -replace ',','')
            $name = $Matches[4]
            if ($count -le 0 -or $name -cnotlike '*OptimizerWpf.Views.HomeView*') {
                throw 'Unexpected filtered SOS type or count'
            }
            $rows.Add([pscustomobject]@{ MT = $mt; Count = $count; Bytes = $bytes; Name = $name })
        }
    }
    if (!$totalSeen -or (!$header -and $totalCount -ne 0)) { throw 'Unrecognized SOS heap statistics format' }
    $sumCount = [long](($rows | Measure-Object Count -Sum).Sum)
    $sumBytes = [long](($rows | Measure-Object Bytes -Sum).Sum)
    if ($sumCount -ne $totalCount -or $sumBytes -ne $totalBytes) { throw 'SOS statistics totals do not reconcile' }
    $exact = @($rows | Where-Object { $_.Name -ceq 'OptimizerWpf.Views.HomeView' })
    return [pscustomobject]@{
        Exact = $exact
        ExactCount = [long](($exact | Measure-Object Count -Sum).Sum)
        FilteredCount = $totalCount
    }
}

function Test-HomeHeapStatisticsParser {
    $header = '          MT Count TotalSize Class Name'
    # Actual PASS20 artifact 16486258996: only compiler helper survives.
    $helper = '7ffc42b77cd8     1        24 OptimizerWpf.Views.HomeView+<>c'
    $nested = Read-HomeHeapStatistics @('Statistics:', $header, $helper, 'Total 1 objects, 24 bytes')
    if ($nested.ExactCount -ne 0 -or $nested.FilteredCount -ne 1) { throw 'Nested-only parser regression' }
    $mixed = Read-HomeHeapStatistics @($header, $helper, '7ffc42b77dd8 4 400 OptimizerWpf.Views.HomeView', 'Total 5 objects, 424 bytes')
    if ($mixed.ExactCount -ne 4 -or $mixed.Exact.Count -ne 1) { throw 'Exact-type parser regression' }
    $empty = Read-HomeHeapStatistics @($header, 'Total 0 objects, 0 bytes')
    if ($empty.ExactCount -ne 0) { throw 'Empty heap parser regression' }
    $rejected = $false
    try { $null = Read-HomeHeapStatistics @($header, $helper, 'Total 4 objects, 24 bytes') }
    catch { $rejected = $true }
    if (!$rejected) { throw 'Malformed totals were not rejected' }
}
