using System;

namespace Downhill.OnFoot
{
    /// <summary>The sums behind carrying things. Plain C#, so they are tested.</summary>
    public static class CarryMath
    {
        /// <summary>Share of normal running speed left when carrying this much: 71% for a crate, 29% for a piano.</summary>
        public static float SpeedShare(float kg) => kg > 0f ? Math.Max(0.25f, 100f / (100f + kg)) : 1f;

        /// <summary>
        /// Ranks the things in reach when one button could mean any of them. The lowest wins: the nearest, except
        /// that facing something counts as being up to 60 cm nearer to it than having your back to it.
        /// </summary>
        /// <param name="gap">Metres away.</param>
        /// <param name="facing">1 straight ahead, 0 to the side, -1 behind.</param>
        public static float Rank(float gap, float facing) => gap - 0.3f * facing;

        /// <summary>How high to hold the bottom of something this tall, metres: arms round its middle, but off the ground.</summary>
        public static float HoldHeight(float itemHeight) => Math.Min(0.8f, Math.Max(0.25f, 0.98f - itemHeight * 0.5f));
    }
}
