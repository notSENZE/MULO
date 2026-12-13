using System;

namespace Senze.Mulo
{
    internal static class MuloPursuitRules
    {
        public static bool ShouldSprint(float distance, bool playerMoving)
        {
            return distance > 40f || (playerMoving && distance > 22f);
        }

        public static bool CanRetarget(float now, float replanAt, float routeProgress)
        {
            return now >= replanAt && routeProgress >= 3f;
        }

        public static bool TryEnterRadius(float offsetX, float offsetY, float offsetZ,
            float stepX, float stepY, float stepZ, float radius, out float fraction)
        {
            fraction = 0f;
            var c = (double)offsetX * offsetX + (double)offsetY * offsetY + (double)offsetZ * offsetZ - radius * radius;
            if (c <= 0f) return true;
            var a = (double)stepX * stepX + (double)stepY * stepY + (double)stepZ * stepZ;
            if (a < 0.0001) return false;
            var b = 2d * (offsetX * (double)stepX + offsetY * (double)stepY + offsetZ * (double)stepZ);
            var discriminant = b * b - 4d * a * c;
            if (discriminant < 0d) return false;
            var entry = (-b - Math.Sqrt(discriminant)) / (2d * a);
            if (entry < 0d || entry > 1d) return false;
            fraction = (float)entry;
            return true;
        }
    }
}
