using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Senze.Mulo.Client
{
    internal static class MuloRaid
    {
        public static MuloConfig Config { get; set; }
        public static bool VoicePlayed { get; set; }
        public static MuloEncounterTiming Timing { get; private set; }
        public static float RaidStartedAt { get; set; } = -1f;

        public static void MarkActivated()
        {
            if (Timing != null)
                return;
            Timing = new MuloEncounterTiming(Time.time,
                Random.Range((float)MuloEncounterSettings.ProtectionMinSeconds, MuloEncounterSettings.ProtectionMaxSeconds),
                Random.Range((float)MuloEncounterSettings.FirstAttackMinSeconds, MuloEncounterSettings.FirstAttackMaxSeconds));
            Plugin.LogEncounter("Mulo actual activation: protectedUntil=" + Timing.ProtectedUntil
                + ", firstAttackAt=" + Timing.NextAttackAt + ", raidElapsed="
                + (RaidStartedAt < 0f ? -1f : Time.time - RaidStartedAt) + ".");
        }
        public static HashSet<BaseSpeaker> SilentSpeakers { get; } = new HashSet<BaseSpeaker>();
        public static Dictionary<BotOwner, MuloEncounter> Encounters { get; } = new Dictionary<BotOwner, MuloEncounter>();

        public static bool IsMulo(Player player)
        {
            return player?.Profile?.Info?.Settings != null && (int)player.Profile.Info.Settings.Role == MuloIdentity.SpawnType;
        }

        public static bool IsMulo(BotOwner bot)
        {
            return bot?.Profile?.Info?.Settings != null && (int)bot.Profile.Info.Settings.Role == MuloIdentity.SpawnType;
        }

        public static bool IsMuloGroup(BotsGroup group)
        {
            return group != null && (int)group.InitialBotType == MuloIdentity.SpawnType;
        }

        public static bool BlocksBotHostility(BotsGroup group, IPlayer player)
        {
            if (group == null || player == null || !player.IsAI)
                return false;
            return IsMuloGroup(group) || (int)player.Profile.Info.Settings.Role == MuloIdentity.SpawnType;
        }

        public static void Reset()
        {
            MuloSmokeVisual.Clear();
            VoicePlayed = false;
            MuloVoice.ResetRaid();
            Timing = null;
            RaidStartedAt = -1f;
            MuloSpawn.Reset();
            SilentSpeakers.Clear();
            Encounters.Clear();
        }
    }
}


