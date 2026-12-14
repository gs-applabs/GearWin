# Creates a new, empty Hyper-V test machine for GearWin acceptance tests.
# It only adds a virtual machine and its disk in a new folder; it changes no existing machine,
# disk or network, and refuses to reuse a name or folder. Run from an elevated PowerShell.
#Requires -Version 5.1
#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$IsoPath,
    [Parameter(Mandatory = $true)][string]$Folder,
    [ValidatePattern('^[A-Za-z0-9-]{1,40}$')][string]$Name = 'GearWin-Test',
    [ValidateRange(4, 16)][int]$MemoryGB = 8,
    [ValidateRange(64, 256)][int]$DiskGB = 80
)
$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $IsoPath -PathType Leaf)) { throw "Installation image not found: $IsoPath" }
if (Test-Path -LiteralPath $Folder) { throw "Choose a folder that does not exist yet: $Folder" }
if (Get-VM -Name $Name -ErrorAction SilentlyContinue) { throw "A virtual machine named $Name already exists." }
$switch = Get-VMSwitch -Name 'Default Switch' -ErrorAction SilentlyContinue

$free = (Get-PSDrive -Name ([IO.Path]::GetPathRoot([IO.Path]::GetFullPath($Folder)).Substring(0, 1))).Free
if ($free -lt ($DiskGB + 10) * 1GB) { throw "Not enough free space for a $DiskGB GB virtual disk." }

New-Item -ItemType Directory -Path $Folder | Out-Null
$vm = New-VM -Name $Name -Generation 2 -MemoryStartupBytes ($MemoryGB * 1GB) -Path $Folder `
    -NewVHDPath (Join-Path $Folder "$Name.vhdx") -NewVHDSizeBytes ($DiskGB * 1GB)
Set-VMProcessor -VM $vm -Count ([Math]::Min(4, [Environment]::ProcessorCount))
Set-VM -VM $vm -AutomaticCheckpointsEnabled $false -CheckpointType Standard
if ($switch) { Connect-VMNetworkAdapter -VMName $Name -SwitchName $switch.Name }
$dvd = Add-VMDvdDrive -VM $vm -Path $IsoPath -Passthru
Set-VMFirmware -VM $vm -FirstBootDevice $dvd -EnableSecureBoot On
# A virtual TPM, as Windows 11 setup requires.
Set-VMKeyProtector -VMName $Name -NewLocalKeyProtector
Enable-VMTPM -VMName $Name

Write-Host "Created $Name in $Folder."
Write-Host "Start it from Hyper-V Manager, install Windows, then take a checkpoint named 'clean' before testing."
