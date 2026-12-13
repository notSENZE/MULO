namespace Senze.Mulo
{
    public sealed class MuloTrapBudget
    {
        private float _nextPlacement;
        public const int MaximumTraps = 10;

        public bool CanPlant(float now, int completedAttempts)
        {
            return completedAttempts < MaximumTraps && now >= _nextPlacement;
        }

        public void RecordPlacement(float now)
        {
            _nextPlacement = now + 60f;
        }
    }
}
