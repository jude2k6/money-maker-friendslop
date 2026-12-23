using System;

namespace Downhill.World
{
    /// <summary>One-second sounds that loop: the truck's horn, falling rocks and an upset pig. Made from sums, as there are no recordings yet.</summary>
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

        /// <summary>Two squeals and a snort's worth of quiet, looping.</summary>
        public static float[] Squeal()
        {
            var samples = new float[SampleRate];
            var rng = new Downhill.Rules.SeededRandom(31);
            double phase = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                double t = i / (double)SampleRate, into = t < 0.5 ? t / 0.42 : (t - 0.5) / 0.3;
                if (into >= 1) continue;
                // Up and back down, with a rasp on it.
                double shape = Math.Sin(into * Math.PI);
                phase += 2 * Math.PI * (700 + 900 * shape + 60 * Math.Sin(t * 2 * Math.PI * 38)) / SampleRate;
                double voice = Math.Sin(phase) + 0.5 * Math.Sin(2 * phase) + 0.35 * Math.Sin(3 * phase) + rng.Range(-0.25f, 0.25f);
                samples[i] = (float)(voice * 0.42 * Math.Sqrt(shape));
            }
            return samples;
        }

        /// <summary>How loudly a crated animal complains, 0 to 1: a grumble when all is well, and more the worse its crate gets.</summary>
        /// <param name="breaksAt">The condition its crate gives way at.</param>
        public static float SquealVolume(float condition, float breaksAt)
        {
            float worry = Math.Max(0f, Math.Min(1f, (1f - condition) / Math.Max(0.01f, 1f - breaksAt)));
            return 0.06f + 0.94f * worry;
        }
    }
}
