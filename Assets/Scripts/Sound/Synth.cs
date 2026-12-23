using System;
using Downhill.Rules;

namespace Downhill.Sound
{
    /// <summary>
    /// The parts that made-up sounds are put together from: noise, rings and clicks. Loops are drawn on a circle, so
    /// that whatever runs past the end carries on at the start and there is no click where they meet.
    /// Plain C#, so it is tested. Samples run from -1 to 1.
    /// </summary>
    public static class Synth
    {
        /// <summary>The loudest sample in every finished sound.</summary>
        public const float Loudest = 0.9f;

        /// <summary>Noise with everything much above a pitch taken out.</summary>
        public static float[] Noise(int rate, int length, float cutoff, int seed)
        {
            var random = new SeededRandom((ulong)seed);
            var sound = new float[length];
            float follow = 1f - (float)Math.Exp(-2 * Math.PI * cutoff / rate), a = 0f, b = 0f;
            for (int i = -rate / 20; i < length; i++) // a run-up, for the filter to settle
            {
                a += (random.Range(-1f, 1f) - a) * follow;
                b += (a - b) * follow;
                if (i >= 0) sound[i] = b;
            }
            return sound;
        }

        /// <summary>Noise between two pitches, more or less, at full level.</summary>
        public static float[] Band(int rate, int length, float from, float to, int seed)
        {
            var sound = Noise(rate, length, to, seed);
            var low = Noise(rate, length, from, seed);
            for (int i = 0; i < length; i++) sound[i] -= low[i];
            return Level(sound);
        }

        /// <summary>Makes noise that is a quarter longer than it should be into a loop of this length.</summary>
        public static float[] Join(float[] noise, int length)
        {
            int overlap = noise.Length - length;
            var loop = new float[length];
            for (int i = 0; i < length; i++)
            {
                loop[i] = noise[i];
                if (i >= overlap) continue;
                // The start fades in over what comes after the end. Square roots keep the noise equally loud throughout.
                float t = i / (float)overlap;
                loop[i] = noise[i] * (float)Math.Sqrt(t) + noise[length + i] * (float)Math.Sqrt(1f - t);
            }
            return loop;
        }

        public static float[] LoopedBand(int rate, int length, float from, float to, int seed) =>
            Join(Band(rate, length + length / 4, from, to, seed), length);

        /// <summary>Adds a note that rings and dies away. In a loop, what is left at the end carries on at the start.</summary>
        /// <param name="decay">Seconds until it is down to about a third.</param>
        public static void Ring(float[] sound, int rate, int start, double pitch, float decay, float loud, bool loop)
        {
            int length = Math.Min((int)(decay * 7 * rate), sound.Length);
            double turn = 2 * Math.PI * pitch / rate;
            for (int i = 0; i < length; i++)
            {
                int at = start + i;
                if (at >= sound.Length)
                {
                    if (!loop) return;
                    at -= sound.Length;
                }
                float t = i / (float)rate;
                float end = Math.Min(1f, (length - i) / (length * 0.1f)); // or cutting it short would click
                sound[at] += loud * end * (float)(Math.Sin(turn * i) * Math.Exp(-t / decay));
            }
        }

        /// <summary>Scatters rings about: stones, bottles, anything loose.</summary>
        public static void Scatter(float[] sound, int rate, int count, float lowest, float highest, float shortest, float longest, float loud, int seed, bool loop)
        {
            var random = new SeededRandom((ulong)seed);
            for (int i = 0; i < count; i++)
            {
                // Spread evenly with some give, as real chance leaves gaps that stand out when a loop repeats.
                float at = (i + random.Value()) / count;
                if (!loop) at *= at * 0.8f; // most of it at the start
                float high = random.Value();
                Ring(sound, rate, (int)(at * (sound.Length - 1)), lowest * Math.Pow(highest / lowest, high), random.Range(shortest, longest),
                    loud * random.Range(0.35f, 1f) * (loop ? 1f : 1f - at), loop);
            }
        }

        public static void Add(float[] sound, float[] more, float loud)
        {
            for (int i = 0; i < sound.Length && i < more.Length; i++) sound[i] += more[i] * loud;
        }

        /// <summary>Overdrives it: louder, fuller and rougher.</summary>
        public static float[] Drive(float[] sound, float hard)
        {
            Level(sound);
            for (int i = 0; i < sound.Length; i++) sound[i] = (float)Math.Tanh(sound[i] * hard);
            return sound;
        }

        public static float[] Level(float[] sound)
        {
            float peak = 0f;
            foreach (float s in sound) peak = Math.Max(peak, Math.Abs(s));
            if (peak > 0f) for (int i = 0; i < sound.Length; i++) sound[i] *= Loudest / peak;
            return sound;
        }

        /// <summary>A loop, centred round silence so that starting and stopping it doesn't thump.</summary>
        public static float[] FinishLoop(float[] sound)
        {
            double sum = 0;
            foreach (float s in sound) sum += s;
            float middle = (float)(sum / sound.Length);
            for (int i = 0; i < sound.Length; i++) sound[i] -= middle;
            return Level(sound);
        }

        /// <summary>A sound that plays once: from silence and back to it.</summary>
        public static float[] FinishShot(float[] sound, int rate)
        {
            int attack = rate / 700;
            for (int i = 0; i < attack && i < sound.Length; i++) sound[i] *= i / (float)attack;
            return Fade(Level(sound));
        }

        /// <summary>Down to silence over the last bit, or it ends in a click.</summary>
        public static float[] Fade(float[] sound)
        {
            int tail = sound.Length / 8;
            for (int i = 0; i < tail; i++) sound[sound.Length - 1 - i] *= i / (float)tail;
            return sound;
        }
    }
}
