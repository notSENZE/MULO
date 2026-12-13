namespace Senze.Mulo
{
    internal sealed class MuloStationaryObservation
    {
        private float _anchorX;
        private float _anchorZ;
        private float _anchorY;
        private float _since;
        private readonly float _required;

        public bool ApproachRequested { get; private set; }
        public float StationarySeconds { get; private set; }

        public MuloStationaryObservation(float now, float x, float y, float z, float required)
        {
            _since = now;
            _anchorX = x;
            _anchorZ = z;
            _anchorY = y;
            _required = required;
        }

        public void Update(float now, float x, float y, float z)
        {
            var dx = x - _anchorX;
            var dz = z - _anchorZ;
            if (dx * dx + dz * dz > 625f || System.Math.Abs(y - _anchorY) > 3f)
            {
                _anchorX = x;
                _anchorZ = z;
                _anchorY = y;
                _since = now;
            }
            StationarySeconds = now - _since;
            if (StationarySeconds >= _required)
                ApproachRequested = true;
        }
    }
}
