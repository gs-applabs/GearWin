[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ResultsDirectory
)
$ErrorActionPreference = 'Stop'
# Capture both suites even if one fails. A failed suite must still fail the job.
$PSNativeCommandUseErrorActionPreference = $false
New-Item -ItemType Directory -Force -Path $ResultsDirectory | Out-Null
$ResultsDirectory = (Resolve-Path -LiteralPath $ResultsDirectory).Path
$suites = @(
    @{ Project = 'wpf/OptimizerWpf.Tests'; Name = 'desktop' },
    @{ Project = 'migration/GearWin.Migration.Tests'; Name = 'migration' }
)
$failures = [System.Collections.Generic.List[string]]::new()
foreach ($suite in $suites) {
    Write-Host "=== $($suite.Name) tests ==="
    # Per-test timeout, not a shorter overall suite deadline. Sequence XML and
    # TRX identify blocked tests without collecting memory dumps.
    & dotnet test $suite.Project -c Release --logger 'console;verbosity=normal' --logger "trx;LogFileName=$($suite.Name).trx" --results-directory $ResultsDirectory --blame-hang-timeout 4m --blame-hang-dump-type none
    $code = $LASTEXITCODE
    if ($code -ne 0) { $failures.Add("$($suite.Name): exit $code") }
}
if ($failures.Count -gt 0) { throw ("Test suite failure: " + ($failures -join '; ')) }
