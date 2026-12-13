using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using Mono.Cecil;
using MoreBotsAPI;

namespace Senze.Mulo.Prepatch
{
    [BepInDependency("com.morebotsapiprepatch.tacticaltoaster", "2.1.2")]
    [BepInPlugin(MuloIdentity.PrepatchGuid, "Senze - Mulo Prepatch", MuloIdentity.Version)]
    public sealed class MuloPrepatchPlugin : BaseUnityPlugin
    {
    }

    public static class WildSpawnTypePatch
    {
        public static IEnumerable<string> TargetDLLs { get; } = new[] { "Assembly-CSharp.dll" };

        public static void Patch(ref AssemblyDefinition assembly)
        {
            var spawnType = assembly.MainModule.GetType("EFT.WildSpawnType");
            if (spawnType.Fields.Any(field => field.HasConstant && Convert.ToInt32(field.Constant) == MuloIdentity.SpawnType))
                throw new InvalidOperationException("Mulo's WildSpawnType 947321 is already in use.");

            var partisan = spawnType.Fields.Single(field => field.Name == "bossPartisan");
            var mulo = new CustomWildSpawnType(
                MuloIdentity.SpawnType,
                MuloIdentity.BotType,
                "Boss",
                Convert.ToInt32(partisan.Constant),
                isBoss: true,
                isFollower: false,
                isHostileToEverybody: false);
            mulo.SetCountAsBossForStatistics(true);
            mulo.SetShouldUseFenceNoBossAttack(false, false);
            mulo.SetExcludedDifficulties(new List<int> { 0, 2, 3 });
            CustomWildSpawnTypeManager.RegisterWildSpawnType(mulo, assembly);
            var environment = assembly.MainModule.GetType("EFT.EEnvironmentUIType");
            if (environment.Fields.Any(field => field.HasConstant && Convert.ToInt32(field.Constant) == MuloIdentity.MenuEnvironmentType))
                throw new InvalidOperationException("Mulo's menu environment enum is already in use.");
            environment.Fields.Add(new FieldDefinition("MuloEnvironmentUiType",
                FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.Literal | FieldAttributes.HasDefault, environment)
            { Constant = MuloIdentity.MenuEnvironmentType });
        }
    }
}
