param([string]$OutputDirectory = (Join-Path $PSScriptRoot '..\SENZE - MULO.Client\artifacts'))
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$plugin = Join-Path $PSScriptRoot 'bin\Release\net471\KolodkaRemover.dll'
if (!(Test-Path -LiteralPath $plugin)) { throw 'Run this folder''s Build.ps1 before packaging.' }
$version = ([xml](Get-Content (Join-Path $root 'SENZE - MULO.Server\Mulo.Server.csproj') -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
& (Join-Path $root 'SENZE - MULO.Client\Package.ps1') -OutputDirectory $OutputDirectory
$archive = Join-Path $OutputDirectory "SENZE - MULO $version.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::Open($archive,[IO.Compression.ZipArchiveMode]::Update)
try {
    $entryName = 'BepInEx/plugins/SENZE - MULO.Client/KolodkaRemover.dll'
    $old = $zip.GetEntry($entryName)
    if ($old) { $old.Delete() }
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$plugin,$entryName,[IO.Compression.CompressionLevel]::Optimal)
} finally { $zip.Dispose() }
Write-Output "Combined Mulo + KolodkaRemover package: $archive"
