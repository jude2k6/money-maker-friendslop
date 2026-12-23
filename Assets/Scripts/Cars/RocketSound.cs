using System;
using Downhill.Rules;

namespace Downhill.Cars
{
    /// <summary>
    /// Makes the rocket booster's sounds from noise: a roar that loops, a cough as it dies and a bang as it relights.
    /// Plain C#, so it is tested. Samples run from -1 to 1.
    /// </summary>
    public static class RocketSound
    {
        const float Loudest = 0.9f;

        /// <summary>Loops without a click.</summary>
        public static float[] Roar(int rate, float seconds)
        {
            int length = (int)(rate * seconds), overlap = length / 4;
            var noise = Rumble(rate, length + overlap, 420f, 1);
            var loop = new float[length];
            for (int i = 0; i < length; i++)
            {
                loop[i] = noise[i];
                if (i >= overlap) continue;
                // The start fades in over what comes after the end. Square roots keep the noise equally loud throughout.
                float t = i / (float)overlap;
                loop[i] = noise[i] * (float)Math.Sqrt(t) + noise[length + i] * (float)Math.Sqrt(1f - t);
            }
            return Level(loop);
        }

        /// <summary>Two or three sputters, dying away.</summary>
        public static float[] Cough(int rate)
        {
            int length = (int)(rate * 0.45f);
            var sound = Rumble(rate, length, 700f, 2);
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                sound[i] *= (float)(Math.Exp(-t * 7f) * Math.Pow(Math.Max(0, Math.Cos(t * 2 * Math.PI * 9)), 2));
            }
            return Fade(Level(sound));
        }

        /// <summary>A crack on top of a falling thump.</summary>
        public static float[] Bang(int rate)
        {
            int length = (int)(rate * 0.9f);
            var sound = Rumble(rate, length, 2500f, 3);
            double phase = 0;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                phase += 2 * Math.PI * (38 + 90 * Math.Exp(-t * 18)) / rate;
                sound[i] = (float)(sound[i] * 2.5 * Math.Exp(-t * 11) + Math.Sin(phase) * Math.Exp(-t * 5));
            }
            return Fade(Level(sound));
        }

        /// <summary>Noise with everything much above a pitch taken out.</summary>
        static float[] Rumble(int rate, int length, float cutoff, int seed)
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

        static float[] Level(float[] sound)
        {
            float peak = 0f;
            foreach (float s in sound) peak = Math.Max(peak, Math.Abs(s));
            if (peak > 0f) for (int i = 0; i < sound.Length; i++) sound[i] *= Loudest / peak;
            return sound;
        }

        /// <summary>Down to silence over the last bit, or it ends in a click.</summary>
        static float[] Fade(float[] sound)
        {
            int tail = sound.Length / 8;
            for (int i = 0; i < tail; i++) sound[sound.Length - 1 - i] *= i / (float)tail;
            return sound;
        }
    }
}
