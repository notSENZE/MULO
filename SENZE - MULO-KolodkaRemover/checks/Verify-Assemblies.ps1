param([string]$SptRoot = 'S:\SPT')
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $SptRoot 'BepInEx\core\Mono.Cecil.dll')
$gamePath = Join-Path $SptRoot 'EscapeFromTarkov_Data\Managed\Assembly-CSharp.dll'
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($gamePath)
$pluginPath = Join-Path $PSScriptRoot '..\bin\Release\net471\KolodkaRemover.dll'
$plugin = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($pluginPath)
try {
    $factory = $game.MainModule.GetType('EFT.ObjectsFactory')
    $expectedParameters = @('EFT.InventoryLogic.Item', 'EFT.CameraControl.ECameraType',
        'EFT.IPlayer', 'System.Boolean', 'Diz.Jobs.YieldDelegate', 'System.Threading.CancellationToken')
    $create = @($factory.Methods | Where-Object {
        $_.Name -eq 'CreateItemAsync' -and
        (($_.Parameters | ForEach-Object { $_.ParameterType.FullName }) -join '|') -eq ($expectedParameters -join '|')
    })
    if ($create.Count -ne 1 -or $create[0].ReturnType.FullName -ne 'System.Threading.Tasks.Task`1<UnityEngine.GameObject>') {
        throw 'CreateItemAsync signature does not match the verified target.'
    }
    $return = @($game.MainModule.GetType('WeaponPrefab').Methods | Where-Object {
        $_.Name -eq 'ReturnToPool' -and $_.Parameters.Count -eq 0 -and $_.IsVirtual
    })
    if ($return.Count -ne 1) { throw 'WeaponPrefab.ReturnToPool signature does not match.' }
    function Get-AllTypes($types) {
        foreach ($type in $types) {
            $type
            Get-AllTypes $type.NestedTypes
        }
    }
    $allTypes = @(Get-AllTypes $game.MainModule.Types)
    function Find-Calls([string]$ownerPrefix, [string]$target) {
        @($allTypes | Where-Object { $_.FullName.StartsWith($ownerPrefix) } | ForEach-Object {
            foreach ($method in $_.Methods) {
                if (!$method.HasBody) { continue }
                foreach ($instruction in $method.Body.Instructions) {
                    if ($instruction.Operand -is [Mono.Cecil.MethodReference] -and
                        $instruction.Operand.FullName.Contains($target)) { $method.FullName }
                }
            }
        })
    }
    $previewCalls = Find-Calls 'EFT.UI.WeaponModding.WeaponPreview' 'EFT.ObjectsFactory::CreateCleanLootPrefab('
    $handsCalls = Find-Calls 'EFT.Player/' 'EFT.ObjectsFactory::CreateItemAsync('
    $bodyCalls = Find-Calls 'EFT.PlayerBody/SlotView' 'EFT.ObjectsFactory::CreateItemAsync('
    if (!$previewCalls.Count -or !$handsCalls.Count -or !$bodyCalls.Count) { throw 'A required model creation path is missing.' }
    $bridge = @($factory.Methods | Where-Object { $_.Name -eq 'CreateItem' -and $_.Parameters.Count -eq 4 })[0]
    if (!($bridge.Body.Instructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq 'CreateItemAsync'
    })) { throw 'Synchronous CreateItem no longer calls CreateItemAsync.' }
    if ($plugin.MainModule.AssemblyReferences | Where-Object { $_.Name -match 'Mulo|WTT|MoreBots' }) {
        throw 'Unexpected mod dependency.'
    }
    $pluginTypes = @(Get-AllTypes $plugin.MainModule.Types)
    if ($pluginTypes.Methods.Name | Where-Object { $_ -in @('Update', 'LateUpdate', 'FixedUpdate') }) {
        throw 'Unexpected per-frame callback.'
    }
    foreach ($patchName in @('CreateWeaponModelPatch', 'ReturnWeaponModelPatch')) {
        $type = $plugin.MainModule.GetType("KolodkaRemover.$patchName")
        $attribute = @($type.CustomAttributes | Where-Object { $_.AttributeType.FullName -eq 'HarmonyLib.HarmonyPatch' })[0]
        if ($null -eq $attribute) { throw "Missing Harmony target: $patchName" }
        $arguments = $attribute.ConstructorArguments
        $owner = $game.MainModule.GetType($arguments[0].Value.FullName)
        $methodName = $arguments[1].Value
        $parameters = @($arguments[2].Value | ForEach-Object { $_.Value.FullName })
        $matches = @($owner.Methods | Where-Object {
            $_.Name -eq $methodName -and
            (($_.Parameters | ForEach-Object { $_.ParameterType.FullName }) -join '|') -eq ($parameters -join '|')
        })
        if ($matches.Count -ne 1) { throw "Harmony target is missing or ambiguous: $patchName" }
        Write-Output "PASS: exact Harmony target $($matches[0].FullName)"
    }
    Write-Output "PASS: preview ($($previewCalls.Count)), hands ($($handsCalls.Count)), body-slot ($($bodyCalls.Count)) call paths."
    Write-Output 'PASS: standalone dependencies; no per-frame callbacks.'
    Write-Output "Assembly-CSharp SHA256: $((Get-FileHash -LiteralPath $gamePath -Algorithm SHA256).Hash)"
    Write-Output "SPT core version: $((Get-Item (Join-Path $SptRoot 'BepInEx\plugins\spt\spt-core.dll')).VersionInfo.ProductVersion)"
} finally {
    $plugin.Dispose()
    $game.Dispose()
}
