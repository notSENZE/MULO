using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.SynchronizableObjects;
using UnityEngine;

namespace Senze.Mulo.Client
{
    internal sealed class MuloTraps
    {
        private readonly BotOwner _owner;
        private readonly MuloTrapPolicy _policy = new MuloTrapPolicy();
        private readonly HashSet<int> _attempted = new HashSet<int>();
        private readonly HashSet<string> _confirmed = new HashSet<string>();
        private GlobalEventDispatcher _dispatcher;
        private AIMinePoint _selected;
        private AIMinePoint _pending;
        private float _pendingUntil;
        private float _nextDiagnostic;
        private bool _supplyLogged;
        public int Planted => _policy.Planted;

        public MuloTraps(BotOwner owner) { _owner = owner; }

        public void Tick()
        {
            if (!_supplyLogged)
            {
                _supplyLogged = true;
                var count = _owner.GetPlayer.InventoryController.Inventory.GetPlayerItems(EPlayerItems.Equipment)
                    .OfType<ThrowWeap>().Count(grenade => grenade.ThrowType == ThrowWeapType.frag_grenade);
                Plugin.LogEncounter("Mulo trap fragmentation inventory available: " + count + ".");
                var supply = _owner.GetPlayer.InventoryController.Inventory.GetPlayerItems(EPlayerItems.Equipment)
                    .OfType<ThrowWeap>().Where(grenade => grenade.ThrowType == ThrowWeapType.frag_grenade)
                    .GroupBy(grenade => grenade.TemplateId)
                    .Select(group => group.Key + "=" + group.Count());
                Plugin.LogEncounter("Mulo fragmentation inventory by template: " + string.Join(", ", supply) + ".");
            }
            if (_dispatcher == null && Singleton<GlobalEventDispatcher>.Instantiated)
            {
                _dispatcher = Singleton<GlobalEventDispatcher>.Instance;
                _dispatcher.OnPlantTripwire += OnPlanted;
            }
            if (_pending == null) return;
            _owner.MinesData.ManualUpdate();
            if (Time.time < _pendingUntil) return;
            Plugin.LogEncounter("Mulo trap confirmation timed out: point=" + _pending.Id + ".");
            _pending = null;
            _policy.Failed(Time.time);
        }

        public bool CanPlan(bool warned, bool threatened, bool firingOpportunity, float distance, bool relocating)
        {
            return _dispatcher != null && _pending == null
                && _policy.CanPlan(Time.time, warned, threatened, firingOpportunity, distance, relocating);
        }

        public bool TryPlan(Vector3 player, MuloNavigation navigation, out Vector3[] route)
        {
            route = null;
            var mines = _owner.MinesData;
            if (!mines.GetFirstFragGrenade(out var grenade))
            {
                Diagnose("no fragmentation grenade available");
                _policy.Failed(Time.time);
                return false;
            }
            mines.CacheAllInRadius(player, 55f);
            navigation.BeginSelection();
            foreach (var point in mines._placedMinesInfo.Where(point => point != null).OrderBy(point => (point.Position - _owner.Position).sqrMagnitude))
            {
                if (point == null || mines.IsPlanted(point) || _attempted.Contains(point.Id)) continue;
                var distance = MuloNavigation.DistanceXZ(point.Position, player);
                if (distance < Mathf.Max(20f, point.HaveSafeRadius ? point.SafeRad : 0f) || distance > 55f
                    || Vector3.Distance(point.Position, _owner.Position) > 25f) continue;
                var ends = point.GetSidePoints();
                if (!TripwireSynchronizableObject.ValidateTripwirePosition(_owner.Position, ends.Item1, ends.Item2, true, false, true)) continue;
                if (!navigation.TryRoute(point.Position, player, out route))
                {
                    if (navigation.BudgetExhausted) break;
                    continue;
                }
                _selected = point;
                mines.SetActive(point);
                Plugin.LogEncounter("Mulo trap point selected: point=" + point.Id + ", playerDistance=" + distance
                    + ", travel=" + Vector3.Distance(point.Position, _owner.Position) + ", planted=" + Planted + ".");
                return true;
            }
            _policy.Failed(Time.time);
            Diagnose("no reachable native Partisan point within the distance band");
            return false;
        }

        public bool AtPoint => _selected != null && Vector3.Distance(_owner.Position, _selected.Position) < 1.5f;

        public void Begin(MuloOrder order)
        {
            if (!AtPoint || _pending != null || !_owner.MinesData.GetFirstFragGrenade(out var grenade))
            {
                order.Result = MuloOrderResult.NoShot;
                return;
            }
            _pending = _selected;
            _pendingUntil = Time.time + 20f;
            _attempted.Add(_selected.Id);
            Plugin.LogEncounter("Mulo trap planting started: point=" + _selected.Id + ", grenade=" + grenade.Id + ".");
            new PlantMineNode(_owner).UpdateNodeByBrain(null);
        }

        public void UpdatePlant(MuloOrder order)
        {
            if (_pending == null)
                order.Result = MuloOrderResult.Finished;
            else if (Time.time >= order.Until)
                order.Result = MuloOrderResult.NoShot;
        }

        public void EndApproach()
        {
            if (_selected == null) return;
            _selected = null;
            if (!_owner.MinesData.Planting) _owner.MinesData.SetActive(null);
            if (_pending == null) _policy.Failed(Time.time);
        }

        private void OnPlanted(TripwireSynchronizableObject tripwire, Vector3 position)
        {
            if (tripwire == null || tripwire.PlacerPlayerId.ToString() != _owner.GetPlayer.ProfileId
                || !_confirmed.Add(tripwire.GrenadeItemId.ToString())) return;
            _selected = null;
            _policy.Confirmed(Time.time);
            _pending = null;
            Plugin.LogEncounter("Mulo trap confirmed: planted=" + Planted + "/10, position=" + position + ".");
        }

        private void Diagnose(string reason)
        {
            if (Time.time < _nextDiagnostic) return;
            _nextDiagnostic = Time.time + 30f;
            Plugin.LogEncounter("Mulo trap deferred: " + reason + ".");
        }

        public void Dispose()
        {
            if (_dispatcher != null) _dispatcher.OnPlantTripwire -= OnPlanted;
        }
    }
}
