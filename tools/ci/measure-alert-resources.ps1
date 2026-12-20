#Requires -Version 7.0
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Disposable runner required' }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $PSScriptRoot 'AlertResourceProbe/AlertResourceProbe.csproj'
dotnet build $project -c Release
if ($LASTEXITCODE -ne 0) { throw 'Alert resource probe build failed' }
$dll = Join-Path $PSScriptRoot 'AlertResourceProbe/bin/Release/net11.0-windows/AlertResourceProbe.dll'
if (!(Test-Path -LiteralPath $dll)) { throw 'Missing alert diagnostic assembly' }
$apphost = Join-Path $root 'wpf/OptimizerWpf/bin/Release/net11.0-windows/GearWin.exe'
if (!(Test-Path -LiteralPath $apphost)) { throw 'Missing built SMART apphost' }
$failures = [Collections.Generic.List[string]]::new()
foreach ($mode in @('baseline','temperature','smart','isolated-smart')) {
    $csv = Join-Path $Out ("alert-resources-" + $mode + ".csv")
    $info = [Diagnostics.ProcessStartInfo]::new('dotnet')
    $info.UseShellExecute = $false
    $info.WorkingDirectory = $root
    foreach ($arg in @($dll,$mode,$csv,$apphost)) { $info.ArgumentList.Add($arg) }
    $p = [Diagnostics.Process]::Start($info)
    try {
        if (!$p.WaitForExit(240000)) {
            $p.Kill($true); $null = $p.WaitForExit(10000)
            $failures.Add("$mode timed out")
        } elseif ($p.ExitCode -ne 0) { $failures.Add("$mode exit $($p.ExitCode)") }
    } finally { $p.Dispose() }
    if (Test-Path -LiteralPath $csv) {
        $rows = @(Import-Csv -LiteralPath $csv)
        $settled = @($rows | Where-Object phase -eq 'settled')
        if ($settled.Count -ne 18 -or @($rows | Where-Object phase -eq 'after-finalizers').Count -ne 1) {
            $failures.Add("$mode incomplete samples")
        } else {
            $start = [int]$settled[0].handles
            $end = [int]$settled[-1].handles
            $final = [int]($rows | Where-Object phase -eq 'after-finalizers').handles
            Write-Host "DIAGNOSTIC $mode : settled first=$start last=$end delta=$($end-$start), after-finalizers=$final; not acceptance"
        }
    } else { $failures.Add("$mode no sample file") }
}
if ($failures.Count) { throw ($failures -join '; ') }
