using System;

namespace Senze.Mulo
{
    internal static class MuloMenuRules
    {
        public static bool ShouldStartMusic(bool active, bool listenerPaused, bool requested)
        {
            return active && !listenerPaused && !requested;
        }
        public static float MusicGain(int percent, int masterIndex, int masterDecibels)
        {
            if (masterIndex <= 0) return 0f;
            return Math.Max(0, Math.Min(100, percent)) / 100f * (float)Math.Pow(10d, masterDecibels / 20d);
        }
        public static void VisibleArea(float imageAspect, float screenAspect, out float width, out float height)
        {
            width = 1f;
            height = 1f;
            if (imageAspect <= 0f || screenAspect <= 0f) return;
            if (screenAspect > imageAspect) height = imageAspect / screenAspect;
            else width = screenAspect / imageAspect;
        }
    }
}
