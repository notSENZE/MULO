namespace Senze.Mulo
{
    internal sealed class MuloSmokeWall
    {
        public int Clouds { get; private set; }
        private float _lastEmission;
        private float _expires;
        public bool Active(float now) => Clouds > 0 && Clouds < 4 && now < _expires;

        public void Begin(float now)
        {
            Clouds = 1;
            _lastEmission = now;
            _expires = now + 6f;
        }

        public bool Ready(float now, bool moving, float distance)
        {
            return Active(now) && moving && now - _lastEmission >= 0.6f && distance >= 2.5f;
        }

        public void Emitted(float now) { Clouds++; _lastEmission = now; }
        public void Cancel() { Clouds = 0; }
    }
}
