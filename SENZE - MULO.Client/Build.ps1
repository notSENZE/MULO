param(
    [string]$SptRoot = 'S:\SPT',
    [string]$MoreBotsRoot = $SptRoot,
    [switch]$RunChecks
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
foreach ($project in @('SENZE - MULO.Server\Mulo.Server.csproj','SENZE - MULO.Client\Prepatch\Mulo.Prepatch.csproj','SENZE - MULO.Client\Plugin\Mulo.Client.csproj')) {
    & dotnet build (Join-Path $root $project) -c Release "-p:SptRoot=$SptRoot" "-p:MoreBotsRoot=$MoreBotsRoot" -p:NuGetAudit=false --nologo
    if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}
if ($RunChecks) {
    $client = Join-Path $PSScriptRoot 'Plugin\bin\Release\net471\Mulo.Client.dll'
    & dotnet run --project (Join-Path $PSScriptRoot 'Tests\Logic\Mulo.Checks.csproj') -c Release "-p:SptRoot=$SptRoot" "-p:MoreBotsRoot=$MoreBotsRoot" -p:NuGetAudit=false -- $SptRoot $client
    if ($LASTEXITCODE -ne 0) { throw 'Logic checks failed.' }
    & dotnet run --project (Join-Path $root 'SENZE - MULO.Server\Tests\Mulo.ServerChecks.csproj') -c Release -p:NuGetAudit=false -- (Join-Path $root 'SENZE - MULO.Server\db\bots\types\mulo.json')
    if ($LASTEXITCODE -ne 0) { throw 'Server checks failed.' }
    & dotnet build (Join-Path $PSScriptRoot 'Tests\Integration\Mulo.IntegrationChecks.csproj') -c Release -p:NuGetAudit=false --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Integration check build failed.' }
    & (Join-Path $PSScriptRoot 'Tests\Integration\bin\Release\net471\Mulo.IntegrationChecks.exe') $SptRoot $client --with-sain
    if ($LASTEXITCODE -ne 0) { throw 'Integration checks failed.' }
}
