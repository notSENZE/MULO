using System;

namespace Senze.Mulo
{
    public sealed class MuloEncounterTiming
    {
        public const int MaximumBurstShots = 6;
        public const float MaximumBurstSeconds = 6f;
        private float _warningAt = -1f;
        private float _attackStartedAt;
        private bool _missedShot;
        private float _defensiveRetryAt;
        private readonly float _firstAttackAt;
        public float SpawnedAt { get; }
        public float ProtectedUntil { get; }
        public float NextAttackAt { get; private set; }
        public bool Engaged { get; private set; }
        public bool Warned => _warningAt >= 0f;
        public bool AttackStarted { get; private set; }
        public int CompletedAttacks { get; private set; }

        public MuloEncounterTiming(float spawnedAt, float protection, float firstAttackDelay)
        {
            SpawnedAt = spawnedAt;
            ProtectedUntil = spawnedAt + protection;
            NextAttackAt = ProtectedUntil + firstAttackDelay;
            _firstAttackAt = NextAttackAt;
        }

        public void Engage(float now)
        {
            if (Engaged) return;
            Engaged = true;
            NextAttackAt = now;
        }

        public void Warn(float now)
        {
            if (Warned || Engaged)
                return;
            _warningAt = now;
            NextAttackAt = Math.Max(NextAttackAt, now + 30f);
        }

        public bool ReadyToAttack(float now) => !AttackStarted && (Engaged || (Warned && now >= ProtectedUntil && now >= NextAttackAt));

        public bool TryStartAttack(float now, bool hasShot)
        {
            if (!hasShot || !ReadyToAttack(now))
                return false;
            AttackStarted = true;
            _attackStartedAt = now;
            return true;
        }

        public bool TryStartDefensiveAttack(float now, bool hasThreatAndShot)
        {
            if (!hasThreatAndShot || !DefensiveReady(now))
                return false;
            AttackStarted = true;
            _attackStartedAt = now;
            return true;
        }

        public bool DefensiveReady(float now) => !AttackStarted && now >= _defensiveRetryAt;

        public bool AttackExpired(float now) => AttackStarted && now - _attackStartedAt >= MaximumBurstSeconds;

        public void FinishAttack(float now, float preparation)
        {
            if (!AttackStarted)
                return;
            AttackStarted = false;
            _defensiveRetryAt = now + 2f;
            _missedShot = false;
            CompletedAttacks++;
            NextAttackAt = Engaged ? now : Math.Max(_firstAttackAt, now + preparation);
            if (Warned && !Engaged) NextAttackAt = Math.Max(NextAttackAt, _warningAt + 30f);
        }

        public void CancelUnfiredAttack(float now)
        {
            if (!AttackStarted)
                return;
            AttackStarted = false;
            _defensiveRetryAt = now + 2f;
            _missedShot = true;
            NextAttackAt = Engaged ? now : Math.Max(_firstAttackAt, now + 2f);
            if (Warned) NextAttackAt = Math.Max(NextAttackAt, _warningAt + 30f);
        }

        public bool SearchUrgent(float now) => ReadyToAttack(now) && (_missedShot || now >= NextAttackAt + 30f);
    }
}
