namespace Senze.Mulo
{
    internal sealed class MuloTrapPolicy
    {
        public int Planted { get; private set; }
        public float NextAttemptAt { get; private set; }
        public bool CanPlan(float now, bool warned, bool threatened, bool firingOpportunity, float distance, bool relocating)
        {
            return Planted < 10 && now >= NextAttemptAt && warned && !threatened && !firingOpportunity
                && !relocating && distance >= 20f && distance <= 60f;
        }
        public void Failed(float now) { NextAttemptAt = now + 10f; }
        public void Confirmed(float now) { Planted++; NextAttemptAt = now + 45f; }
    }
}
