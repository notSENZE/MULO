namespace Senze.Mulo
{
    internal enum MuloCoverDecision { Inactive, Hold, Shoot, Hit, Exposed, TooClose, TooFar, NoShot }

    internal sealed class MuloCoverHold
    {
        private int _hitVersion;
        private float _exposedSince = -1f;
        private float _noShotSince = -1f;
        private bool _aimFailed;

        public bool Active { get; private set; }

        public void Begin(int hitVersion)
        {
            Active = true;
            _hitVersion = hitVersion;
            _exposedSince = -1f;
            _noShotSince = -1f;
            _aimFailed = false;
        }

        public void End()
        {
            Active = false;
        }

        public void RecordFailedAim()
        {
            _aimFailed = true;
        }

        public MuloCoverDecision Update(float now, bool screened, bool canShoot, bool attackDue,
            bool tooClose, bool tooFar, int hitVersion)
        {
            if (!Active) return MuloCoverDecision.Inactive;
            if (hitVersion != _hitVersion) return MuloCoverDecision.Hit;
            if (tooFar) return MuloCoverDecision.TooFar;
            if (_aimFailed) return MuloCoverDecision.NoShot;
            if (canShoot && attackDue)
            {
                _noShotSince = -1f;
                if (screened) _exposedSince = -1f;
                return MuloCoverDecision.Shoot;
            }
            if (tooClose) return MuloCoverDecision.TooClose;

            if (screened) _exposedSince = -1f;
            else
            {
                if (_exposedSince < 0f) _exposedSince = now;
                if (now - _exposedSince >= 0.75f) return MuloCoverDecision.Exposed;
            }

            if (!attackDue || canShoot) _noShotSince = -1f;
            else
            {
                if (_noShotSince < 0f) _noShotSince = now;
                if (now - _noShotSince >= 6f) return MuloCoverDecision.NoShot;
            }
            return MuloCoverDecision.Hold;
        }
    }
}
