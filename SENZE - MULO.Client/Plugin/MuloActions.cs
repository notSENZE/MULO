using DrakiaXYZ.BigBrain.Brains;
using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace Senze.Mulo.Client
{
    public enum MuloOrderKind { Move, Observe, Prepare, Fire, Recover, Smoke, Plant, Heal }
    public enum MuloOrderResult { Running, Arrived, Blocked, Interrupted, TargetMoved, Ready, NoShot, Finished }

    public sealed class MuloOrder : CustomLayer.ActionData
    {
        private float _lostFireOpportunityAt = -1f;
        public MuloOrderKind Kind;
        public MuloOrderResult Result;
        public string Reason;
        public Vector3 Reference;
        public Vector3[] Route;
        public float Until;
        public int Shots;
        public bool Defensive;
        public bool CheckingPursuer;
        public bool Retreating;
        public bool CommittedRetreat;
        public bool Evading;
        public bool ShelteredTransit;
        public bool HoldingCover;
        public bool CheckingSightline;
        public bool CoverDestination;
        public bool PlantDestination;
        public bool Pursuing;
        public bool AllowPursuitReplan;
        public float PursuitReplanAt;
        public float PursuitProgress;

        public bool TargetChangeRequiresReplan(bool targetMoved, bool tooClose, bool doorInteracting)
        {
            if (CommittedRetreat && Kind == MuloOrderKind.Move) return false;
            if (Kind == MuloOrderKind.Recover || Kind == MuloOrderKind.Fire || Kind == MuloOrderKind.Smoke || HoldingCover) return false;
            if (tooClose && !(Kind == MuloOrderKind.Move && (Retreating || Evading))) return true;
            return targetMoved && (Kind == MuloOrderKind.Observe || (Kind == MuloOrderKind.Move && !doorInteracting && (!Pursuing || AllowPursuitReplan)));
        }

        public bool ShouldRelocateAfterShotLoss(float now, bool shotAvailable)
        {
            if (shotAvailable || Shots == 0)
            {
                _lostFireOpportunityAt = -1f;
                return false;
            }
            if (_lostFireOpportunityAt < 0f) _lostFireOpportunityAt = now;
            return now - _lostFireOpportunityAt >= 0.75f;
        }

        public bool ThreatRequiresReplan(bool underFire, bool visibleTarget, bool defensiveReady)
        {
            if (Kind == MuloOrderKind.Plant) return underFire;
            if (Kind == MuloOrderKind.Move || Kind == MuloOrderKind.Observe || Kind == MuloOrderKind.Recover)
            {
                if (HoldingCover) return visibleTarget && defensiveReady;
                if (visibleTarget && defensiveReady) return true;
                if (underFire && !defensiveReady && (Kind == MuloOrderKind.Observe || (Kind == MuloOrderKind.Move && !Evading))) return true;
            }
            return false;
        }

        public static bool PreparationAllowed(bool regularReady, bool defensiveReady, bool relocating, bool tooClose)
        {
            return defensiveReady || (regularReady && (!relocating || tooClose));
        }
    }

    public sealed class MuloMoveAction : CustomLogic
    {
        private MuloOrder _order;
        private GoToSomePoint _driver;
        private MuloMoveProgress _progress;
        private int _leg;
        private float _pursuitStartRemaining;
        public MuloMoveAction(BotOwner owner) : base(owner) { }
        public override void Start()
        {
            _order = null;
            Plugin.LogEncounter("Mulo action lifecycle: Move.Start");
        }

        public override void Update(CustomLayer.ActionData data)
        {
            if (!(data is MuloOrder order) || order.Kind != MuloOrderKind.Move || order.Result != MuloOrderResult.Running)
                return;
            if (_order != order)
            {
                _order = order;
                _leg = 0;
                _pursuitStartRemaining = float.NaN;
                if (_driver == null) _driver = new GoToSomePoint(BotOwner);
                BotOwner.ShootData.EndShoot();
                BotOwner.BotLay.IsLay = false;
                if (!BeginLeg()) return;
                Plugin.LogEncounter("Mulo move begin: " + order.Reason + ", legs=" + order.Route.Length + ".");
            }
            _driver.DoorOpen();
            var encounter = MuloRaid.Encounters[BotOwner];
            if (encounter.ConsumeDoorRouteRefresh() && !BeginLeg()) return;
            var position = BotOwner.Position;
            var remaining = float.NaN;
            var interacting = BotOwner.DoorOpener.Interacting || BotOwner.Mover.CurrentState == EBotMoverState.NearDoor;
            var path = interacting ? null : BotOwner.Mover.ActualPathController.CurPath;
            if (path != null && path.CurIndex >= 0 && path.CurIndex < path.Length)
            {
                var point = position;
                remaining = 0f;
                for (var index = path.CurIndex; index < path.Length; index++)
                {
                    var next = path.GetPoint(index);
                    remaining += Vector3.Distance(point, next);
                    point = next;
                }
            }
            if (order.Pursuing && !float.IsNaN(remaining))
            {
                if (float.IsNaN(_pursuitStartRemaining)) _pursuitStartRemaining = remaining;
                order.PursuitProgress = Mathf.Max(order.PursuitProgress, _pursuitStartRemaining - remaining);
            }
            var result = _progress.Update(Time.time, position.x, position.y, position.z, interacting, remaining);
            if (result == MuloMoveResult.Arrived)
            {
                _leg++;
                if (_leg == order.Route.Length)
                {
                    order.Result = MuloOrderResult.Arrived;
                    BotOwner.StopMove();
                    return;
                }
                if (!BeginLeg()) return;
            }
            else if (result == MuloMoveResult.Blocked)
            {
                order.Result = MuloOrderResult.Blocked;
                BotOwner.StopMove();
                return;
            }
            if (!interacting)
            {
                BotOwner.SetPose(1f);
                BotOwner.SetTargetMoveSpeed(1f);
                BotOwner.Sprint(encounter.ShouldSprint);
                if (path != null && path.CurIndex >= 0 && path.CurIndex < path.Length)
                    BotOwner.Steering.LookToPoint(path.GetPoint(path.CurIndex) + Vector3.up);
            }
        }

        private bool BeginLeg()
        {
            var goal = _order.Route[_leg];
            var position = BotOwner.Position;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(position, goal, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
            {
                _order.Result = MuloOrderResult.Blocked;
                _order.Reason += "; committed NavMesh path unavailable";
                BotOwner.StopMove();
                return false;
            }
            var start = position;
            var reference = _order.Reference;
            var minimum = Mathf.Min(20f, MuloNavigation.DistanceXZ(start, reference));
            foreach (var corner in path.corners)
            {
                if (!MuloNavigation.SegmentAllowed(start, corner, reference, minimum, _order.ShelteredTransit))
                {
                    _order.Result = MuloOrderResult.Blocked;
                    _order.Reason += "; committed path violates distance constraint";
                    BotOwner.StopMove();
                    return false;
                }
                start = corner;
            }
            var arrival = Mathf.Max((_order.CoverDestination || _order.Pursuing || _order.PlantDestination) ? 0.3f : 1.5f, BotOwner.Settings.FileSettings.Move.REACH_DIST);
            _progress = new MuloMoveProgress(Time.time, position.x, position.z, goal.x, goal.y, goal.z,
                arrival);
            BotOwner.Mover.GoToByWay(path.corners, arrival);
            MuloRaid.Encounters[BotOwner].RecordRouteCommit();
            return true;
        }

        public override void Stop()
        {
            if (_order != null)
            {
                if (_order.Result == MuloOrderResult.Running) _order.Result = MuloOrderResult.Interrupted;
                Plugin.LogEncounter("Mulo move end: " + _order.Result + ".");
            }
            BotOwner.StopMove();
            BotOwner.Sprint(false);
        }
    }

    public sealed class MuloObserveAction : CustomLogic
    {
        private MuloOrder _order;
        public MuloObserveAction(BotOwner owner) : base(owner) { }
        public override void Start()
        {
            _order = null;
            Plugin.LogEncounter("Mulo action lifecycle: Observe.Start");
        }
        public override void Update(CustomLayer.ActionData data)
        {
            if (!(data is MuloOrder order) || (order.Kind != MuloOrderKind.Observe && order.Kind != MuloOrderKind.Recover)
                || order.Result != MuloOrderResult.Running)
                return;
            if (_order != order)
            {
                _order = order;
                BotOwner.StopMove();
                BotOwner.Sprint(false);
                BotOwner.ShootData.EndShoot();
            }
            BotOwner.Steering.LookToPoint(order.Reference + Vector3.up * 1.6f);
            if (Time.time >= order.Until) order.Result = MuloOrderResult.Finished;
        }
        public override void Stop()
        {
            Plugin.LogEncounter("Mulo action lifecycle: Observe.Stop; result=" + _order?.Result);
            if (_order != null && _order.Result == MuloOrderResult.Running)
                _order.Result = MuloOrderResult.Interrupted;
        }
    }

    public sealed class MuloPrepareAction : CustomLogic
    {
        private MuloOrder _order;
        private AimingToGoalTarget _aiming;
        private float _lastVisible;
        public MuloPrepareAction(BotOwner owner) : base(owner) { }
        public override void Start()
        {
            _order = null;
            Plugin.LogEncounter("Mulo action lifecycle: Prepare.Start");
        }
        public override void Update(CustomLayer.ActionData data)
        {
            if (!(data is MuloOrder order) || order.Kind != MuloOrderKind.Prepare || order.Result != MuloOrderResult.Running)
                return;
            if (_order != order)
            {
                _order = order;
                _lastVisible = Time.time;
                if (_aiming == null) _aiming = new AimingToGoalTarget(BotOwner);
                BotOwner.StopMove();
                BotOwner.Sprint(false);
                if (BotOwner.WeaponManager.IsMelee) BotOwner.WeaponManager.Selector.ChangeToMain();
                Plugin.LogEncounter("Mulo prepare begin: " + order.Reason + ".");
            }
            BotOwner.ShootData.EndShoot();
            var encounter = MuloRaid.Encounters[BotOwner];
            var enemy = BotOwner.Memory.GoalEnemy;
            if (encounter.VisibleTarget)
            {
                _lastVisible = Time.time;
                var part = enemy.GetPartToShoot();
                BotOwner.ShootFromPlace.CheckTarget(part);
                if (BotOwner.BotLay.IsLay && !BotOwner.ShootFromPlace.CanShootLay) BotOwner.BotLay.IsLay = false;
                BotOwner.SetPose(BotOwner.ShootFromPlace.CanShootSit ? 0f : 1f);
                BotOwner.Steering.LookToPoint(part);
                _aiming.FindPointToShoot(part);
                if (encounter.ShotAvailable && BotOwner.AimingManager.CurrentAiming.IsReady)
                {
                    order.Result = MuloOrderResult.Ready;
                    return;
                }
            }
            else
            {
                BotOwner.Steering.LookToPoint(order.Reference + Vector3.up * 1.6f);
                if (order.CheckingPursuer)
                {
                    var direction = order.Reference - BotOwner.Position;
                    direction.y = 0f;
                    var look = BotOwner.GetPlayer.LookDirection;
                    look.y = 0f;
                    if (Vector3.Angle(look, direction) > 20f) _lastVisible = Time.time;
                }
                if (Time.time - _lastVisible >= 0.75f)
                {
                    order.Reason += "; lost native visibility";
                    order.Result = MuloOrderResult.NoShot;
                    return;
                }
            }
            if (Time.time >= order.Until) order.Result = MuloOrderResult.NoShot;
        }
        public override void Stop()
        {
            var status = MuloRaid.Encounters.TryGetValue(BotOwner, out var encounter) ? encounter.FiringStatus : "encounter disposed";
            Plugin.LogEncounter("Mulo action lifecycle: Prepare.Stop; result=" + _order?.Result
                + "; " + status);
            BotOwner.ShootData.EndShoot();
            if (_order != null && _order.Result == MuloOrderResult.Running) _order.Result = MuloOrderResult.Interrupted;
        }
    }

    public sealed class MuloFireAction : CustomLogic
    {
        private MuloOrder _order;
        private AimingToGoalTarget _aiming;
        public MuloFireAction(BotOwner owner) : base(owner) { }
        public override void Start()
        {
            _order = null;
            Plugin.LogEncounter("Mulo action lifecycle: Fire.Start");
        }
        public override void Update(CustomLayer.ActionData data)
        {
            if (!(data is MuloOrder order) || order.Kind != MuloOrderKind.Fire || order.Result != MuloOrderResult.Running)
                return;
            if (_order != order)
            {
                _order = order;
                if (_aiming == null) _aiming = new AimingToGoalTarget(BotOwner);
                BotOwner.StopMove();
                BotOwner.Sprint(false);
                Plugin.LogEncounter("Mulo fire begin: defensive=" + order.Defensive + ".");
            }
            if (Time.time >= order.Until || order.Shots >= MuloEncounterTiming.MaximumBurstShots)
            {
                BotOwner.ShootData.EndShoot();
                order.Result = MuloOrderResult.Finished;
                return;
            }
            var encounter = MuloRaid.Encounters[BotOwner];
            if (order.ShouldRelocateAfterShotLoss(Time.time, encounter.ShotAvailable))
            {
                BotOwner.ShootData.EndShoot();
                order.Reason += "; lost native firing opportunity";
                order.Result = MuloOrderResult.Finished;
                return;
            }
            if (encounter.CanFire) _aiming.UpdateNodeByBrain(null);
            else BotOwner.ShootData.EndShoot();
        }
        public override void Stop()
        {
            Plugin.LogEncounter("Mulo action lifecycle: Fire.Stop; result=" + _order?.Result);
            BotOwner.ShootData.EndShoot();
            if (_order != null && _order.Result == MuloOrderResult.Running) _order.Result = MuloOrderResult.Interrupted;
        }
    }
}
