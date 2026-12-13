namespace Senze.Mulo
{
    internal sealed class MuloSmokePolicy
    {
        public const string TemplateId = "5a2a57cfc4a2826c6e06d44a";
        public const string EffectKey = "weapon_rdg2_world";
        private int _observationAttempts;
        private float _nextObservationAttempt;
        private float _nextEmergency;
        private float _emergencyReadyAt;
        public bool EmergencyPending { get; private set; }

        public int ObservationAttempts => _observationAttempts;
        public float ObservationRetryWait(float now) => System.Math.Max(0f, _nextObservationAttempt - now);

        public bool ObservationUsed { get; private set; }
        public int EmergencyUses { get; private set; }

        public bool CanObserve(float now, bool stationary, float distance, bool threatened, bool alreadyAttacked)
        {
            return !ObservationUsed && _observationAttempts < 3 && now >= _nextObservationAttempt
                && stationary && distance >= 20f && distance <= 40f && !threatened && !alreadyAttacked;
        }

        public void ObservationAttempted(float now)
        {
            _observationAttempts++;
            _nextObservationAttempt = now + 10f;
        }

        public void ObservationCompleted()
        {
            ObservationUsed = true;
        }

        public bool ShouldDriveObservation(bool started, bool nativeThrowing)
        {
            return !ObservationUsed && (!started || nativeThrowing);
        }

        public bool ObservationSettled(bool started, bool nativeThrowing)
        {
            return !nativeThrowing && (started || ObservationUsed);
        }

        public float EmergencyWait(float now) => System.Math.Max(0f, _nextEmergency - now);

        public bool CanEmergency(float now, bool threatened, bool evading)
        {
            return (threatened || EmergencyPending) && evading && now >= _nextEmergency;
        }

        public void ArmEmergency(float now, float delay)
        {
            EmergencyPending = true;
            _emergencyReadyAt = now + delay;
        }

        public bool EmergencyReady(float now, bool moving, float distanceMoved)
        {
            return EmergencyPending && now >= _emergencyReadyAt && moving && distanceMoved >= 1f;
        }

        public void CancelEmergency()
        {
            EmergencyPending = false;
        }

        public void EmergencyCompleted(float now)
        {
            EmergencyPending = false;
            EmergencyUses++;
            _nextEmergency = now + 8f;
        }

        public void EmergencyFailed(float now)
        {
            EmergencyPending = false;
            _nextEmergency = now + 10f;
        }
    }
}
