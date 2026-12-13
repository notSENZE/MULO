param([string]$SptRoot = 'S:\SPT', [switch]$RunChecks)
$ErrorActionPreference = 'Stop'
dotnet build "$PSScriptRoot\KolodkaRemover.csproj" -c Release "-p:SptRoot=$SptRoot" -p:NuGetAudit=false
if ($LASTEXITCODE -ne 0) { throw 'KolodkaRemover build failed.' }
if ($RunChecks) {
    & "$PSScriptRoot\checks\Verify-Assemblies.ps1" -SptRoot $SptRoot
    dotnet run --project "$PSScriptRoot\checks\KolodkaRemover.Checks.csproj" -c Release
    if ($LASTEXITCODE -ne 0) { throw 'KolodkaRemover lifecycle checks failed.' }
}
$pluginDirectory = Join-Path $PSScriptRoot 'release\BepInEx\plugins\SENZE - MULO.Client'
New-Item -ItemType Directory -Path $pluginDirectory -Force | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot\bin\Release\net471\KolodkaRemover.dll" -Destination $pluginDirectory -Force
Copy-Item -LiteralPath "$PSScriptRoot\README.txt" -Destination "$PSScriptRoot\release\KolodkaRemover-README.txt" -Force
Write-Output "Release staged in $PSScriptRoot\release"

