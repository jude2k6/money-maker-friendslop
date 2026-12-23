using System;

namespace Downhill.Cars
{
    /// <summary>
    /// Where rust has eaten through the paint. Plain C#, so it is tested. u and v run from 0 to 1 across a square
    /// that repeats without a seam.
    /// </summary>
    public static class RustPattern
    {
        /// <summary>How rusted it is here: 0 is sound paint and 1 all rust.</summary>
        public static float At(float u, float v)
        {
            // Big patches with ragged edges, and freckles.
            float patches = 0.6f * Noise(u, v, 5, 1) + 0.28f * Noise(u, v, 13, 2) + 0.12f * Noise(u, v, 41, 3);
            float amount = Clamp((patches - 0.5f) / 0.08f);
            float freckles = Clamp((Noise(u, v, 67, 4) - 0.76f) / 0.08f);
            return Math.Max(amount, freckles);
        }

        /// <summary>How dark the rust is here, 0 to 1.</summary>
        public static float Shade(float u, float v) => Noise(u, v, 23, 5);

        static float Clamp(float x) => x < 0f ? 0f : x > 1f ? 1f : x;

        // Smoothly blended random values on a grid that wraps round.
        static float Noise(float u, float v, int cells, int seed)
        {
            float x = u * cells, y = v * cells;
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            float fx = Smooth(x - ix), fy = Smooth(y - iy);
            float low = Hash(ix, iy, cells, seed) * (1f - fx) + Hash(ix + 1, iy, cells, seed) * fx;
            float high = Hash(ix, iy + 1, cells, seed) * (1f - fx) + Hash(ix + 1, iy + 1, cells, seed) * fx;
            return low * (1f - fy) + high * fy;
        }

        static float Smooth(float t) => t * t * (3f - 2f * t);

        static float Hash(int x, int y, int cells, int seed)
        {
            unchecked
            {
                x = (x % cells + cells) % cells;
                y = (y % cells + cells) % cells;
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65536f;
            }
        }
    }
}
