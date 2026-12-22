using System;

namespace Downhill.Rules.Mountain
{
    /// <summary>
    /// Noise built on an integer hash. Unity's PerlinNoise needs UnityEngine and doesn't promise
    /// the same values on every platform.
    /// </summary>
    internal static class MapNoise
    {
        /// <summary>A fixed random value from 0 (included) to 1 (excluded) for a grid cell.</summary>
        public static double Hash(ulong seed, int x, int z)
        {
            ulong h = seed ^ ((ulong)(uint)x << 32 | (uint)z);
            h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
            h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
            return ((h ^ (h >> 31)) >> 11) * (1.0 / (1UL << 53));
        }

        /// <summary>Smooth noise from -0.5 to 0.5 with features about cellSize across.</summary>
        public static double Smooth(ulong seed, double x, double z, double cellSize)
        {
            x /= cellSize; z /= cellSize;
            int ix = (int)Math.Floor(x), iz = (int)Math.Floor(z);
            double u = SmoothStep(x - ix), v = SmoothStep(z - iz);
            double near = Lerp(Hash(seed, ix, iz), Hash(seed, ix + 1, iz), u);
            double far = Lerp(Hash(seed, ix, iz + 1), Hash(seed, ix + 1, iz + 1), u);
            return Lerp(near, far, v) - 0.5;
        }

        public static double Lerp(double a, double b, double t) => a + (b - a) * t;

        /// <summary>Eases from 0 to 1, clamping t.</summary>
        public static double SmoothStep(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }
    }
}
