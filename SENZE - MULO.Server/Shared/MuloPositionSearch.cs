using System;

namespace Senze.Mulo
{
    public sealed class MuloPositionSearch
    {
        private readonly int _count;
        public int NextIndex { get; private set; }

        public MuloPositionSearch(int count)
        {
            if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
            _count = count;
        }

        public int IndexAt(int offset) => (NextIndex + offset) % _count;
        public void ResumeAfter(int index) { NextIndex = (index + 1) % _count; }
        public void Reset() { NextIndex = 0; }
    }
}
