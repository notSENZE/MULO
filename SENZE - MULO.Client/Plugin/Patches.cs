using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using HarmonyLib;
using MoreBotsAPI.Patches;
using Newtonsoft.Json;
using SPT.Common.Http;
using UnityEngine;

namespace Senze.Mulo.Client
{
    [HarmonyPatch(typeof(Player.BaseGrenadeHandsController), nameof(Player.BaseGrenadeHandsController.CreateAndRegisterGrenade))]
    internal static class MuloSmokeSpawnPatch
    {
        private static void Postfix(Grenade __result)
        {
            if (!(__result is SmokeGrenade) || __result.WeaponSource?.TemplateId != MuloSmokePolicy.TemplateId) return;
            foreach (var encounter in MuloRaid.Encounters.Values) encounter.Smoke.ConfirmObservationThrow(__result);
        }
    }

    [HarmonyPatch(typeof(BotMemory), nameof(BotMemory.GetHitInner))]
    internal static class MuloHitReactionPatch
    {
        private static void Postfix(BotMemory __instance, DamageInfo damageInfo)
        {
            if (__instance._owner != null && MuloRaid.Encounters.TryGetValue(__instance._owner, out var encounter))
                encounter.RecordHit(damageInfo.Player?.iPlayer, damageInfo.Damage);
        }
    }

    [HarmonyPatch(typeof(LocalGame), nameof(LocalGame.Create))]
    internal static class RaidStartPatch
    {
        private static void Prefix()
        {
            MuloRaid.Reset();
            MuloRaid.Config = JsonConvert.DeserializeObject<MuloConfig>(RequestHandler.GetJson("/senze/mulo/config"))
                ?? throw new InvalidOperationException("Mulo's server configuration is unavailable.");
            MuloRaid.Config.Validate();
        }
    }

    [HarmonyPatch(typeof(LocalGame), nameof(LocalGame.smethod_8))]
    internal static class NightSpawnPatch
    {
        private static void Prefix(WavesSettings wavesSettings, ref BossLocationSpawn[] bossLocationSpawn, out float? __state)
        {
            __state = bossLocationSpawn.FirstOrDefault(spawn => spawn.BossName == MuloIdentity.BotType)?.BossChance;
            var time = Singleton<GameWorld>.Instance?.GameDateTime;
            if (time == null || MuloRaid.Config == null || !MuloRaid.Config.IsNight(time.Calculate().Hour) || !wavesSettings.IsBosses)
                bossLocationSpawn = bossLocationSpawn.Where(spawn => spawn.BossName != MuloIdentity.BotType).ToArray();
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(BossLocationSpawn[] __result, float? __state)
        {
            if (!__state.HasValue)
                return;
            foreach (var spawn in __result.Where(spawn => spawn.BossName == MuloIdentity.BotType))
            {
                spawn.BossChance = __state.Value;
                spawn.Time = UnityEngine.Random.Range((float)MuloEncounterSettings.SpawnDelayMinSeconds, MuloEncounterSettings.SpawnDelayMaxSeconds);
                Plugin.LogEncounter("Mulo native spawn scheduled after " + spawn.Time + " raid seconds.");
            }
        }
    }

    [HarmonyPatch(typeof(GameWorld), nameof(GameWorld.OnGameStarted))]
    internal static class MuloRaidClockPatch
    {
        private static void Postfix()
        {
            MuloRaid.RaidStartedAt = Time.time;
        }
    }

    [HarmonyPatch(typeof(StandartBotBrainActivatePatch), nameof(StandartBotBrainActivatePatch.GetBaseBrain))]
    internal static class MuloBrainPatch
    {
        private static bool Prefix(BotOwner botOwner, ref BaseBrain __result)
        {
            if (!MuloRaid.IsMulo(botOwner))
                return true;
            __result = new MuloBrain(botOwner);
            return false;
        }
    }

    [HarmonyPatch(typeof(BotBoss), nameof(BotBoss.Activate))]
    internal static class MuloBossPatch
    {
        private static bool Prefix(BotBoss __instance)
        {
            if (!MuloRaid.IsMulo(__instance.Owner))
                return true;
            __instance.BossLogic = new MuloBossLogic(__instance.Owner, __instance);
            __instance.NeedProtection = false;
            __instance.BossLogic.Activate();
            __instance.Owner.BotsGroup.BossAppear(__instance.Owner);
            return false;
        }
    }

    [HarmonyPatch(typeof(BotOwner), nameof(BotOwner.PreActivate))]
    internal static class MuloSpeakerPatch
    {
        private static void Prefix(BotOwner __instance)
        {
            if (MuloRaid.IsMulo(__instance) && __instance.GetPlayer.Speaker != null)
                MuloRaid.SilentSpeakers.Add(__instance.GetPlayer.Speaker);
        }

    }

    [HarmonyPatch(typeof(BotOwner), nameof(BotOwner.method_10))]
    internal static class MuloActiveClockPatch
    {
        private static void Postfix(BotOwner __instance)
        {
            if (MuloRaid.IsMulo(__instance) && __instance.BotState == EBotState.Active)
                MuloRaid.MarkActivated();
        }
    }

    [HarmonyPatch(typeof(BotsGroup), nameof(BotsGroup.IsPlayerEnemy))]
    internal static class PlayerHostilityPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(BotsGroup __instance, IPlayer player, ref bool __result)
        {
            if (MuloRaid.BlocksBotHostility(__instance, player))
                __result = false;
            else if (MuloRaid.IsMuloGroup(__instance) && player != null && !player.IsAI)
                __result = true;
        }
    }

    [HarmonyPatch(typeof(BotsGroup), nameof(BotsGroup.AddEnemy))]
    internal static class BotNeutralityPatch
    {
        private static bool Prefix(BotsGroup __instance, IPlayer person, ref bool __result)
        {
            if (!MuloRaid.BlocksBotHostility(__instance, person))
                return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(ShootData), nameof(ShootData.Shoot))]
    internal static class AmbushFirePatch
    {
        private static bool Prefix(ShootData __instance, ref bool __result)
        {
            var bot = __instance._owner;
            if (!MuloRaid.IsMulo(bot))
                return true;
            if (MuloRaid.Encounters.TryGetValue(bot, out var encounter) && encounter.CanFire
                && bot.Memory.GoalEnemy != null && !bot.Memory.GoalEnemy.Person.IsAI)
                return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class SilentMovementPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Player), nameof(Player.PlayStepSound));
            yield return AccessTools.Method(typeof(Player), nameof(Player.DefaultPlay));
            yield return AccessTools.Method(typeof(Player), nameof(Player.PlayTurnSound));
            yield return AccessTools.Method(typeof(Player), nameof(Player.PlayGroundedSound));
            yield return AccessTools.Method(typeof(Player), nameof(Player.UpdateBreathStatus));
        }

        private static bool Prefix(Player __instance) => !MuloRaid.IsMulo(__instance);
    }

    [HarmonyPatch]
    internal static class SilentVoicePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(BaseSpeaker), nameof(BaseSpeaker.Play));
            yield return AccessTools.Method(typeof(BaseSpeaker), nameof(BaseSpeaker.PlayDirect));
            yield return AccessTools.Method(typeof(BaseSpeaker), nameof(BaseSpeaker.PlayExternal));
        }

        private static bool Prefix(BaseSpeaker __instance) => !MuloRaid.SilentSpeakers.Contains(__instance)
            || MuloVoice.IsRequested(__instance);
    }

    [HarmonyPatch(typeof(Player), nameof(Player.CalculateMovementVolumeDefaultMultiplier))]
    internal static class SilentMovementVolumePatch
    {
        private static bool Prefix(Player __instance, ref float __result)
        {
            if (!MuloRaid.IsMulo(__instance))
                return true;
            __result = 0f;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class SilentGearPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            return AccessTools.GetDeclaredMethods(typeof(Player)).Where(method => method.Name == nameof(Player.PlayGearSound));
        }

        private static bool Prefix(Player __instance) => !MuloRaid.IsMulo(__instance);
    }

    [HarmonyPatch(typeof(MovementContext), nameof(MovementContext.DirectApplyMotion))]
    internal static class MovementSpeedPatch
    {
        private static void Prefix(Player ____player, ref Vector3 motion)
        {
            if (!MuloRaid.IsMulo(____player))
                return;
            motion.x *= 1.3f;
            motion.z *= 1.3f;
        }
    }
}

