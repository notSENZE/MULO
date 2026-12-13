using System;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using HarmonyLib;

namespace Senze.Mulo.Client
{
    [HarmonyPatch(typeof(KeycardDoor), nameof(KeycardDoor.UnlockOperation))]
    internal static class MuloMasterkeyDoorPatch
    {
        private static void Prefix(KeycardDoor __instance, KeyComponent key)
        {
            var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            RegisterCard(__instance, key?.Template?.KeyId, world?.LocationId);
        }

        internal static void RegisterCard(KeycardDoor reader, string cardId, string location)
        {
            if (!MuloMasterkey.CanRegisterForReader(cardId, reader.KeyId, location)) return;
            var accepted = reader._additionalKeys ?? Array.Empty<string>();
            if (Array.IndexOf(accepted, MuloMasterkey.TemplateId) >= 0) return;
            var expanded = new string[accepted.Length + 1];
            Array.Copy(accepted, expanded, accepted.Length);
            expanded[accepted.Length] = MuloMasterkey.TemplateId;
            reader._additionalKeys = expanded;
        }
    }

    [HarmonyPatch(typeof(BaseLocalGame<EftGamePlayerOwner>), nameof(BaseLocalGame<EftGamePlayerOwner>.RemoveUsedLocationKeycard))]
    internal static class MuloMasterkeyEntryPatch
    {
        private static bool Prefix(BaseLocalGame<EftGamePlayerOwner> __instance, Profile profile, string keyId)
        {
            if (string.IsNullOrEmpty(keyId) || profile?.Inventory == null) return true;
            var selected = profile.Inventory.GetPlayerItems(EPlayerItems.Equipment)
                .FirstOrDefault(item => item.Id == keyId);
            if (selected == null || MuloMasterkey.ConsumesEntryUse(selected.StringTemplateId, __instance.Location?.Id)) return true;
            Plugin.LogEncounter("Mulo masterkey: Labs entry use suppressed; door uses unchanged.");
            return false;
        }
    }
}
