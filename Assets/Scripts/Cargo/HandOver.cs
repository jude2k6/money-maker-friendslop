using System;

namespace Downhill.Cargo
{
    /// <summary>
    /// The sums behind showing an item on its way into or out of someone's hands. The item itself is there at once, with
    /// its collider and everything that follows from it. Only its look takes a moment. Plain C#, so it is tested.
    /// </summary>
    public static class HandOver
    {
        /// <summary>How long it takes, seconds. A placeholder.</summary>
        public const float Seconds = 0.3f;
        /// <summary>Further than this isn't handing over but being put somewhere else, metres.</summary>
        public const float Farthest = 2.5f;

        /// <summary>How much of the way it has gone after this many seconds, 0 to 1.</summary>
        public static float Share(float time)
        {
            float t = Math.Max(0f, Math.Min(1f, time / Seconds));
            return t * t * (3f - 2f * t);
        }

        /// <summary>How much the hands are still on something they put down. They stay until it is nearly there.</summary>
        public static float LettingGo(float share)
        {
            float t = Math.Max(0f, Math.Min(1f, (share - 0.6f) / 0.4f));
            return 1f - t * t * (3f - 2f * t);
        }

        /// <summary>
        /// A place between two others, going round the person in the middle rather than through them. Everything is measured
        /// from that person, y up.
        /// </summary>
        public static void Between(float ax, float ay, float az, float bx, float by, float bz, float share, out float x, out float y, out float z)
        {
            y = ay + (by - ay) * share;
            double from = Math.Sqrt(ax * ax + az * az), to = Math.Sqrt(bx * bx + bz * bz);
            if (from < 0.15 || to < 0.15)
            {
                x = ax + (bx - ax) * share;
                z = az + (bz - az) * share;
                return;
            }
            double start = Math.Atan2(ax, az), turn = Math.Atan2(bx, bz) - start;
            turn -= 2 * Math.PI * Math.Floor((turn + Math.PI) / (2 * Math.PI));
            double at = start + turn * share, away = from + (to - from) * share;
            x = (float)(Math.Sin(at) * away);
            z = (float)(Math.Cos(at) * away);
        }
    }
}
