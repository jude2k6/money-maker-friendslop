using Downhill.Rules.Mountain;

namespace Downhill.Cars
{
    /// <summary>How well tyres hold on each kind of ground. The numbers are placeholders, never playtested.</summary>
    public static class SurfaceGrip
    {
        /// <summary>
        /// Share of full grip, 0..1. Mods only count on ground that is loose to begin with, and at best make it
        /// as good as the trail. On an icy mountain nothing grips well, the smooth trail least of all.
        /// </summary>
        public static float On(Surface surface, float looseSurfaceGrip, bool icy = false)
        {
            float bare = icy ? Icy(surface) : Bare(surface);
            if (bare >= 1f) return 1f;
            float grip = bare * looseSurfaceGrip;
            return grip > 1f ? 1f : grip;
        }

        static float Icy(Surface surface)
        {
            switch (surface)
            {
                case Surface.Grass: return 0.6f;
                case Surface.Trees: return 0.65f;
                case Surface.Scree: return 0.5f;
                default: return 0.45f;
            }
        }

        static float Bare(Surface surface)
        {
            switch (surface)
            {
                case Surface.Grass: return 0.8f;
                case Surface.Trees: return 0.8f;
                case Surface.Scree: return 0.6f;
                default: return 1f;
            }
        }
    }
}
