using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Configuration;
using Diz.Jobs;
using EFT;
using EFT.CameraControl;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace KolodkaRemover
{
    [BepInPlugin(PluginGuid, "KolodkaRemover", "1.0.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.senze.kolodkaremover";
        internal const string WeaponTemplateId = "6b0f1123c1b7f6513aa00e17";

        private readonly HashSet<KolodkaVisibility> activeModels = new HashSet<KolodkaVisibility>();
        private ConfigEntry<bool> debugLogging;
        private Harmony harmony;
        internal static Plugin Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
            debugLogging = Config.Bind("Development", "DebugLogging", false,
                "Log model changes and pool restoration at Info level during development.");
            harmony = new Harmony(PluginGuid);
            harmony.PatchAll(typeof(Plugin).Assembly);
            Logger.LogInfo("KolodkaRemover 1.0.0 loaded. Target: " + WeaponTemplateId);
        }

        internal void Apply(Item item, GameObject model, ECameraType cameraType, bool isAnimated)
        {
            if (model == null)
            {
                return;
            }

            KolodkaVisibility visibility = model.GetComponent<KolodkaVisibility>();
            if (!string.Equals(item.TemplateId, WeaponTemplateId, StringComparison.Ordinal))
            {
                if (visibility != null)
                {
                    visibility.Restore();
                }
                return;
            }

            if (visibility == null)
            {
                visibility = model.AddComponent<KolodkaVisibility>();
            }

            int count = visibility.Hide();
            if (count == 0)
            {
                Logger.LogWarning("No verified Kolodka renderer found for target weapon on model " + model.name);
                return;
            }

            activeModels.Add(visibility);
            DebugLog($"Hidden {count} renderer(s); model={model.GetInstanceID()}, camera={cameraType}, animated={isAnimated}.");
        }

        internal void ModelRestored(KolodkaVisibility visibility, int count)
        {
            activeModels.Remove(visibility);
            DebugLog($"Restored {count} renderer(s); model={visibility.gameObject.GetInstanceID()}.");
        }

        private void DebugLog(string message)
        {
            if (debugLogging.Value)
            {
                Logger.LogInfo("[Debug] " + message);
            }
        }

        private void OnDestroy()
        {
            foreach (KolodkaVisibility model in new List<KolodkaVisibility>(activeModels))
            {
                if (model != null)
                {
                    model.Restore();
                }
            }
            activeModels.Clear();
            harmony?.UnpatchSelf();
            Instance = null;
        }
    }

    [HarmonyPatch(typeof(ObjectsFactory), nameof(ObjectsFactory.CreateItemAsync), new[]
    {
        typeof(Item), typeof(ECameraType), typeof(IPlayer), typeof(bool),
        typeof(YieldDelegate), typeof(CancellationToken)
    })]
    internal static class CreateWeaponModelPatch
    {
        private static void Postfix(Item item, ECameraType cameraType, bool isAnimated, ref Task<GameObject> __result)
        {
            if (item is Weapon)
            {
                __result = ApplyAfterCreation(__result, item, cameraType, isAnimated);
            }
        }

        private static async Task<GameObject> ApplyAfterCreation(Task<GameObject> creation, Item item,
            ECameraType cameraType, bool isAnimated)
        {
            // Keep Unity's synchronization context; never move renderer access to a worker thread.
            GameObject model = await creation;
            Plugin plugin = Plugin.Instance;
            if (plugin != null)
            {
                plugin.Apply(item, model, cameraType, isAnimated);
            }
            return model;
        }
    }

    [HarmonyPatch(typeof(WeaponPrefab), nameof(WeaponPrefab.ReturnToPool), new Type[0])]
    internal static class ReturnWeaponModelPatch
    {
        private static void Prefix(WeaponPrefab __instance)
        {
            KolodkaVisibility visibility = __instance.GetComponent<KolodkaVisibility>();
            if (visibility != null)
            {
                visibility.Restore();
            }
        }
    }
}

