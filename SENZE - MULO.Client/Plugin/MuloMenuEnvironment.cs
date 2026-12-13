using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Customization;
using EFT.UI;
using HarmonyLib;

namespace Senze.Mulo.Client
{
    internal static class MuloMenuEnvironment
    {
        internal static readonly AccessTools.FieldRef<EnvironmentUI, EEnvironmentUIType> CurrentType =
            AccessTools.FieldRefAccess<EnvironmentUI, EEnvironmentUIType>("_currentEnvironmentUiType");

        internal static void Register(EnvironmentUI environment)
        {
            var type = (EEnvironmentUIType)MuloIdentity.MenuEnvironmentType;
            if (environment._environments.Any(item => item.Type == type)) return;
            var basis = environment._environments.FirstOrDefault(item => item.Type == EEnvironmentUIType.WoodEnvironmentUiType)
                ?? environment._environments.First();
            var entry = new EnvironmentUI.EnvironmentData { Type = type, SceneName = basis.SceneName, EligibleVersions = basis.EligibleVersions };
            environment._environments = environment._environments.Concat(new[] { entry }).ToArray();
            Plugin.LogEncounter("Mulo menu environment registered: " + MuloIdentity.MenuEnvironmentType + ".");
        }

        internal static bool Selected => MonoBehaviourSingleton<EnvironmentUI>.Instantiated
            && CurrentType(MonoBehaviourSingleton<EnvironmentUI>.Instance) == (EEnvironmentUIType)MuloIdentity.MenuEnvironmentType;
    }

    [HarmonyPatch(typeof(EnvironmentUI), nameof(EnvironmentUI.Awake))]
    internal static class MuloRegisterEnvironmentPatch
    {
        private static void Prefix(EnvironmentUI __instance)
        {
            MuloMenuEnvironment.Register(__instance);
            MuloMenuPresentation.Instance?.ConfigureDefault();
        }
    }

    [HarmonyPatch(typeof(CustomizationSolver), nameof(CustomizationSolver.GetAvailableEnvironmentUIs))]
    internal static class MuloAvailableEnvironmentPatch
    {
        private static void Postfix(ref IEnumerable<CustomizationEnvironmentUI> __result)
        {
            var type = (EEnvironmentUIType)MuloIdentity.MenuEnvironmentType;
            var available = __result.ToList();
            if (!available.Any(item => item.EnvironmentUIType == type))
                available.Add(new CustomizationEnvironmentUI
                {
                    Name = "Mulo", EnvironmentUIType = type,
                    Side = new[] { EPlayerSide.Bear, EPlayerSide.Usec, EPlayerSide.Savage }
                });
            __result = available;
        }
    }
}
