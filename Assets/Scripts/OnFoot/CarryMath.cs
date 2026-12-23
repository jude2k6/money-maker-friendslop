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

        /// <summary>
        /// How high the solid part of a held item starts, metres. Something that sticks out far would otherwise catch
        /// on the ground ahead when walking uphill. This clears a slope of about 30 degrees, and always leaves at least the top 20 cm solid.
        /// </summary>
        /// <param name="bottom">Height of its underside, and <paramref name="top"/> of its top.</param>
        /// <param name="front">How far ahead of the walker it reaches.</param>
        public static float SolidFrom(float bottom, float top, float front) =>
            Math.Max(bottom, Math.Min(front * 0.6f, top - 0.2f));

        /// <summary>How high to hold the bottom of something this tall, metres: arms round its middle, but off the ground.</summary>
        public static float HoldHeight(float itemHeight) => Math.Min(0.8f, Math.Max(0.25f, 0.98f - itemHeight * 0.5f));
    }
}
