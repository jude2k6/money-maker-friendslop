using System;

namespace Downhill.Menus
{
    /// <summary>
    /// Where everything on the dashboard goes, built up from the screen's bottom right corner. In MenuStyle's units, so a
    /// screen is 720 high at the biggest text, and 600 in the smallest window. Free of Unity, so it is tested.
    /// </summary>
    public sealed class DashLayout
    {
        public const float Width = 380f, Margin = 14f, Gap = 4f;
        const float SpeedWide = 200f, Bottom = 72f, Middle = 76f, StrainTall = 34f, GaugeWide = 92f, LightGap = 2f;

        public readonly Box speed, revs, slope, roll, strain, words;
        /// <summary>Brakes, engine, loose wheel, headlights and handbrake.</summary>
        public readonly Box[] lights;
        /// <summary>All of it.</summary>
        public readonly Box all;

        /// <param name="tied">There is a rope to show.</param>
        /// <param name="wordsTall">How high the lines about the car are, or 0 without any.</param>
        public DashLayout(float screenWide, float screenTall, bool tied, float wordsTall)
        {
            float left = screenWide - Margin - Width, y = screenTall - Margin - Bottom;
            speed = new Box(left + Width - SpeedWide, y, SpeedWide, Bottom);
            revs = new Box(left, y, Width - SpeedWide - Gap, Bottom);

            y -= Gap + Middle;
            slope = new Box(left, y, GaugeWide, Middle);
            roll = new Box(left + GaugeWide + Gap, y, GaugeWide, Middle);
            float from = roll.x + GaugeWide + Gap, wide = left + Width - from, half = (wide - LightGap) / 2f, tall = (Middle - 2f * LightGap) / 3f;
            Box Light(int row, bool right, bool across = false) => new Box(from + (right ? half + LightGap : 0f), y + row * (tall + LightGap), across ? wide : half, tall);
            lights = new[] { Light(0, false), Light(0, true), Light(1, false, across: true), Light(2, false), Light(2, true) };

            if (tied)
            {
                y -= Gap + StrainTall;
                strain = new Box(left, y, Width, StrainTall);
            }
            if (wordsTall > 0f)
            {
                y -= Gap + wordsTall;
                words = new Box(left, y, Width, wordsTall);
            }
            all = new Box(left, y, Width, screenTall - Margin - y);
        }

        /// <summary>
        /// Where to put something in the middle of the screen so that it stays beside the dashboard: made narrower first,
        /// and then moved to the left.
        /// </summary>
        /// <param name="wide">How wide it would like to be, and becomes.</param>
        /// <param name="least">It gets no narrower than this.</param>
        /// <returns>Its left edge.</returns>
        public static float Beside(float screenWide, ref float wide, float least)
        {
            float end = screenWide - Margin - Width - 2f * Gap, middle = screenWide / 2f;
            wide = Math.Min(wide, Math.Max(least, 2f * (end - middle)));
            return Math.Max(0f, Math.Min(middle - wide / 2f, end - wide));
        }

        /// <summary>Moves something up until it is over a box that it would run into.</summary>
        /// <returns>Its top edge.</returns>
        public static float Over(Box it, Box other) => it.Overlaps(other) ? other.y - Gap - it.tall : it.y;
    }
}
