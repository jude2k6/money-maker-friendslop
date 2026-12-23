using System;

namespace Downhill.Cars
{
    /// <summary>
    /// What a smashed windshield hides from its driver: a frosted patch round where it was hit, with cracks and
    /// rings running out from it. Plain C#, so it is tested. x and y run from 0 to 1 across the view, y upwards.
    /// </summary>
    public static class CrackPattern
    {
        // Off to one side and a little high, so the road straight ahead stays in view.
        const float HitX = 0.7f, HitY = 0.6f;
        const int Spokes = 13;
        const float ViewShape = 16f / 9f;

        /// <summary>How solid the glass is here, 0 for clear.</summary>
        public static float At(float x, float y, float severity)
        {
            if (!(severity > 0f)) return 0f;
            severity = Math.Min(severity, 1f);
            float dx = (x - HitX) * ViewShape, dy = y - HitY;
            float distance = (float)Math.Sqrt(dx * dx + dy * dy);
            float frost = 0.1f + 0.24f * severity, reach = 0.2f + 0.75f * severity;
            if (distance >= reach) return 0f;

            // Which two spokes it lies between, and how far from the nearer one.
            float turn = (float)(Math.Atan2(dy, dx) / (2 * Math.PI) + 0.5) * Spokes;
            int spoke = (int)Math.Floor(turn + 0.5f);
            float bend = 0.12f * (float)Math.Sin(distance * 23f + spoke % Spokes * 2.4f);
            float aside = Math.Abs(turn - spoke - bend) * 2f * (float)Math.PI / Spokes * distance;
            float length = reach * (0.55f + 0.45f * Hash(spoke % Spokes, 1));
            float crack = distance < length && aside < 0.0035f ? 0.8f : 0f;

            // Rings are straight between spokes, like a web, and broken here and there.
            float across = turn - (float)Math.Floor(turn);
            float ringDistance = distance * (1f + 0.045f * (1f - 4f * (across - 0.5f) * (across - 0.5f)));
            int ring = (int)Math.Round(ringDistance / 0.085f);
            bool whole = ring > 0 && Hash((int)Math.Floor(turn) % Spokes, ring + 5) < 0.7f;
            if (whole && distance < reach * 0.8f && Math.Abs(ringDistance - ring * 0.085f) < 0.003f) crack = 0.7f;

            float solid = distance < frost ? 0.75f * (1f - distance / frost * 0.6f) : 0f;
            return Math.Max(crack, solid);
        }

        static float Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)(a * 374761393 + b * 668265263);
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65536f;
            }
        }
    }
}
