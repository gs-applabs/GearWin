#Requires -Version 7.0
# Local candidate build; same payload/validation pipeline as CI.
# Run from anywhere with pwsh -File installer/build-installer.ps1.
# -SkipTests skips the ordinary regression suite only;
# required installer payload/icon checks remain mandatory.
param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
& "$root/tools/build-setup-ci.ps1" -LocalCandidate -SkipTests:$SkipTests
