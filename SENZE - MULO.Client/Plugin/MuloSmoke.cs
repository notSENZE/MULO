using System.Linq;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;
using UnityEngine.AI;

namespace Senze.Mulo.Client
{
    internal sealed class MuloSmoke
    {
        private readonly BotOwner _owner;
        private readonly MuloSmokePolicy _policy = new MuloSmokePolicy();
        private BotGrenadeController _grenades;
        private MuloOrder _observationOrder;
        private bool _throwStarted;
        private bool _inventoryLogged;
        private float _nextEmergencyDiagnostic;
        private int _observationThrows;
        private float _nextObservationDiagnostic;
        private Vector3 _emergencyStartPosition;
        private readonly MuloSmokeWall _wall = new MuloSmokeWall();
        private Vector3 _lastCloudPosition;
        public bool RetreatSequencePending => _policy.EmergencyPending || _wall.Active(Time.time);

        public MuloSmoke(BotOwner owner) { _owner = owner; }

        private ThrowWeap FindGrenade()
        {
            return _owner.GetPlayer.InventoryController.Inventory.GetPlayerItems(EPlayerItems.Equipment)
                .OfType<ThrowWeap>().FirstOrDefault(item => item.TemplateId == MuloSmokePolicy.TemplateId);
        }

        public bool CanObserve(float now, bool stationary, float distance, bool threatened, bool alreadyAttacked)
        {
            return _policy.CanObserve(now, stationary, distance, threatened, alreadyAttacked)
                && _owner.WeaponManager.IsWeaponReady && !_owner.WeaponManager.Reload.Reloading && FindGrenade() != null;
        }

        public void LogObservationConditions(float now, bool qualified, float stationarySeconds, float stationaryMinimum,
            float distance, bool threatened, bool alreadyAttacked, bool relocating, bool withdrawing, MuloOrder current)
        {
            if (now < _nextObservationDiagnostic) return;
            _nextObservationDiagnostic = now + 15f;
            Plugin.LogEncounter("Mulo observation conditions: used=" + _policy.ObservationUsed
                + ", attempts=" + _policy.ObservationAttempts + ", retryWait=" + _policy.ObservationRetryWait(now)
                + ", stationaryQualified=" + qualified + ", stationarySeconds=" + stationarySeconds
                + ", stationaryMinimum=" + stationaryMinimum + ", distance=" + distance
                + ", inThrowBand=" + (distance >= 20f && distance <= 40f)
                + ", playerThreat=" + threatened + ", attackStartedOrCompleted=" + alreadyAttacked
                + ", relocating=" + relocating + ", withdrawing=" + withdrawing
                + ", weaponReady=" + _owner.WeaponManager.IsWeaponReady
                + ", reloading=" + _owner.WeaponManager.Reload.Reloading + ", grenadeAvailable=" + (FindGrenade() != null)
                + ", order=" + current?.Kind + ", result=" + current?.Result + ", reason=" + current?.Reason + ".");
        }

        public void BeginObservation(MuloOrder order)
        {
            _policy.ObservationAttempted(Time.time);
            _observationOrder = order;
            _throwStarted = false;
            if (_grenades == null)
            {
                _grenades = _owner.WeaponManager.Grenades;
            }
            var grenade = FindGrenade();
            if (grenade == null) { order.Result = MuloOrderResult.NoShot; return; }
            _grenades.SetThrowParams(grenade);
            if (!_grenades.CanThrowGrenade(order.Reference))
            {
                order.Result = MuloOrderResult.NoShot;
                Plugin.LogEncounter("Mulo observation smoke skipped: native throw trajectory unavailable.");
                return;
            }
            _grenades.AIGreanageThrowData.GrenadeType = ThrowWeapType.smoke_grenade;
        }

        public void UpdateObservation(MuloOrder order)
        {
            if (order != _observationOrder || order.Result != MuloOrderResult.Running) return;
            if (_policy.ObservationSettled(_throwStarted, _grenades.ThrowindNow) || Time.time >= order.Until)
            {
                order.Result = _policy.ObservationUsed ? MuloOrderResult.Finished : MuloOrderResult.NoShot;
                Plugin.LogEncounter("Mulo observation hands settled: confirmed=" + _policy.ObservationUsed
                    + ", remaining=" + GrenadeCount() + ".");
                return;
            }
            if (_policy.ObservationUsed)
            {
                _grenades.CheckPeriodTime();
                return;
            }
            if (_policy.ShouldDriveObservation(_throwStarted, _grenades.ThrowindNow)) _grenades.DoThrow();
            if (_grenades.ThrowindNow) _throwStarted = true;
        }

        public void StopObservation(MuloOrder order)
        {
            if (order == null || order != _observationOrder) return;
            if (_grenades.ThrowindNow && _grenades.AIGreanageThrowData != null) _grenades.EndAll();
            _grenades.SetDirty();
            if (order.Result == MuloOrderResult.Running) order.Result = MuloOrderResult.Interrupted;
            _observationOrder = null;
        }

        public void ConfirmObservationThrow(Grenade grenade)
        {
            if (grenade.ProfileId != _owner.GetPlayer.ProfileId || grenade.WeaponSource?.TemplateId != MuloSmokePolicy.TemplateId) return;
            _policy.ObservationCompleted();
            _observationThrows++;
            Plugin.LogEncounter("Mulo observation RDG-2B spawned: throws=" + _observationThrows
                + ", remaining=" + GrenadeCount() + ", raidElapsed=" + (Time.time - MuloRaid.RaidStartedAt) + ".");
        }

        private int GrenadeCount()
        {
            return _owner.GetPlayer.InventoryController.Inventory.GetPlayerItems(EPlayerItems.Equipment)
                .OfType<ThrowWeap>().Count(item => item.TemplateId == MuloSmokePolicy.TemplateId);
        }

        public void LogInventory()
        {
            if (!_inventoryLogged)
            {
                _inventoryLogged = true;
                var count = _owner.GetPlayer.InventoryController.Inventory.GetPlayerItems(EPlayerItems.Equipment)
                    .OfType<ThrowWeap>().Count(item => item.TemplateId == MuloSmokePolicy.TemplateId);
                Plugin.LogEncounter("Mulo RDG-2B inventory available: " + count + ".");
                var medkits = _owner.GetPlayer.InventoryController.Inventory.GetPlayerItems(EPlayerItems.Equipment)
                    .OfType<MedKit>().Count();
                Plugin.LogEncounter("Mulo native first-aid inventory available: medkits=" + medkits + ".");
            }
        }

        public void UpdateEmergency(bool threatened, bool evading, bool moving, Vector3 playerPosition)
        {
            if (_wall.Active(Time.time))
            {
                if (!evading) { _wall.Cancel(); return; }
                if (_wall.Ready(Time.time, moving, MuloNavigation.DistanceXZ(_owner.Position, _lastCloudPosition)))
                {
                    if (!EmitCloud(playerPosition)) { _wall.Cancel(); return; }
                    _wall.Emitted(Time.time);
                    Plugin.LogEncounter("Mulo retreat smoke wall: cloud=" + _wall.Clouds + "/4.");
                }
                return;
            }
            if (!_policy.CanEmergency(Time.time, threatened, evading))
            {
                if (_policy.EmergencyPending)
                    Plugin.LogEncounter("Mulo emergency smoke cancelled: threatened=" + threatened + ", evading=" + evading
                        + ", moving=" + moving + ", cooldown=" + _policy.EmergencyWait(Time.time) + ".");
                _policy.CancelEmergency();
                if (threatened && evading && Time.time >= _nextEmergencyDiagnostic)
                {
                    _nextEmergencyDiagnostic = Time.time + 10f;
                    Plugin.LogEncounter("Mulo emergency smoke held: uses=" + _policy.EmergencyUses
                        + ", wait=" + _policy.EmergencyWait(Time.time) + ".");
                }
                return;
            }
            if (!_policy.EmergencyPending)
            {
                if (!moving) return;
                var delay = Random.Range(1f, 2f);
                _emergencyStartPosition = _owner.Position;
                _policy.ArmEmergency(Time.time, delay);
                Plugin.LogEncounter("Mulo emergency smoke armed: delay=" + delay + ", after evasive movement began.");
            }
            if (!_policy.EmergencyReady(Time.time, moving,
                MuloNavigation.DistanceXZ(_owner.Position, _emergencyStartPosition))) return;
            if (!EmitCloud(playerPosition))
            {
                _policy.EmergencyFailed(Time.time);
                Plugin.LogEncounter("Mulo emergency smoke unavailable: RDG-2B emission pool missing.");
                return;
            }
            _policy.EmergencyCompleted(Time.time);
            _wall.Begin(Time.time);
            Plugin.LogEncounter("Mulo retreat smoke wall: cloud=1/4, uses=" + _policy.EmergencyUses
                + ", cooldown=8s for the entire wall; no inventory consumption.");
        }

        private bool EmitCloud(Vector3 playerPosition)
        {
            var effect = MuloSmokeVisual.Acquire();
            if (effect == null) return false;
            var direction = playerPosition - _owner.Position;
            direction.y = 0f;
            direction = direction.normalized;
            var position = _owner.Position + direction * 1.5f;
            if (Physics.Linecast(_owner.Position + Vector3.up * 0.4f, position + Vector3.up * 0.4f,
                LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore)) position = _owner.Position;
            if (NavMesh.SamplePosition(position, out var hit, 1f, NavMesh.AllAreas)) position = hit.position;
            MuloSmokeVisual.Start(effect, position + Vector3.up * 0.05f, direction);
            _lastCloudPosition = _owner.Position;
            return true;
        }

        public void Dispose()
        {
            StopObservation(_observationOrder);
        }
    }
}
