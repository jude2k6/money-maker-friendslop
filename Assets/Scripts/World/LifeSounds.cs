using System;

namespace Downhill.World
{
    /// <summary>One-second sounds that loop: the truck's horn and falling rocks. Made from sums, as there are no recordings yet.</summary>
    public static class LifeSounds
    {
        public const int SampleRate = 22050;

        /// <summary>Two reedy notes that don't quite agree. Whole numbers of waves, so it loops cleanly.</summary>
        public static float[] Horn()
        {
            var samples = new float[SampleRate];
            for (int i = 0; i < samples.Length; i++)
            {
                double t = i / (double)SampleRate * 2 * Math.PI, sum = 0;
                for (int n = 1; n <= 7; n += 2) sum += (Math.Sin(185 * n * t) + Math.Sin(233 * n * t)) / n;
                samples[i] = (float)(sum * 0.3);
            }
            return samples;
        }

        /// <summary>A low rumble with knocks in it.</summary>
        public static float[] Rumble()
        {
            var samples = new float[SampleRate];
            var rng = new Downhill.Rules.SeededRandom(77);
            // Many quiet low notes at whole numbers of waves, so it loops too.
            for (int n = 0; n < 40; n++)
            {
                int waves = rng.Range(28, 160);
                double offset = rng.Value() * 2 * Math.PI, loud = 0.13 * Math.Sqrt(40.0 / waves);
                for (int i = 0; i < samples.Length; i++) samples[i] += (float)(loud * Math.Sin(waves * 2 * Math.PI * i / SampleRate + offset));
            }
            for (int i = 0; i < samples.Length; i++) samples[i] = Math.Max(-1f, Math.Min(1f, samples[i]));
            return samples;
        }
    }
}
