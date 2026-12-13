using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace Senze.Mulo.Client
{
    internal sealed class MuloEncounter
    {
        private readonly BotOwner _owner;
        private readonly IPlayer _target;
        private readonly MuloStationaryObservation _observation;
        private float _nextIndoorPreference;
        private readonly MuloNavigation _navigation;
        private readonly MuloPositionSearch _positionSearch = new MuloPositionSearch(72);
        private int _lastFrame = -1;
        private float _nextVoice;
        private float _nextPrepare;
        private bool _voiceRequested;
        private bool _withdraw;
        private bool _relocate;
        private bool _refreshPosition;
        private Vector3 _lastFirePosition;
        private Vector3 _blockedPosition;
        private float _blockedUntil;
        private Vector3 _lastTravelPosition;
        private Vector3 _travelDirection;
        private float _nextTrace;
        private Vector3 _tracePosition;
        private int _nativePathCalls;
        private NavMeshPathStatus? _nativePathResult;
        private bool _doorRouteRefresh;
        private int _routeCommits;
        private string _candidateRejection;
        private float _incomingFireUntil = -1f;
        private float _nextThreatTrace;
        private readonly MuloCoverHold _coverHold = new MuloCoverHold();
        private MuloCoverDecision _coverDecision;
        private float _nextCoverCheck;
        private bool _screened;
        private int _hitVersion;
        private readonly Queue<Vector3> _rejectedSightlines = new Queue<Vector3>();
        private Vector3 _rejectedReference;
        private Vector3 _motionPosition;
        private float _playerMovingUntil = -1f;
        private bool PlayerMoving => Time.time <= _playerMovingUntil;

        private MuloEncounterTiming Timing => MuloRaid.Timing;
        public MuloOrder Current { get; private set; }
        public MuloSmoke Smoke { get; }
        internal MuloTraps Traps { get; }
        public bool HasTarget => _target != null && _target.HealthController.IsAlive && _owner.HealthController.IsAlive;
        public float PlayerDistance => HasTarget ? Vector3.Distance(_owner.Position, _target.Position) : -1f;
        private float HorizontalDistance => MuloNavigation.DistanceXZ(_owner.Position, _target.Position);
        public bool ShouldSprint => Current?.Kind == MuloOrderKind.Move && Current.Result == MuloOrderResult.Running
            && !_owner.DoorOpener.NearDoor && (IncomingFire || Current.Evading
                || (Current.Pursuing && MuloPursuitRules.ShouldSprint(PlayerDistance, PlayerMoving)) || PlayerDistance > 60f
                || (Timing.Warned && !VisibleTarget && HorizontalDistance > 30f));
        public bool VisibleTarget => HasTarget && _owner.Memory.GoalEnemy != null
            && _owner.Memory.GoalEnemy.Person.ProfileId == _target.ProfileId && _owner.Memory.GoalEnemy.IsVisible;
        public bool ShotAvailable => VisibleTarget && _owner.Memory.GoalEnemy.CanShoot
            && _owner.WeaponManager.IsWeaponReady && _owner.WeaponManager.HaveBullets
            && !_owner.WeaponManager.Reload.Reloading && _owner.ShootData.CanShootByState;
        public bool CanFire => Current?.Kind == MuloOrderKind.Fire && Current.Result == MuloOrderResult.Running
            && Timing != null && Timing.AttackStarted && ShotAvailable;
        private bool _reactiveRetreat;
        private float _nextHeal;
        public bool HealingSafe => HasTarget && !IncomingFire && !VisibleTarget && PlayerDistance >= 25f
            && IsScreened(_owner.Position, _target.Position);
        private bool _counterfirePending;
        private Vector3 _retreatOrigin;
        private bool IncomingFire => Time.time <= _incomingFireUntil;
        private bool DefensiveThreat => Timing != null && IncomingFire && Timing.DefensiveReady(Time.time);
        private bool CanDefendNow => !_reactiveRetreat && VisibleTarget && DefensiveThreat && _owner.Memory.GoalEnemy.CanShoot
            && Time.time >= _nextPrepare;
        private bool CanPrepareNow => !_reactiveRetreat && VisibleTarget && Time.time >= _nextPrepare
            && (!IncomingFire || CanDefendNow)
            && MuloOrder.PreparationAllowed(Timing.ReadyToAttack(Time.time), CanDefendNow, _relocate, HorizontalDistance < 20f);
        public string FiringStatus => "visible=" + VisibleTarget + ", nativeCanShoot=" + _owner.Memory.GoalEnemy?.CanShoot
            + ", weaponReady=" + _owner.WeaponManager.IsWeaponReady + ", ammunition=" + _owner.WeaponManager.HaveBullets
            + ", reloading=" + _owner.WeaponManager.Reload.Reloading + ", shootState=" + _owner.ShootData.CanShootByState
            + ", aimReady=" + _owner.AimingManager.CurrentAiming.IsReady;

        public MuloEncounter(BotOwner owner)
        {
            _owner = owner;
            Smoke = new MuloSmoke(owner);
            Traps = new MuloTraps(owner);
            _target = Singleton<GameWorld>.Instance?.MainPlayer;
            _lastTravelPosition = _target?.Position ?? owner.Position;
            _tracePosition = owner.Position;
            _motionPosition = _lastTravelPosition;
            _observation = new MuloStationaryObservation(Time.time, _lastTravelPosition.x, _lastTravelPosition.y, _lastTravelPosition.z,
                Random.Range((float)MuloEncounterSettings.StationaryMinSeconds, MuloEncounterSettings.StationaryMaxSeconds));
            _navigation = new MuloNavigation(owner);
            owner.DoorOpener.OnEndInteract -= owner.Mover.method_13;
            owner.DoorOpener.OnEndInteract += OnDoorCompleted;
            owner.Memory.OnBulletNear += OnIncomingFire;
        }

        public void Tick()
        {
            if (_lastFrame == Time.frameCount || !HasTarget || Timing == null) return;
            _lastFrame = Time.frameCount;
            Smoke.LogInventory();
            Traps.Tick();
            Smoke.UpdateEmergency(IncomingFire, Current?.Kind == MuloOrderKind.Move
                && Current.Result == MuloOrderResult.Running && Current.Evading, _owner.Mover.IsMoving, _target.Position);
            _observation.Update(Time.time, _target.Position.x, _target.Position.y, _target.Position.z);
            Smoke.LogObservationConditions(Time.time, _observation.ApproachRequested, _observation.StationarySeconds,
                MuloEncounterSettings.StationaryMinSeconds, PlayerDistance, IncomingFire,
                Timing.CompletedAttacks > 0 || Timing.AttackStarted, _relocate, _withdraw, Current);
            if (MuloNavigation.DistanceXZ(_motionPosition, _target.Position) >= 0.3f)
            {
                _motionPosition = _target.Position;
                _playerMovingUntil = Time.time + 1f;
            }
            var travel = _target.Position - _lastTravelPosition;
            travel.y = 0f;
            if (travel.sqrMagnitude >= 9f)
            {
                _travelDirection = travel.normalized;
                _lastTravelPosition = _target.Position;
            }
            if (!_owner.WeaponManager.HaveBullets && !_owner.WeaponManager.Reload.Reloading)
                _owner.WeaponManager.Reload.TryReload();
            if (!Timing.Engaged && !Timing.Warned && HorizontalDistance >= 20f && PlayerDistance <= 23f)
                _voiceRequested = true;
            if (!Timing.Engaged && _voiceRequested && !MuloRaid.VoicePlayed && Time.time >= _nextVoice)
            {
                _nextVoice = Time.time + 5f;
                MuloVoice.TryPlay(_owner.GetPlayer);
            }
            if (!Timing.Engaged && MuloRaid.VoicePlayed && !Timing.Warned)
            {
                Timing.Warn(Time.time);
                _withdraw = true;
                _coverHold.End();
                if (Current != null && Current.Result == MuloOrderResult.Running && Current.Kind != MuloOrderKind.Smoke)
                    Current.Result = MuloOrderResult.TargetMoved;
                Plugin.LogEncounter("Mulo warning confirmed at " + PlayerDistance + " m.");
            }
            if (_reactiveRetreat && !Smoke.RetreatSequencePending && MuloRetreatRules.HasWithdrawn(
                MuloNavigation.DistanceXZ(_owner.Position, _retreatOrigin), IsScreened(_owner.Position, _target.Position)))
                CompleteReactiveRetreat();
            UpdateCover(false);
            if (Current != null && Current.Result == MuloOrderResult.Running)
            {
                if (Current.Kind == MuloOrderKind.Heal && !HealingSafe)
                    Current.Result = MuloOrderResult.Interrupted;
                var targetMoved = Vector3.Distance(Current.Reference, _target.Position) >= 12f;
                if (Current.Pursuing)
                    Current.AllowPursuitReplan = MuloPursuitRules.CanRetarget(Time.time, Current.PursuitReplanAt, Current.PursuitProgress);
                var doorInteracting = _owner.DoorOpener.Interacting || _owner.Mover.CurrentState == EBotMoverState.NearDoor;
                if (Current.TargetChangeRequiresReplan(targetMoved, HorizontalDistance < 20f && !CanPrepareNow, doorInteracting))
                    Current.Result = MuloOrderResult.TargetMoved;
                if (Current.ThreatRequiresReplan(IncomingFire, VisibleTarget, CanDefendNow))
                {
                    Current.Result = MuloOrderResult.Interrupted;
                    if (!VisibleTarget) _refreshPosition = true;
                }
                if (Current.Kind == MuloOrderKind.Recover && CanPrepareNow && Time.time >= _nextPrepare)
                    Current.Result = MuloOrderResult.Interrupted;
                if (_coverHold.Active && Current.Kind != MuloOrderKind.Fire && Current.Kind != MuloOrderKind.Move)
                {
                    if (_coverDecision != MuloCoverDecision.Hold && _coverDecision != MuloCoverDecision.Shoot)
                        Current.Result = MuloOrderResult.Interrupted;
                    else if (_coverDecision == MuloCoverDecision.Shoot && CanPrepareNow && Current.HoldingCover)
                        Current.Result = MuloOrderResult.Interrupted;
                }
                if ((Current.PlantDestination || Current.Kind == MuloOrderKind.Plant)
                    && (IncomingFire || HorizontalDistance < 20f || PlayerDistance > 65f || CanPrepareNow))
                    Current.Result = MuloOrderResult.Interrupted;
                if (Current.PlantDestination && Time.time >= Current.Until) Current.Result = MuloOrderResult.Blocked;
                if (Current.CheckingSightline && CanPrepareNow) Current.Result = MuloOrderResult.Interrupted;
            }
            if (Plugin.EncounterLogging && Time.time >= _nextTrace)
            {
                _nextTrace = Time.time + 5f;
                Plugin.LogEncounter("Mulo core: kind=" + Current?.Kind + ", result=" + Current?.Result
                    + ", reason=" + Current?.Reason + ", distance=" + PlayerDistance
                    + ", displacement=" + Vector3.Distance(_owner.Position, _tracePosition)
                    + ", visible=" + VisibleTarget + ", shot=" + ShotAvailable
                    + ", underFire=" + _owner.Memory.IsUnderFire + ", playerThreat=" + IncomingFire + ", relocate=" + _relocate
                    + ", cover=" + _coverDecision + ", screened=" + _screened + ", hits=" + _hitVersion
                    + ", cycles=" + Timing.CompletedAttacks + ", attackWait=" + Mathf.Max(0f, Timing.NextAttackAt - Time.time)
                    + ", moving=" + _owner.Mover.IsMoving + ", sprinting=" + _owner.Mover.Sprinting
                    + ", nativePathCalls=" + _nativePathCalls + ", nativePathResult=" + _nativePathResult
                    + ", engaged=" + Timing.Engaged + ", reactiveRetreat=" + _reactiveRetreat
                    + ", counterfirePending=" + _counterfirePending
                    + ", actualSprint=" + _owner.GetPlayer.MovementContext.IsSprintEnabled
                    + ", canSprint=" + _owner.GetPlayer.MovementContext.CanSprint
                    + ", nativeSpeed=" + _owner.GetPlayer.MovementContext.ActualLinearVelocity
                    + ", routeCommits=" + _routeCommits + ", pursuing=" + Current?.Pursuing
                    + ", pursuitProgress=" + Current?.PursuitProgress + ", playerMoving=" + PlayerMoving
                    + ", raidElapsed=" + (Time.time - MuloRaid.RaidStartedAt) + ".");
                _tracePosition = _owner.Position;
                _nativePathCalls = 0;
                _routeCommits = 0;
            }
        }

        public MuloOrder NextOrder()
        {
            Tick();
            var previous = Current;
            if (previous != null)
            {
                if (previous.Kind == MuloOrderKind.Heal) _nextHeal = Time.time + 5f;
                Plugin.LogEncounter("Mulo order result: " + previous.Kind + "=" + previous.Result + ", shots=" + previous.Shots + ".");
                if (previous.Result == MuloOrderResult.Blocked && previous.Route != null)
                {
                    _blockedPosition = previous.Route[previous.Route.Length - 1];
                    _blockedUntil = Time.time + 15f;
                }
                if (previous.Kind == MuloOrderKind.Smoke && previous.Result == MuloOrderResult.Finished
                    && !_relocate && !_withdraw && HorizontalDistance >= 20f && IsScreened(_owner.Position, _target.Position)) BeginCover();
                if (previous.CheckingSightline && previous.Result == MuloOrderResult.Finished && !VisibleTarget)
                    RejectSightline();
                if (previous.Kind == MuloOrderKind.Fire)
                {
                    _counterfirePending = false;
                    if (previous.Shots > 0)
                    {
                        Timing.FinishAttack(Time.time, Random.Range((float)MuloEncounterSettings.ReattackMinSeconds, MuloEncounterSettings.ReattackMaxSeconds));
                    }
                    else Timing.CancelUnfiredAttack(Time.time);
                    _lastFirePosition = _owner.Position;
                    _relocate = true;
                }
                if (previous.PlantDestination)
                {
                    if (previous.Result == MuloOrderResult.Arrived && Traps.AtPoint
                        && Traps.CanPlan(Timing.Warned || Timing.Engaged, IncomingFire, CanPrepareNow, HorizontalDistance, _relocate || _withdraw))
                        return SetOrder(MuloOrderKind.Plant, "native Partisan trap placement", 5f);
                    Traps.EndApproach();
                }
                if (previous.Kind == MuloOrderKind.Plant) Traps.EndApproach();
                if (!previous.PlantDestination && previous.Kind == MuloOrderKind.Move && previous.Result == MuloOrderResult.Arrived)
                {
                    _withdraw = false;
                    if (_relocate && Vector3.Distance(_owner.Position, _lastFirePosition) >= 10f) _relocate = false;
                    var screened = IsScreened(_owner.Position, _target.Position);
                    if (_reactiveRetreat && (screened || Vector3.Distance(_owner.Position, _retreatOrigin) >= 10f))
                    {
                        CompleteReactiveRetreat();
                    }
                    if (previous.CoverDestination && !screened)
                        Plugin.LogEncounter("Mulo cover arrival exposed: selected protection no longer present.");
                    if (!previous.Pursuing && !_relocate && HorizontalDistance >= 20f && (Timing.Warned || Timing.Engaged || IncomingFire)
                        && screened)
                        BeginCover();
                    else if (!_counterfirePending && !previous.Pursuing && !_relocate && HorizontalDistance >= 20f && !IncomingFire)
                    {
                        var scan = SetOrder(MuloOrderKind.Observe, "arrived; scanning player area", Timing.ReadyToAttack(Time.time) ? 1.5f : 3f);
                        scan.CheckingSightline = previous.Reason == "acquire sightline" || previous.Reason == "approach obscured target";
                        return scan;
                    }
                }
                if (previous.Kind == MuloOrderKind.Prepare)
                {
                    if (previous.Result != MuloOrderResult.Ready) _counterfirePending = false;
                    if (!_reactiveRetreat && previous.Result == MuloOrderResult.Ready && (!_coverHold.Active
                        || _coverDecision == MuloCoverDecision.Hold || _coverDecision == MuloCoverDecision.Shoot))
                    {
                        var defensive = Timing.TryStartDefensiveAttack(Time.time, DefensiveThreat && ShotAvailable);
                        if (defensive || Timing.TryStartAttack(Time.time, ShotAvailable && (!_relocate || HorizontalDistance < 20f)))
                        {
                            var fire = SetOrder(MuloOrderKind.Fire, "native firing opportunity", MuloEncounterTiming.MaximumBurstSeconds);
                            fire.Defensive = defensive;
                            return fire;
                        }
                        _nextPrepare = Time.time + 0.5f;
                    }
                    else
                    {
                        _nextPrepare = Time.time + 2f;
                        _refreshPosition = true;
                        if (_coverHold.Active && previous.Result == MuloOrderResult.NoShot)
                            _coverHold.RecordFailedAim();
                    }
                }
                if (previous.Result == MuloOrderResult.TargetMoved) _refreshPosition = true;
            }
            if (_coverHold.Active && !Timing.Warned && !Timing.Engaged && !IncomingFire)
            {
                _coverHold.End();
                _coverDecision = MuloCoverDecision.Inactive;
            }
            if (_reactiveRetreat)
            {
                var retreat = MoveOrObserve("seek cover under fire", 30f, 60f);
                if (retreat.Kind != MuloOrderKind.Move)
                {
                    CompleteReactiveRetreat();
                    Plugin.LogEncounter("Mulo reactive retreat unavailable: defensive fire permitted.");
                }
                return retreat;
            }
            if (Timing.Engaged && Time.time >= _nextHeal && HealingSafe && !_owner.Medecine.Using)
            {
                var firstAid = _owner.Medecine.FirstAid;
                firstAid.Refresh();
                if (firstAid.ShallStartUse())
                    return SetOrder(MuloOrderKind.Heal, "native first aid behind cover", 22f);
            }
            if (_counterfirePending)
            {
                _coverHold.End();
                _coverDecision = MuloCoverDecision.Inactive;
                var counterfire = SetOrder(MuloOrderKind.Prepare, "turn and check pursuing player", 5f);
                counterfire.CheckingPursuer = true;
                return counterfire;
            }
            var stationaryForSmoke = _observation.ApproachRequested
                && _observation.StationarySeconds >= MuloEncounterSettings.StationaryMinSeconds;
            if (!Timing.Engaged && !_relocate && !_withdraw && Smoke.CanObserve(Time.time, stationaryForSmoke, PlayerDistance,
                IncomingFire, Timing.CompletedAttacks > 0 || Timing.AttackStarted))
            {
                var direction = _owner.Position - _target.Position;
                direction.y = 0f;
                var smoke = SetOrder(MuloOrderKind.Smoke, "observation RDG-2B throw", 12f);
                smoke.Reference = _target.Position + direction.normalized * 8f;
                return smoke;
            }
            if (Traps.CanPlan(Timing.Warned || Timing.Engaged, IncomingFire, CanPrepareNow, HorizontalDistance, _relocate || _withdraw)
                && Traps.TryPlan(_target.Position, _navigation, out var trapRoute))
            {
                _coverHold.End();
                _coverDecision = MuloCoverDecision.Inactive;
                var trap = SetMove("approach native Partisan trap point", trapRoute);
                trap.PlantDestination = true;
                trap.Until = Time.time + 25f;
                return trap;
            }
            if (_coverHold.Active)
            {
                UpdateCover(true);
                if (_coverDecision == MuloCoverDecision.Shoot && CanPrepareNow)
                    return SetOrder(MuloOrderKind.Prepare, "firing opportunity from held cover", 5f);
                if (_coverDecision == MuloCoverDecision.Hold || _coverDecision == MuloCoverDecision.Shoot)
                    return HoldCover();
                var exit = _coverDecision;
                _coverHold.End();
                Plugin.LogEncounter("Mulo cover left: " + exit + ".");
                if (exit == MuloCoverDecision.TooFar) return MoveOrObserve("follow", 35f, 55f);
                if (exit == MuloCoverDecision.TooClose) return MoveOrObserve("retreat", 25f, 35f);
                _blockedPosition = _owner.Position;
                _blockedUntil = Time.time + 15f;
                if (exit == MuloCoverDecision.NoShot)
                {
                    RejectSightline();
                    return MoveOrObserve("acquire sightline", 25f, 55f);
                }
                return MoveOrObserve("seek cover under fire", 30f, 60f);
            }
            if (CanDefendNow)
                return SetOrder(MuloOrderKind.Prepare, "player fire reaction", 5f);
            if (IncomingFire)
            {
                if (!_relocate && !_withdraw && HorizontalDistance >= 20f && IsScreened(_owner.Position, _target.Position)
                    && !(Time.time < _blockedUntil && Vector3.Distance(_owner.Position, _blockedPosition) < 8f))
                {
                    BeginCover();
                    return HoldCover();
                }
                return MoveOrObserve("seek cover under fire", 30f, 60f);
            }
            if (HorizontalDistance < 20f && !CanPrepareNow) return MoveOrObserve("retreat", 25f, 35f);
            if (HorizontalDistance < 20f && CanPrepareNow)
                return SetOrder(MuloOrderKind.Prepare, "visible target inside movement buffer", 5f);
            if (_relocate) return MoveOrObserve("relocate", 30f, 60f);
            if (_withdraw) return MoveOrObserve("withdraw after warning", 35f, 55f);
            if (!Timing.Warned && !Timing.Engaged)
            {
                if (PlayerDistance <= 23f) return SetOrder(MuloOrderKind.Observe, "warning position", 2f);
                return MoveOrObserve("warning approach", 21.5f, 22.5f);
            }
            if (Timing.ReadyToAttack(Time.time))
            {
                if (VisibleTarget && Time.time >= _nextPrepare)
                    return SetOrder(MuloOrderKind.Prepare, "prepare native aim and stance", 5f);
                return MoveOrObserve("acquire sightline", 25f, 55f);
            }
            if (PlayerDistance > 65f || (PlayerMoving && PlayerDistance > 45f) || _refreshPosition) return MoveOrObserve("follow during preparation", 35f, 55f);
            return SetOrder(MuloOrderKind.Observe, "preparation interval", 3f);
        }

        private void BeginCover()
        {
            _coverHold.Begin(_hitVersion);
            UpdateCover(true);
            Plugin.LogEncounter("Mulo cover reached: screened=" + _screened + ", shot=" + ShotAvailable + ".");
        }

        private MuloOrder HoldCover()
        {
            var order = SetOrder(MuloOrderKind.Observe, "holding screened cover", 3f);
            order.HoldingCover = true;
            return order;
        }

        private void UpdateCover(bool force)
        {
            if (!_coverHold.Active) return;
            if (!force && Time.time < _nextCoverCheck) return;
            _nextCoverCheck = Time.time + 0.25f;
            _screened = IsScreened(_owner.Position, _target.Position);
            _coverDecision = _coverHold.Update(Time.time, _screened, ShotAvailable,
                Timing.ReadyToAttack(Time.time) || DefensiveThreat,
                HorizontalDistance < 20f, PlayerDistance > 65f, _hitVersion);
        }

        private bool IsScreened(Vector3 position, Vector3 reference)
        {
            var direction = position - reference;
            direction.y = 0f;
            var side = new Vector3(-direction.z, 0f, direction.x).normalized * 0.25f;
            var origin = _target.WeaponRoot != null ? _target.WeaponRoot.position : reference + Vector3.up * 1.6f;
            return Physics.Linecast(origin, position + Vector3.up,
                       LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore)
                && Physics.Linecast(origin, position + Vector3.up * 1.2f + side,
                       LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore)
                && Physics.Linecast(origin, position + Vector3.up * 1.2f - side,
                       LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore);
        }

        private void RejectSightline()
        {
            if (Vector3.Distance(_rejectedReference, _target.Position) >= 12f) _rejectedSightlines.Clear();
            _rejectedReference = _target.Position;
            _rejectedSightlines.Enqueue(_owner.Position);
            if (_rejectedSightlines.Count > 4) _rejectedSightlines.Dequeue();
            Plugin.LogEncounter("Mulo firing position rejected: no native opportunity; remembered=" + _rejectedSightlines.Count + ".");
        }

        private MuloOrder SetOrder(MuloOrderKind kind, string reason, float duration)
        {
            if (kind == MuloOrderKind.Move || kind == MuloOrderKind.Fire || kind == MuloOrderKind.Smoke || kind == MuloOrderKind.Heal)
            {
                _coverHold.End();
                _coverDecision = MuloCoverDecision.Inactive;
                _screened = false;
            }
            Current = new MuloOrder { Kind = kind, Result = MuloOrderResult.Running, Reason = reason,
                Reference = _target.Position, Until = Time.time + duration };
            return Current;
        }

        private bool ChangedAngle(Vector3 position)
        {
            var oldOffset = _lastFirePosition - _target.Position;
            var newOffset = position - _target.Position;
            oldOffset.y = newOffset.y = 0f;
            return Vector3.Distance(position, _lastFirePosition) >= 10f && Vector3.Angle(oldOffset, newOffset) >= 25f;
        }

        private MuloOrder MoveOrObserve(string reason, float minimum, float maximum)
        {
            _navigation.BeginSelection();
            _candidateRejection = "no suitable sampled position";
            _refreshPosition = false;
            var reference = _target.Position;
            var pursuing = reason == "warning approach" || reason == "follow" || reason == "follow during preparation";
            var radius = (minimum + maximum) * 0.5f;
            var preferCover = !pursuing || (PlayerDistance <= 65f && !PlayerMoving);
            if (pursuing && !preferCover && _navigation.TryPursuitRoute(reference, radius, out var pursuitRoute))
                return SetMove(reason, pursuitRoute, false, true);
            var away = _owner.Position - reference;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -_target.LookDirection;
            var direction = away.normalized;
            if (!pursuing && _travelDirection.sqrMagnitude > 0.5f && reason != "warning approach" && reason != "retreat" && reason != "exposed withdrawal")
            {
                direction = new Vector3(-_travelDirection.z, 0f, _travelDirection.x);
                if (Vector3.Dot(direction, away) < 0f) direction = -direction;
            }
            var center = reference + direction * radius;
            center.y = _owner.Position.y;
            var shelteredTransit = reason == "retreat" || reason == "seek cover under fire";
            System.Func<GroupPoint, bool> suitable = point => Suitable(point.Position, reference, minimum, maximum, reason)
                && point.IsFreeById(_owner.Id) && !point.IsSpotted
                && IsScreened(point.Position, reference)
                && global::PointsSearchHelper.CanIHideFromPos(point.Position, point.WallDirection, 0f, true, true, reference);
            if (preferCover && reason != "acquire sightline" && reason != "retreat" && reason != "exposed withdrawal")
            {
                if (!pursuing && Time.time >= _nextIndoorPreference)
                {
                    var indoor = _owner.Covers.GetClosestPoint(center,
                        point => point.EnvironmentType == EnvironmentType.Indoor && suitable(point), false, 100);
                    if (indoor != null && suitable(indoor.GroupPoint)
                        && _navigation.TryRoute(indoor.Position, reference, out var indoorRoute, shelteredTransit))
                    {
                        _nextIndoorPreference = Time.time + 45f;
                        Plugin.LogEncounter("Mulo indoor cover selected: reason=" + reason + ", distance=" + Vector3.Distance(indoor.Position, reference) + ".");
                        return SetMove(reason, indoorRoute, true);
                    }
                }
                var cover = _owner.Covers.GetClosestPoint(center, suitable, false, 100);
                if (cover != null && suitable(cover.GroupPoint) && _navigation.TryRoute(cover.Position, reference, out var coveredRoute, shelteredTransit))
                    return SetMove(reason, coveredRoute, true, pursuing);
            }
            if (pursuing && preferCover && _navigation.TryPursuitRoute(reference, radius, out var uncoveredRoute))
                return SetMove(reason, uncoveredRoute, false, true);
            Vector3[] obscuredRoute = null;
            var distances = new[] { radius, minimum + 1f, maximum - 1f };
            var angles = new[] { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 120f, -120f, 150f, -150f, 180f };
            for (var attempt = 0; attempt < distances.Length * angles.Length * 2; attempt++)
            {
                var index = _positionSearch.IndexAt(attempt);
                var candidate = index / 2;
                var distance = distances[candidate / angles.Length];
                var angle = angles[candidate % angles.Length];
                var desired = reference + Quaternion.Euler(0f, angle, 0f) * direction * distance;
                if (index % 2 == 0) desired.y = _owner.Position.y;
                else if (Mathf.Abs(reference.y - _owner.Position.y) < 0.5f) continue;
                if (!NavMesh.SamplePosition(desired, out var hit, 3f, NavMesh.AllAreas))
                {
                    _candidateRejection = "no sampled NavMesh point";
                    continue;
                }
                if (!Suitable(hit.position, reference, minimum, maximum, reason)) continue;
                var blocked = Physics.Linecast(reference + Vector3.up * 1.6f, hit.position + Vector3.up * 1.6f,
                    LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore);
                var screened = IsScreened(hit.position, reference);
                if (!pursuing && reason != "acquire sightline" && reason != "retreat" && reason != "exposed withdrawal" && !screened)
                {
                    _candidateRejection = "candidate lacks solid occlusion";
                    continue;
                }
                if (!_navigation.TryRoute(hit.position, reference, out var route, shelteredTransit))
                {
                    _candidateRejection = _navigation.Rejection;
                    if (_navigation.BudgetExhausted)
                    {
                        _positionSearch.ResumeAfter(index);
                        break;
                    }
                    continue;
                }
                if (reason == "acquire sightline" && blocked)
                {
                    if (obscuredRoute == null) obscuredRoute = route;
                    continue;
                }
                return SetMove(reason, route, screened, pursuing);
            }
            if (obscuredRoute != null) return SetMove("approach obscured target", obscuredRoute);
            if (_relocate && reason != "retreat" && reason != "seek cover under fire" && reason != "exposed withdrawal")
            {
                var tangent = new Vector3(-away.z, 0f, away.x).normalized;
                var original = _lastFirePosition - reference;
                original.y = 0f;
                var before = Vector3.Angle(original, away);
                _navigation.BeginSelection();
                foreach (var side in new[] { tangent, -tangent })
                {
                    if (!NavMesh.SamplePosition(_owner.Position + side * 12f, out var step, 3f, NavMesh.AllAreas)) continue;
                    var offset = step.position - reference;
                    offset.y = 0f;
                    if (Vector3.Angle(original, offset) >= before + 1f
                        && _navigation.TryRoute(step.position, reference, out var route))
                        return SetMove("relocation intermediate", route);
                }
            }
            Plugin.LogEncounter("Mulo selection failed: " + reason + "; candidate=" + _candidateRejection
                + "; navigation=" + _navigation.Rejection + ".");
            if (reason == "seek cover under fire")
            {
                var distance = Mathf.Max(30f, HorizontalDistance + 10f);
                Plugin.LogEncounter("Mulo cover unavailable: attempting exposed withdrawal.");
                return MoveOrObserve("exposed withdrawal", distance, distance + 20f);
            }
            return SetOrder(MuloOrderKind.Recover, "selection deferred: " + reason + "; " + _candidateRejection, 2f);
        }

        private bool Suitable(Vector3 position, Vector3 reference, float minimum, float maximum, string reason)
        {
            if (reason == "acquire sightline")
            {
                if (Vector3.Distance(_rejectedReference, reference) >= 12f) _rejectedSightlines.Clear();
                foreach (var rejected in _rejectedSightlines)
                {
                    if (Vector3.Distance(rejected, position) < 8f)
                    { _candidateRejection = "recently unproductive firing position"; return false; }
                }
            }
            var distance = MuloNavigation.DistanceXZ(position, reference);
            if (distance < minimum || distance > maximum)
            { _candidateRejection = "candidate outside distance band"; return false; }
            if (Vector3.Distance(position, _owner.Position) < 3f)
            { _candidateRejection = "candidate repeats current position"; return false; }
            if (reason == "warning approach" && Vector3.Distance(position, reference) > 22.5f)
            { _candidateRejection = "warning candidate too far in three dimensions"; return false; }
            if (Time.time < _blockedUntil && Vector3.Distance(position, _blockedPosition) < 8f)
            { _candidateRejection = "recently blocked destination"; return false; }
            if (_relocate && reason != "retreat" && reason != "seek cover under fire" && reason != "exposed withdrawal" && !ChangedAngle(position))
            { _candidateRejection = "preferred flank angle not reached"; return false; }
            return true;
        }

        private MuloOrder SetMove(string reason, Vector3[] route, bool coverDestination = false, bool pursuing = false)
        {
            _doorRouteRefresh = false;
            _positionSearch.Reset();
            var order = SetOrder(MuloOrderKind.Move, reason, 0f);
            order.Route = route;
            order.CoverDestination = coverDestination;
            order.Pursuing = pursuing;
            order.PursuitReplanAt = Time.time + 3f;
            order.Retreating = reason == "retreat";
            order.ShelteredTransit = order.Retreating || reason == "seek cover under fire";
            order.Evading = order.ShelteredTransit || reason == "relocate" || reason == "relocation intermediate" || reason == "exposed withdrawal";
            order.CommittedRetreat = _reactiveRetreat && order.Evading;
            return order;
        }

        private void OnIncomingFire(BotOwner owner, IPlayer source)
        {
            if (source == null || _target == null || source.ProfileId != _target.ProfileId) return;
            var newContact = !IncomingFire || Timing == null || !Timing.Engaged;
            ReactToPlayerFire(newContact);
            _incomingFireUntil = Time.time + 6f;
            if (Time.time >= _nextThreatTrace)
            {
                _nextThreatTrace = Time.time + 1f;
                Plugin.LogEncounter("Mulo player fire received: kind=" + Current?.Kind
                    + ", visible=" + VisibleTarget + ", shot=" + ShotAvailable
                    + ", raidElapsed=" + (Time.time - MuloRaid.RaidStartedAt) + ".");
            }
        }

        public void RecordHit(IPlayer source, float damage)
        {
            if (source == null || _target == null || source.ProfileId != _target.ProfileId || damage <= 0f) return;
            ReactToPlayerFire(true, true);
            _incomingFireUntil = Time.time + 6f;
            _hitVersion++;
            _nextCoverCheck = 0f;
            Plugin.LogEncounter("Mulo player hit received: cover=" + _coverHold.Active + ", hit=" + _hitVersion
                + ", raidElapsed=" + (Time.time - MuloRaid.RaidStartedAt) + ".");
        }

        private void ReactToPlayerFire(bool requestRetreat, bool hit = false)
        {
            if (Timing == null) return;
            if (!Timing.Engaged)
            {
                Timing.Engage(Time.time);
                _voiceRequested = false;
                _withdraw = false;
                if (Current != null && Current.Result == MuloOrderResult.Running && Current.Kind != MuloOrderKind.Fire)
                    Current.Result = MuloOrderResult.Interrupted;
                Plugin.LogEncounter("Mulo encounter compromised: scripted warning/protection/preparation gates disabled.");
            }
            if (!MuloRetreatRules.ShouldStart(requestRetreat, _reactiveRetreat, _counterfirePending, hit,
                IsScreened(_owner.Position, _target.Position))) return;
            _reactiveRetreat = true;
            _retreatOrigin = _owner.Position;
            if (Current?.Kind == MuloOrderKind.Move && Current.Evading) Current.CommittedRetreat = true;
            _coverHold.End();
            _coverDecision = MuloCoverDecision.Inactive;
            _relocate = true;
            _withdraw = false;
            if (Current != null && Current.Result == MuloOrderResult.Running
                && !(Current.Kind == MuloOrderKind.Move && Current.Evading))
                Current.Result = MuloOrderResult.Interrupted;
            Plugin.LogEncounter("Mulo reactive retreat requested: exposed to player fire.");
        }

        private void CompleteReactiveRetreat()
        {
            _reactiveRetreat = false;
            _counterfirePending = true;
            _relocate = false;
            _coverHold.End();
            _coverDecision = MuloCoverDecision.Inactive;
            if (Current?.Kind == MuloOrderKind.Move && Current.Result == MuloOrderResult.Running)
                Current.Result = MuloOrderResult.Interrupted;
            _owner.StopMove();
            _owner.Sprint(false);
            Plugin.LogEncounter("Mulo reactive retreat completed: displacement="
                + MuloNavigation.DistanceXZ(_owner.Position, _retreatOrigin) + "; checking counterfire.");
        }

        public void RecordShot()
        {
            if (Current?.Kind != MuloOrderKind.Fire || Current.Result != MuloOrderResult.Running) return;
            Current.Shots++;
            if (Current.Shots >= MuloEncounterTiming.MaximumBurstShots)
            {
                _owner.ShootData.EndShoot();
                Current.Result = MuloOrderResult.Finished;
            }
        }

        public void RecordNativePath(NavMeshPathStatus result)
        {
            _nativePathCalls++;
            _nativePathResult = result;
        }

        private void OnDoorCompleted()
        {
            if (_owner.Brain.BaseBrain.CurLayerInfo?.Name() == "MuloCore")
            {
                if (Current?.Kind == MuloOrderKind.Move && Current.Result == MuloOrderResult.Running)
                    _doorRouteRefresh = true;
            }
            else _owner.Mover.method_13();
        }

        public bool ConsumeDoorRouteRefresh()
        {
            if (!_doorRouteRefresh || _owner.Mover.CurrentState != EBotMoverState.Default) return false;
            _doorRouteRefresh = false;
            return true;
        }

        public void RecordRouteCommit() { _routeCommits++; }

        public void Dispose()
        {
            Plugin.LogEncounter("Mulo encounter disposed: kind=" + Current?.Kind + ", result=" + Current?.Result + ", shots=" + Current?.Shots + ".");
            Smoke.Dispose();
            Traps.Dispose();
            _owner.Memory.OnBulletNear -= OnIncomingFire;
            _owner.DoorOpener.OnEndInteract -= OnDoorCompleted;
            _owner.DoorOpener.OnEndInteract += _owner.Mover.method_13;
            _owner.ShootData.EndShoot();
        }
    }
}

