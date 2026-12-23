using System;
using Downhill.Rules;
using Downhill.Rules.Mountain;

namespace Downhill.World
{
    /// <summary>The storm's wind and the look of its clouds, made from noise as there are no recordings or pictures. Free of Unity, so it is tested.</summary>
    public static class StormSound
    {
        const float Loudest = 0.9f;

        /// <summary>A low roar with a howl over it that rises and falls. Loops without a click.</summary>
        public static float[] Wind(int rate, int seconds)
        {
            int length = rate * seconds, overlap = length / 4;
            var random = new SeededRandom(41);
            var noise = new float[length + overlap];
            float smooth = 0f, low = 0f, howl = 0f, band = 0f;
            float dull = 1f - (float)Math.Exp(-2 * Math.PI * 260 / rate);
            for (int i = -rate / 10; i < noise.Length; i++) // a run-up, for the filters to settle
            {
                // Whole numbers of waves, so both ends of the loop have the same wind.
                double turn = 2 * Math.PI * i / length;
                float gust = (float)(0.65 + 0.2 * Math.Sin(turn) + 0.15 * Math.Sin(3 * turn + 1));
                float pitch = 480f + 130f * (float)Math.Sin(2 * turn + 2) + 60f * (float)Math.Sin(5 * turn);

                float white = random.Range(-1f, 1f);
                smooth += (white - smooth) * dull;
                low += (smooth - low) * dull;
                float tune = 2f * (float)Math.Sin(Math.PI * pitch / rate); // a filter that rings at the howl's pitch
                howl += tune * band;
                band += tune * (white - howl - 0.08f * band);
                if (i >= 0) noise[i] = gust * low + 0.035f * gust * gust * band;
            }

            var loop = new float[length];
            float peak = 1e-6f;
            for (int i = 0; i < length; i++)
            {
                float t = Math.Min(1f, i / (float)overlap);
                loop[i] = noise[i] * (float)Math.Sqrt(t); // square roots keep it equally loud throughout
                if (i < overlap) loop[i] += noise[length + i] * (float)Math.Sqrt(1f - t);
                peak = Math.Max(peak, Math.Abs(loop[i]));
            }
            for (int i = 0; i < length; i++) loop[i] *= Loudest / peak;
            return loop;
        }
    }

    /// <summary>How thick the storm's cloud is, as a picture that repeats.</summary>
    public static class StormCloud
    {
        public const int Size = 128;

        /// <summary>0.35 to 1.</summary>
        public static float Thickness(int x, int y)
        {
            double sum = 0, most = 0, loud = 1;
            for (int cells = 4; cells <= 32; cells *= 2, loud *= 0.55)
            {
                sum += loud * Tiled(cells, x / (double)Size * cells, y / (double)Size * cells);
                most += loud;
            }
            return (float)(0.35 + 0.65 * MapNoise.SmoothStep((sum / most - 0.25) * 2));
        }

        static double Tiled(int cells, double x, double y)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            double u = MapNoise.SmoothStep(x - ix), v = MapNoise.SmoothStep(y - iy);
            double At(int cx, int cy) => MapNoise.Hash((ulong)cells, cx % cells, cy % cells);
            return MapNoise.Lerp(
                MapNoise.Lerp(At(ix, iy), At(ix + 1, iy), u),
                MapNoise.Lerp(At(ix, iy + 1), At(ix + 1, iy + 1), u), v);
        }
    }
}
