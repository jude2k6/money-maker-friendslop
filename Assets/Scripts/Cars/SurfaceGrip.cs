using Downhill.Rules.Mountain;

namespace Downhill.Cars
{
    /// <summary>How well tyres hold on each kind of ground. The numbers are placeholders, never playtested.</summary>
    public static class SurfaceGrip
    {
        /// <summary>
        /// Share of full grip, 0..1. Mods only count on ground that is loose to begin with, and at best make it
        /// as good as the trail.
        /// </summary>
        public static float On(Surface surface, float looseSurfaceGrip)
        {
            float bare = Bare(surface);
            if (bare >= 1f) return 1f;
            float grip = bare * looseSurfaceGrip;
            return grip > 1f ? 1f : grip;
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
