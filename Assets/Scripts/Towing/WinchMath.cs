using System;

namespace Downhill.Towing
{
    /// <summary>The winch's sums. Plain C#, so they are tested.</summary>
    public static class WinchMath
    {
        /// <summary>
        /// How hard the cable pulls, in newtons. It reels in at a steady speed, so it pulls its hardest when the car is
        /// stuck and not at all once the car comes along by itself. A cable can't push.
        /// </summary>
        /// <param name="closing">How fast the car is nearing the hook, m/s.</param>
        public static float Pull(float closing, float reelSpeed, float strongest)
        {
            float share = 1f - closing / reelSpeed;
            return share > 0f ? strongest * Math.Min(share, 1f) : 0f; // NaN pulls nothing
        }

        /// <summary>
        /// How good a place is for the hook; the highest wins. Something standing up, such as a tree or a boulder,
        /// always beats bare ground, then straight ahead beats off to the side, and then further away is better.
        /// </summary>
        /// <param name="aside">Degrees from straight ahead.</param>
        /// <param name="upright">How flat the surface is, from 0 for a wall to 1 for level ground.</param>
        public static float Score(float aside, float distance, float upright) =>
            (upright < 0.4f ? 1000f : 0f) - Math.Abs(aside) * 2f + distance;
    }
}
