using System;

namespace Downhill.OnFoot
{
    /// <summary>
    /// The rules for giving a teammate a hand: pulling them up a ledge or a steep bank, or helping them up when they lie on
    /// the ground. HelpingHand finds the places. Plain C#, so it is tested. ALL PLACEHOLDERS, never playtested.
    /// </summary>
    public static class HelpMath
    {
        /// <summary>How much higher than the teammate the helper stands, metres. Less can be climbed or walked up alone.</summary>
        public const float Lowest = 0.5f, Highest = 2f;
        /// <summary>How far apart they can be along the ground, metres, for a pull up, and for someone who is lying down.</summary>
        public const float Across = 1.8f, AcrossLying = 1.5f;
        /// <summary>Someone lying down is about level with the helper, metres.</summary>
        public const float LevelLying = 1.2f;
        /// <summary>How much further apart they may get once they hold on, metres, and how far the helper may step.</summary>
        public const float Slack = 0.4f, HelperSteps = 0.5f;
        /// <summary>The button is held for this long before a hand is offered, seconds, so a tap that does nothing else still does nothing.</summary>
        public const float HoldFor = 0.2f;
        /// <summary>From taking the hand to the pull. The teammate can see it coming, and walk away.</summary>
        public const float TakesHold = 0.25f;
        /// <summary>It is over after this long, seconds, whatever happens.</summary>
        public const float MostSeconds = 2f;
        /// <summary>Nobody can take the same teammate's hand for this long afterwards, seconds, and for longer if they pulled away.</summary>
        public const float Again = 1f, AfterRefusal = 3f;
        /// <summary>The teammate comes up this near to the helper, metres, and about level with them.</summary>
        public const float Beside = 0.7f, Level = 0.4f;
        /// <summary>Carrying this much or more, kg, nobody can be pulled up. The same as for climbing alone.</summary>
        public const float TooHeavy = MantleMath.TooHeavy;

        /// <summary>How long the way up takes, seconds. Longer with something in their arms.</summary>
        public static float PullSeconds(float kg) => 0.9f * (1f + Math.Max(0f, kg) / 60f);

        /// <summary>With a hand, someone gets up after this long on the ground, seconds, and even while they still slide a little, m/s. See WalkMath.ShouldGetUp.</summary>
        public const float UpAfter = 0.7f, UpSpeed = 1.5f, HandFor = 0.3f;

        /// <summary>Whether someone who lies on the ground gets up sooner because of the hand they are given.</summary>
        /// <param name="handFor">How long they have had it, seconds.</param>
        public static bool GetsUpSooner(float secondsDown, float speed, float handFor) => secondsDown > UpAfter && handFor >= HandFor && speed < UpSpeed;

        /// <summary>Whether a teammate on their feet is in reach to be pulled up.</summary>
        /// <param name="up">How much higher the helper stands.</param>
        public static bool InReach(float up, float across) => up >= Lowest && up <= Highest && across <= Across && across > 0.3f;

        /// <summary>Whether someone goes any other way than towards their helper, which ends it. Standing still is agreeing to it.</summary>
        /// <param name="toX">Towards the helper, along the ground.</param>
        public static bool PullsAway(float moveX, float moveZ, float toX, float toZ)
        {
            float move = Length(moveX, moveZ), to = Length(toX, toZ);
            if (move < 0.2f) return false;
            return to < 0.01f || moveX * toX + moveZ * toZ < 0.3f * move * to;
        }

        /// <summary>
        /// Whether the ground between them can't simply be walked up, which is when a hand is any use.
        /// </summary>
        /// <param name="heights">Of the ground, evenly spaced from the teammate to the helper.</param>
        /// <param name="spacing">Metres.</param>
        public static bool NeedsHand(float[] heights, int count, float spacing, float maxSlope)
        {
            float steepest = (float)Math.Tan(maxSlope * Math.PI / 180) * spacing;
            for (int i = 1; i < count; i++)
                if (heights[i] - heights[i - 1] > Math.Max(steepest, spacing < 0.3f ? WalkMath.StepHeight : 0f)) return true;
            // Steep, but no single step of it is higher than they can walk up.
            for (int i = 2; i < count; i++)
                if (heights[i] - heights[i - 2] > Math.Max(2f * steepest, WalkMath.StepHeight)) return true;
            return false;
        }

        /// <summary>Why a hand is let go of. Knocks, seats, menus and the rest are HelpingHand's to see.</summary>
        public static bool Holds(float seconds, float up, float across, float helperMoved, bool lying)
        {
            float most = (lying ? AcrossLying : Across) + Slack;
            return seconds < MostSeconds && across <= most && Math.Abs(up) <= (lying ? LevelLying : Highest) + Slack && helperMoved <= HelperSteps;
        }

        static float Length(float a, float b) => (float)Math.Sqrt(a * a + b * b);
    }
}
