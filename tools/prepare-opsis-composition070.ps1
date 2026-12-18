# Stage the exact OPSIS.UI 0.7.0 Composition development candidate.
# The shared renderer is not a release dependency until independently accepted.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$ArtifactArchive
)
$ErrorActionPreference = 'Stop'
$artifactId = 16928026171
$archiveHash = '899BFA9EBA9E3B3484EC4132A016B7540E32CDFA66708E4BC6C1ABADDAF9241D'
$packageHash = '179E7AC4364F1137B93B115B631CDB7ACABBF8CC0D43C8CEE179CF2275C236DE'
$expected = [ordered]@{
    'Opsis.UI.dll' = 'C90451480F85ADCF54A49F7A827D437877AEAA877C407421F1A36BC8371CA2BD'
    'Opsis.UI.Composition.dll' = '528E366C00FF84BF0FCCF9F0DDAD85170B17233421CE0ECFC01502497CBD8889'
    'Opsis.UI.Composition.Native.dll' = 'E3C4274BBDC48F5E1DBBBB5B1DAA16FD9A9269323DAFDB80BE95CC1173E90490'
}
$destinationPath = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $destinationPath) { throw 'Composition staging directory must be new.' }
[IO.Directory]::CreateDirectory($destinationPath) | Out-Null
if (-not $ArtifactArchive) {
    if (-not $env:GH_TOKEN) { throw 'Provide the exact downloaded artifact ZIP or an Actions-read token in GH_TOKEN.' }
    $ArtifactArchive = Join-Path $destinationPath 'producer-composition-artifact.zip'
    Invoke-WebRequest -Uri "https://api.github.com/repos/gs-applabs/Opsis.UI-public/actions/artifacts/$artifactId/zip" -Headers @{
        Authorization = "Bearer $env:GH_TOKEN"
        Accept = 'application/vnd.github+json'
        'X-GitHub-Api-Version' = '2022-11-28'
    } -OutFile $ArtifactArchive
}
$outer = (Resolve-Path -LiteralPath $ArtifactArchive).Path
if ((Get-FileHash -LiteralPath $outer -Algorithm SHA256).Hash -ne $archiveHash) { throw 'Wrong Composition artifact digest.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Copy-ExactEntry([string]$Zip, [string]$Name, [string]$Output) {
    $archive = [IO.Compression.ZipFile]::OpenRead($Zip)
    try {
        $entries = @($archive.Entries | Where-Object { $_.FullName -ceq $Name })
        if ($entries.Count -ne 1 -or $entries[0].Length -gt 16777216) { throw "Invalid exact ZIP entry: $Name" }
        $inputStream = $entries[0].Open()
        try {
            $outputStream = [IO.File]::Open($Output, [IO.FileMode]::CreateNew)
            try { $inputStream.CopyTo($outputStream) } finally { $outputStream.Dispose() }
        } finally { $inputStream.Dispose() }
    } finally { $archive.Dispose() }
}
$inner = Join-Path $destinationPath 'Opsis.UI-0.7.0-composition-candidate.zip'
Copy-ExactEntry $outer 'artifacts/Opsis.UI-0.7.0-composition-candidate.zip' $inner
if ((Get-FileHash -LiteralPath $inner -Algorithm SHA256).Hash -ne $packageHash) { throw 'Wrong Composition package digest.' }
$manifestPath = Join-Path $destinationPath 'composition-manifest.json'
Copy-ExactEntry $inner 'composition-manifest.json' $manifestPath
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if ($manifest.version -ne '0.7.0' -or $manifest.nativeVersion -ne '0.7.0' -or
    $manifest.source -ne 'ea692b7edb730419dc8449c4c36ed752fab73baa' -or
    $manifest.status -ne 'development-candidate-not-release') { throw 'Wrong Composition manifest.' }
foreach ($name in $expected.Keys) {
    $file = Join-Path $destinationPath $name
    Copy-ExactEntry $inner $name $file
    if ($manifest.files.PSObject.Properties[$name].Value -ne $expected[$name] -or
        (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $expected[$name] -or
        [Diagnostics.FileVersionInfo]::GetVersionInfo($file).FileVersion -ne '0.7.0.0') { throw "Wrong Composition member: $name" }
}
[pscustomobject]@{ Root = $destinationPath; ProducerRun = '49641265940'; ArtifactId = $artifactId }
