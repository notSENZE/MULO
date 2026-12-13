using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Game.Spawning;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

namespace Senze.Mulo.Client
{
    internal static class MuloSpawn
    {
        private static List<ISpawnPoint> _points;
        private static float _nextAttempt;
        private static bool _waitingLogged;

        public static void Reset()
        {
            _points = null;
            _nextAttempt = 0f;
            _waitingLogged = false;
        }

        public static ISpawnPoint Select(BotSpawner spawner, BotCreationData data)
        {
            if (Time.time < _nextAttempt)
                return null;
            _nextAttempt = Time.time + 5f;
            var world = Singleton<GameWorld>.Instance;
            var player = world?.MainPlayer;
            if (player == null || MuloRaid.Config == null)
                return null;
            var settings = MuloRaid.Config.Maps.FirstOrDefault(entry =>
                string.Equals(entry.Key, world.LocationId, StringComparison.OrdinalIgnoreCase)).Value;
            if (settings == null)
                return null;
            if (_points == null)
                _points = SpawnPointsCollection.CreateFromScene().Where(point => point.CorePointId > 0 && !point.IsSnipeZone).ToList();
            if (!NavMesh.SamplePosition(player.Position, out var playerNav, 3f, NavMesh.AllAreas))
                return null;

            var candidates = _points.Where(point =>
            {
                var offset = point.Position - player.Position;
                offset.y = 0f;
                return offset.magnitude >= settings.SpawnMinDistance && offset.magnitude <= settings.SpawnMaxDistance;
            }).OrderBy(point =>
            {
                var offset = point.Position - player.Position;
                offset.y = 0f;
                return Mathf.Abs(offset.magnitude - 180f);
            }).ToList();
            foreach (var point in candidates)
            {
                if (point.SpawnBlocked || !spawner._spawnSystem.IsValidSpawn(point, data, Time.time))
                    continue;
                if (!NavMesh.SamplePosition(point.Position, out var spawnNav, 1f, NavMesh.AllAreas))
                    continue;
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(spawnNav.position, playerNav.position, NavMesh.AllAreas, path)
                    || path.status != NavMeshPathStatus.PathComplete)
                    continue;
                var eyes = player.Position + Vector3.up * 1.6f;
                if (!Physics.Linecast(eyes, point.Position + Vector3.up * 1.6f, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore)
                    || !Physics.Linecast(eyes, point.Position + Vector3.up * 0.6f, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore))
                    continue;
                Plugin.LogEncounter("Mulo relative spawn selected: distance=" + Vector3.Distance(point.Position, player.Position)
                    + ", point=" + point.Id + ".");
                return point;
            }
            if (!_waitingLogged)
            {
                _waitingLogged = true;
                Plugin.LogEncounter("Mulo spawn waiting: no hidden, connected spawn point in configured distance band.");
            }
            return null;
        }
    }

    [HarmonyPatch(typeof(BotBossSpawn), nameof(BotBossSpawn.TrySpawn))]
    internal static class MuloRelativeSpawnPatch
    {
        private static bool Prefix(BotBossSpawn __instance, BossLocationSpawn wave, BotSpawnParams spawnParams,
            int followersCount, BotCreationData creationData, ref bool __result)
        {
            if ((int)wave.BossType != MuloIdentity.SpawnType)
                return true;
            __result = false;
            var spawner = __instance._spawner;
            if (creationData.SpawnStopped || !spawner.IsProfilesLoaded)
                return false;
            var point = MuloSpawn.Select(spawner, creationData);
            var zone = point == null ? null : spawner.GetClosestZone(point.Position, out _);
            if (point == null || zone == null)
                return false;
            if (spawner.BotGame.BotsController.ZonesLeaveController.IsZoneBlockFor(zone, wave.BossType))
                return false;
            __instance._lastTimeSpawnedBoss = Time.time;
            __instance._lastBossSpan = wave.BossType;
            __instance._lastZone = zone;
            __instance.SpawnBossAndFollowers(creationData, wave, spawnParams, followersCount, zone,
                new List<ISpawnPoint> { point }).HandleExceptions();
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(ShootData), nameof(ShootData.ShootDoneWeapon))]
    internal static class MuloShotPatch
    {
        private static void Postfix(ShootData __instance)
        {
            if (MuloRaid.IsMulo(__instance._owner)
                && MuloRaid.Encounters.TryGetValue(__instance._owner, out var encounter))
                encounter.RecordShot();
        }
    }

}
