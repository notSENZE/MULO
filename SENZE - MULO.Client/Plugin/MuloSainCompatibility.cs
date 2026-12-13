using System;
using System.Reflection;
using BepInEx.Bootstrap;
using EFT;
using HarmonyLib;

namespace Senze.Mulo.Client
{
    public static class MuloSainCompatibility
    {
        public static MethodInfo FindExclusionMethod(Assembly assembly)
        {
            var type = assembly.GetType("SAIN.Components.BotController.BotSpawnController", false);
            return type?.GetMethod("IsExcluded", BindingFlags.Public | BindingFlags.Static,
                null, new[] { typeof(WildSpawnType) }, null);
        }

        internal static void InstallIfPresent(Harmony harmony)
        {
            if (!Chainloader.PluginInfos.TryGetValue("me.sol.sain", out var info))
                return;
            var target = FindExclusionMethod(info.Instance.GetType().Assembly);
            if (target == null || target.ReturnType != typeof(bool))
                throw new InvalidOperationException("The installed SAIN exclusion API is unsupported.");
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(MuloSainCompatibility), nameof(ExclusionPostfix)));
        }

        public static void ExclusionPostfix(WildSpawnType type, ref bool __result)
        {
            if ((int)type == MuloIdentity.SpawnType)
                __result = true;
        }
    }
}
