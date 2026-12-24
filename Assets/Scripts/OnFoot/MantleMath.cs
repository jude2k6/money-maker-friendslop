using System;

namespace Downhill.OnFoot
{
    /// <summary>
    /// The sums behind pulling yourself up on to a ledge. Plain C#, so they are tested. PlayerWalker looks for the ledge and
    /// for room on top of it. ALL PLACEHOLDERS, never playtested.
    /// </summary>
    public static class MantleMath
    {
        /// <summary>The highest ledge, metres above the ground they jump from. Lower ones than WalkMath.StepHeight are walked up.</summary>
        public const float Highest = 1.1f;
        /// <summary>Carrying this much or more, kg, they can't.</summary>
        public const float TooHeavy = 30f;
        /// <summary>How long it takes, from start to standing.</summary>
        public const float Seconds = 0.55f;
        /// <summary>How near the ledge has to be, metres in front of them: when they jump, and once in the air.</summary>
        public const float ReachStanding = 0.45f, ReachInAir = 0.15f;
        /// <summary>How long after jumping they can still catch one, seconds, and how fast they may be falling by then, m/s.</summary>
        public const float CatchFor = 0.8f, CatchFalling = 4f;
        /// <summary>Something that moves faster than this, m/s, is no ledge, and something that starts to go faster than the second throws them off it.</summary>
        public const float Still = 0.3f, ThrowsOff = 1f;
        /// <summary>This far from where they should be, metres, something has pushed them away and it is over.</summary>
        public const float Astray = 0.35f;

        /// <summary>Whether something is a ledge for them.</summary>
        /// <param name="aboveGround">How high its top is above the ground they jumped from.</param>
        /// <param name="aboveFeet">And above their feet as they are now.</param>
        /// <param name="topAngle">How steep its top is, degrees.</param>
        /// <param name="inAir">They have already jumped, so even a low one is worth catching.</param>
        public static bool IsLedge(float aboveGround, float aboveFeet, float topAngle, float maxSlope, bool inAir) =>
            aboveGround <= Highest && aboveFeet > (inAir ? 0.1f : WalkMath.StepHeight) && topAngle <= maxSlope;

        /// <summary>How much of the way up they are, 0 to 1. All of it before they are over the edge.</summary>
        public static float Up(float through) => Smooth(through / 0.6f);

        /// <summary>How much of the way forwards.</summary>
        public static float Over(float through) => Smooth((through - 0.5f) / 0.5f);

        static float Smooth(float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return t * t * (3f - 2f * t);
        }
    }
}
