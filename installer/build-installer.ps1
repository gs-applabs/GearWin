# Local candidate build; same payload/validation pipeline as CI.
# Run from anywhere. -SkipTests skips the ordinary regression suite only;
# required installer payload/icon checks remain mandatory.
param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
& "$root/tools/build-setup-ci.ps1" -LocalCandidate -SkipTests:$SkipTests
