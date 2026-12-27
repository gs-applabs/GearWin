# Stage the exact stable WPF dependency from the official release package.
# Retains the old parameter name for scripts that supply a local archive.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination,[string]$ArtifactArchive)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $root) { throw 'Destination must be new.' }
[IO.Directory]::CreateDirectory($root) | Out-Null
if (!$ArtifactArchive) {
    $ArtifactArchive = Join-Path $root 'Opsis.UI-0.7.0-net11.zip'
    Invoke-WebRequest -UseBasicParsing -Uri 'https://github.com/gs-applabs/Opsis.UI-public/releases/download/v0.7.0/Opsis.UI-0.7.0-net11.zip' -OutFile $ArtifactArchive
}
if ((Get-FileHash -LiteralPath $ArtifactArchive -Algorithm SHA256).Hash -ne '2D06FAF031EAC240BB044AA0045A1FAEC55A3303A1D27F9F925B3EBCD8738252') { throw 'Wrong stable package SHA-256.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $ArtifactArchive).Path)
try {
    foreach ($name in 'Opsis.UI.Wpf.dll','manifest.json','LICENSE') {
        $entry = @($archive.Entries | Where-Object FullName -CEQ $name)
        if ($entry.Count -ne 1 -or $entry[0].Length -gt 16777216) { throw "Invalid package entry: $name" }
        $input = $entry[0].Open()
        try {
            $output = [IO.File]::Open((Join-Path $root $name),[IO.FileMode]::CreateNew)
            try { $input.CopyTo($output) } finally { $output.Dispose() }
        } finally { $input.Dispose() }
    }
} finally { $archive.Dispose() }
$dll = Join-Path $root 'Opsis.UI.Wpf.dll'
$manifest = Get-Content (Join-Path $root 'manifest.json') -Raw | ConvertFrom-Json
$hash = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
if ($manifest.status -ne 'stable-core-library' -or $manifest.source -ne 'd96d01df75d681255cb981ecb022971816c794ea' -or $hash -ne '2361D9AA10C08FAA7D6854E59B11920E846F85728E69803839940984B201FA51' -or $hash -ne $manifest.files.'Opsis.UI.Wpf.dll') { throw 'Wrong stable WPF bytes or provenance' }
$identity = [Reflection.AssemblyName]::GetAssemblyName($dll)
if ($identity.Name -ne 'Opsis.UI.Wpf' -or $identity.Version.ToString() -ne '0.6.1.0' -or [Diagnostics.FileVersionInfo]::GetVersionInfo($dll).FileVersion -ne '0.7.0.0') { throw 'Wrong WPF identity' }
[pscustomobject]@{Dll=$dll;Sha256=$hash;ProducerRun='52057591603';ArtifactId=17954818340}
