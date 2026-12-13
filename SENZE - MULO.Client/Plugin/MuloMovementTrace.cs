using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
namespace Senze.Mulo.Client
{
    [HarmonyPatch]
    internal static class MuloNativePathTracePatch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(BotOwner), nameof(BotOwner.GoToPoint), new[]
            {
                typeof(Vector3), typeof(bool), typeof(float), typeof(bool),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool)
            });
        }

        private static void Postfix(BotOwner __instance, NavMeshPathStatus __result)
        {
            if (Plugin.EncounterLogging && MuloRaid.Encounters.TryGetValue(__instance, out var encounter))
                encounter.RecordNativePath(__result);
        }
    }
}
