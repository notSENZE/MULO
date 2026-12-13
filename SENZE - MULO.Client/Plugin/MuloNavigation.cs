using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace Senze.Mulo.Client
{
    internal enum MuloPathFailure { None, MissingPath, DistanceConstraint, QueryBudget }

    internal sealed class MuloNavigation
    {
        private readonly BotOwner _owner;
        private int _queries;
        public MuloPathFailure Failure { get; private set; }
        public bool BudgetExhausted => _queries >= 24;
        public string Rejection
        {
            get
            {
                if (Failure == MuloPathFailure.MissingPath) return "no complete native NavMesh path";
                if (Failure == MuloPathFailure.DistanceConstraint) return "native path rejected by player-distance constraint";
                if (Failure == MuloPathFailure.QueryBudget) return "navigation query budget exhausted";
                return "no suitable position";
            }
        }

        public MuloNavigation(BotOwner owner) { _owner = owner; }
        public void BeginSelection() { _queries = 0; Failure = MuloPathFailure.None; }

        public bool TryRoute(Vector3 goal, Vector3 reference, out Vector3[] route, bool shelteredTransit = false)
        {
            route = null;
            var start = _owner.Position;
            var minimum = Mathf.Min(20f, DistanceXZ(start, reference));
            if (SafeLeg(start, goal, reference, minimum, shelteredTransit))
            {
                route = new[] { goal };
                return true;
            }
            if (BudgetExhausted || Failure != MuloPathFailure.DistanceConstraint) return false;
            var away = start - reference;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) return false;
            var radius = Mathf.Clamp(away.magnitude, 30f, 60f);
            foreach (var angle in new[] { 45f, -45f, 90f, -90f, 135f, -135f })
            {
                var desired = reference + Quaternion.Euler(0f, angle, 0f) * away.normalized * radius;
                if (!NavMesh.SamplePosition(desired, out var hit, 3f, NavMesh.AllAreas)
                    || DistanceXZ(hit.position, reference) < 25f)
                    continue;
                if (SafeLeg(start, hit.position, reference, minimum)
                    && SafeLeg(hit.position, goal, reference, 20f))
                {
                    route = new[] { hit.position, goal };
                    return true;
                }
                if (_queries >= 24) break;
            }
            return false;
        }

        private bool SafeLeg(Vector3 start, Vector3 goal, Vector3 reference, float minimum, bool shelteredTransit = false)
        {
            if (BudgetExhausted) { Failure = MuloPathFailure.QueryBudget; return false; }
            _queries++;
            Failure = MuloPathFailure.None;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(start, goal, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
            {
                Failure = MuloPathFailure.MissingPath;
                return false;
            }
            foreach (var corner in path.corners)
            {
                if (!SegmentAllowed(start, corner, reference, minimum, shelteredTransit))
                {
                    Failure = MuloPathFailure.DistanceConstraint;
                    return false;
                }
                start = corner;
            }
            return true;
        }

        public bool TryPursuitRoute(Vector3 reference, float radius, out Vector3[] route)
        {
            route = null;
            if (BudgetExhausted) { Failure = MuloPathFailure.QueryBudget; return false; }
            _queries++;
            var start = _owner.Position;
            var path = new NavMeshPath();
            if (!NavMesh.SamplePosition(reference, out var target, 3f, NavMesh.AllAreas)
                || !NavMesh.CalculatePath(start, target.position, NavMesh.AllAreas, path)
                || path.status != NavMeshPathStatus.PathComplete)
            {
                Failure = MuloPathFailure.MissingPath;
                return false;
            }
            var point = start;
            foreach (var corner in path.corners)
            {
                var offset = point - reference;
                var step = corner - point;
                if (MuloPursuitRules.TryEnterRadius(offset.x, offset.y, offset.z,
                    step.x, step.y, step.z, radius, out var fraction))
                {
                    var goal = Vector3.Lerp(point, corner, fraction);
                    if (Vector3.Distance(start, goal) < 1f) return false;
                    if (!SafeLeg(start, goal, reference, Mathf.Min(20f, DistanceXZ(start, reference)))) return false;
                    route = new[] { goal };
                    return true;
                }
                point = corner;
            }
            Failure = MuloPathFailure.MissingPath;
            return false;
        }

        public static bool SegmentAllowed(Vector3 start, Vector3 end, Vector3 reference, float minimum, bool shelteredTransit)
        {
            if (MuloStalkingDistance.SegmentStaysOutside(reference.x, reference.z,
                start.x, start.z, end.x, end.z, minimum)) return true;
            if (!shelteredTransit) return false;
            // Only a solidly screened exit may temporarily cross the planning buffer.
            var offset = end - start;
            offset.y = 0f;
            var fraction = offset.sqrMagnitude > 0f
                ? Mathf.Clamp01(Vector3.Dot(reference - start, offset) / offset.sqrMagnitude) : 0f;
            var closest = Vector3.Lerp(start, end, fraction);
            if (!Physics.Linecast(reference + Vector3.up * 1.6f, closest + Vector3.up * 1.6f,
                LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore)) return false;
            var steps = Mathf.CeilToInt(Vector3.Distance(start, end));
            for (var index = 0; index <= steps; index++)
            {
                var point = Vector3.Lerp(start, end, steps == 0 ? 0f : (float)index / steps);
                if (DistanceXZ(point, reference) >= minimum) continue;
                if (!Physics.Linecast(reference + Vector3.up * 1.6f, point + Vector3.up * 1.6f,
                    LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore)) return false;
            }
            return true;
        }

        public static float DistanceXZ(Vector3 a, Vector3 b)
        {
            a.y = b.y;
            return Vector3.Distance(a, b);
        }
    }
}
