namespace Senze.Mulo
{
    internal static class MuloStalkingDistance
    {
        public const float Minimum = 20f;

        public static bool InForwardSector(float headingX, float headingZ, float offsetX, float offsetZ)
        {
            var headingLength = System.Math.Sqrt(headingX * headingX + headingZ * headingZ);
            var offsetLength = System.Math.Sqrt(offsetX * offsetX + offsetZ * offsetZ);
            if (headingLength < 0.01 || offsetLength < 0.01)
                return true;
            return headingX * offsetX + headingZ * offsetZ >= -0.25 * headingLength * offsetLength;
        }

        public static bool SegmentStaysOutside(float centerX, float centerZ, float startX, float startZ,
            float endX, float endZ, float minimum)
        {
            var dx = endX - startX;
            var dz = endZ - startZ;
            var lengthSquared = dx * dx + dz * dz;
            var fraction = lengthSquared > 0f
                ? ((centerX - startX) * dx + (centerZ - startZ) * dz) / lengthSquared : 0f;
            if (fraction < 0f)
                fraction = 0f;
            else if (fraction > 1f)
                fraction = 1f;
            var nearestX = startX + fraction * dx - centerX;
            var nearestZ = startZ + fraction * dz - centerZ;
            return nearestX * nearestX + nearestZ * nearestZ + 0.001f >= minimum * minimum;
        }
    }
}
