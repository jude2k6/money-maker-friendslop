using System;
using Downhill.Sound;

namespace Downhill.Cars
{
    /// <summary>
    /// Makes the rocket booster's sounds from noise: a roar that loops, a cough as it dies and a bang as it relights.
    /// Plain C#, so it is tested. Samples run from -1 to 1.
    /// </summary>
    public static class RocketSound
    {
        /// <summary>Loops without a click.</summary>
        public static float[] Roar(int rate, float seconds)
        {
            int length = (int)(rate * seconds), overlap = length / 4;
            return Synth.Level(Synth.Join(Synth.Noise(rate, length + overlap, 420f, 1), length));
        }

        /// <summary>Two or three sputters, dying away.</summary>
        public static float[] Cough(int rate)
        {
            int length = (int)(rate * 0.45f);
            var sound = Synth.Noise(rate, length, 700f, 2);
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                sound[i] *= (float)(Math.Exp(-t * 7f) * Math.Pow(Math.Max(0, Math.Cos(t * 2 * Math.PI * 9)), 2));
            }
            return Synth.Fade(Synth.Level(sound));
        }

        /// <summary>A crack on top of a falling thump.</summary>
        public static float[] Bang(int rate)
        {
            int length = (int)(rate * 0.9f);
            var sound = Synth.Noise(rate, length, 2500f, 3);
            double phase = 0;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                phase += 2 * Math.PI * (38 + 90 * Math.Exp(-t * 18)) / rate;
                sound[i] = (float)(sound[i] * 2.5 * Math.Exp(-t * 11) + Math.Sin(phase) * Math.Exp(-t * 5));
            }
            return Synth.Fade(Synth.Level(sound));
        }
    }
}
