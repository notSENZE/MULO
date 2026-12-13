namespace Senze.Mulo
{
    public enum MuloMoveResult { Running, Arrived, Blocked }

    public sealed class MuloMoveProgress
    {
        private float _checkpointX;
        private float _checkpointZ;
        private float _lastProgress;
        private readonly float _goalX;
        private readonly float _goalY;
        private readonly float _goalZ;
        private readonly float _arrivalDistance;
        private float _bestRemaining = float.PositiveInfinity;
        private bool _routeObserved;
        private float _doorSince = -1f;

        public MuloMoveProgress(float now, float x, float z, float goalX, float goalY, float goalZ, float arrivalDistance)
        {
            _lastProgress = now;
            _checkpointX = x;
            _checkpointZ = z;
            _goalX = goalX;
            _goalY = goalY;
            _goalZ = goalZ;
            _arrivalDistance = arrivalDistance;
        }

        public MuloMoveResult Update(float now, float x, float y, float z, bool nearDoor, float remainingDistance = float.NaN)
        {
            var hasRemaining = !float.IsNaN(remainingDistance) && !float.IsInfinity(remainingDistance) && remainingDistance >= 0f;
            var dx = x - _goalX;
            var dy = y - _goalY;
            var dz = z - _goalZ;
            if (!nearDoor && dx * dx + dy * dy + dz * dz <= _arrivalDistance * _arrivalDistance
                && (!hasRemaining || remainingDistance <= _arrivalDistance + 0.5f))
                return MuloMoveResult.Arrived;
            if (nearDoor)
            {
                if (_doorSince < 0f) _doorSince = now;
                return now - _doorSince >= 12f ? MuloMoveResult.Blocked : MuloMoveResult.Running;
            }
            if (_doorSince >= 0f)
            {
                _doorSince = -1f;
                _lastProgress = now;
                _bestRemaining = float.PositiveInfinity;
            }
            dx = x - _checkpointX;
            dz = z - _checkpointZ;
            if (hasRemaining) _routeObserved = true;
            if ((hasRemaining && remainingDistance <= _bestRemaining - 0.5f)
                || (!_routeObserved && dx * dx + dz * dz >= 0.25f))
            {
                _lastProgress = now;
                _checkpointX = x;
                _checkpointZ = z;
                if (hasRemaining) _bestRemaining = remainingDistance;
            }
            return now - _lastProgress >= 6f ? MuloMoveResult.Blocked : MuloMoveResult.Running;
        }
    }
}
