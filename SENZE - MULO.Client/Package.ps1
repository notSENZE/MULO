param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'artifacts'))
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$serverSource = Join-Path $root 'SENZE - MULO.Server'
$version = ([xml](Get-Content (Join-Path $serverSource 'Mulo.Server.csproj') -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$stage = Join-Path ([IO.Path]::GetTempPath()) ('SenzeMuloRelease-' + [Guid]::NewGuid().ToString('N'))
$server = Join-Path $stage 'SPT_Runtime\user\mods\SENZE - MULO.Server'
$client = Join-Path $stage 'BepInEx\plugins\SENZE - MULO.Client'
$prepatch = Join-Path $stage 'BepInEx\patchers\SENZE - MULO.Client'
$assemblies = @{
    'SENZE - MULO.Server\bin\Release\net10.0\Mulo.Server.dll'=$server
    'SENZE - MULO.Client\Plugin\bin\Release\net471\Mulo.Client.dll'=$client
    'SENZE - MULO.Client\Prepatch\bin\Release\net471\Mulo.Prepatch.dll'=$prepatch
}
foreach ($relative in $assemblies.Keys) {
    $file = Join-Path $root $relative
    if (!(Test-Path -LiteralPath $file) -or [Reflection.AssemblyName]::GetAssemblyName($file).Version.ToString(3) -ne $version) { throw 'Run Build.ps1 before packaging.' }
    New-Item -ItemType Directory -Path $assemblies[$relative] -Force | Out-Null
    Copy-Item -LiteralPath $file -Destination $assemblies[$relative]
}
foreach ($asset in @('db','bundles','bundles.json')) { Copy-Item -LiteralPath (Join-Path $serverSource $asset) -Destination $server -Recurse }
New-Item -ItemType Directory -Path (Join-Path $server 'config') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $serverSource 'config\mulo.jsonc') -Destination (Join-Path $server 'config')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Plugin\menu') -Destination $client -Recurse
$notice = Get-Content -LiteralPath (Join-Path $serverSource 'THIRD_PARTY_NOTICES.txt') -Raw
$notice = $notice.Replace('LICENSE.txt','https://github.com/notSENZE/MULO/blob/main/LICENSE').Replace('LICENSES/','https://github.com/notSENZE/MULO/tree/main/SENZE%20-%20MULO.Server/LICENSES/')
Set-Content -LiteralPath (Join-Path $server 'THIRD_PARTY_NOTICES.txt') -Value $notice -NoNewline
if (Get-ChildItem -LiteralPath $stage -File -Recurse | Where-Object { $_.Name -match '^(LICENSE|README)(\.|$)' -or $_.Extension -eq '.cfg' }) { throw 'Unexpected documentation or personal configuration in release package.' }
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$archive = Join-Path $OutputDirectory "SENZE - MULO $version.zip"
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $archive -Force
Write-Output $archive
