# Prepare the exact producer WPF 0.7.0 candidate for development-only admission.
# Does not change the historical vendored DLL, production pin, or publication gate.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$ArtifactArchive
)
$ErrorActionPreference = 'Stop'
$artifactId = 16927137786
$producerRun = '49641265976'
$producerSource = 'ea692b7edb730419dc8449c4c36ed752fab73baa'
$archiveHash = 'C47555DB0719B0D453C1C418A61BFF58D291B9C22ABD6AA7461F4F969B9883ED'
$packageHash = '539735FC3F76957B0EAF0D7AC145EFB4787E37452A34807B7105FE64DED12A71'
$dllHash = '4350021BFC9B5FE3E41EF9E6452CBA73D336C06A2B641EB509A804B340EC6D9E'
$destinationPath = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $destinationPath) { throw 'Candidate destination must be new.' }
[IO.Directory]::CreateDirectory($destinationPath) | Out-Null
try {
    if (-not $ArtifactArchive) {
        if (-not $env:GH_TOKEN) { throw 'Provide the exact downloaded artifact ZIP or an Actions-read token in GH_TOKEN.' }
        $ArtifactArchive = Join-Path $destinationPath 'producer-artifact.zip'
        $uri = "https://api.github.com/repos/gs-applabs/Opsis.UI-public/actions/artifacts/$artifactId/zip"
        Invoke-WebRequest -Uri $uri -Headers @{
            Authorization = "Bearer $env:GH_TOKEN"
            Accept = 'application/vnd.github+json'
            'X-GitHub-Api-Version' = '2022-11-28'
        } -OutFile $ArtifactArchive
    }
    $outer = (Resolve-Path -LiteralPath $ArtifactArchive).Path
    if ((Get-FileHash -LiteralPath $outer -Algorithm SHA256).Hash -ne $archiveHash) {
        throw 'Producer artifact ZIP does not match the recorded Actions SHA256.'
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    function Copy-ExactEntry([string]$Zip, [string]$Name, [string]$Output) {
        $archive = [IO.Compression.ZipFile]::OpenRead($Zip)
        try {
            $entries = @($archive.Entries | Where-Object { $_.FullName -ceq $Name })
            if ($entries.Count -ne 1 -or $entries[0].Length -gt 16777216) { throw "Missing or invalid exact ZIP entry: $Name" }
            $inputStream = $entries[0].Open()
            try {
                $outputStream = [IO.File]::Open($Output, [IO.FileMode]::CreateNew)
                try { $inputStream.CopyTo($outputStream) } finally { $outputStream.Dispose() }
            } finally { $inputStream.Dispose() }
        } finally { $archive.Dispose() }
    }
    $inner = Join-Path $destinationPath 'Opsis.UI.Wpf-0.7.0-net11.zip'
    $checksum = Join-Path $destinationPath 'package.sha256'
    $manifestPath = Join-Path $destinationPath 'manifest.json'
    Copy-ExactEntry $outer 'Opsis.UI.Wpf-0.7.0-net11.zip' $inner
    Copy-ExactEntry $outer 'Opsis.UI.Wpf-0.7.0-net11.zip.sha256' $checksum
    Copy-ExactEntry $outer 'candidate/manifest.json' $manifestPath
    $checksumText = (Get-Content -LiteralPath $checksum -Raw).Trim()
    if ($checksumText -notmatch '^([a-fA-F0-9]{64})\s+Opsis\.UI\.Wpf-0\.7\.0-net11\.zip$') { throw 'Malformed producer package checksum.' }
    if ($Matches[1] -ne $packageHash -or (Get-FileHash -LiteralPath $inner -Algorithm SHA256).Hash -ne $packageHash) { throw 'Producer package checksum mismatch.' }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if ($manifest.schema -ne 1 -or $manifest.version -ne '0.7.0' -or
        $manifest.targetFramework -ne 'net11.0-windows' -or $manifest.assemblyName -ne 'Opsis.UI.Wpf' -or
        $manifest.assemblyVersion -ne '0.6.1.0' -or $manifest.fileVersion -ne '0.7.0.0' -or
        $manifest.source -ne $producerSource -or [string]$manifest.run -ne $producerRun -or
        $manifest.status -ne 'verified-candidate' -or $manifest.sha256 -ne $dllHash) {
        throw 'Unexpected producer manifest identity or provenance.'
    }
    $dll = Join-Path $destinationPath 'Opsis.UI.Wpf.dll'
    Copy-ExactEntry $inner 'Opsis.UI.Wpf.dll' $dll
    $hash = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
    if ($hash -ne $dllHash -or $hash -ne $manifest.sha256 -or (Get-Item -LiteralPath $dll).Length -ne 44544) { throw 'WPF DLL differs from the exact pinned producer artifact.' }
    if ([Diagnostics.FileVersionInfo]::GetVersionInfo($dll).FileVersion -ne '0.7.0.0') { throw 'Wrong WPF product version.' }
    $identity = [Reflection.AssemblyName]::GetAssemblyName($dll)
    if ($identity.Name -ne 'Opsis.UI.Wpf' -or $identity.Version.ToString() -ne '0.6.1.0') { throw 'Wrong WPF ABI.' }
    [pscustomobject]@{ Dll = $dll; Sha256 = $hash; ProducerRun = $producerRun; ArtifactId = $artifactId }
} catch {
    # Never return a partially admitted candidate. Keep the failed evidence for inspection.
    throw
}
