using System;

namespace Downhill.Menus
{
    /// <summary>The sound of money: a till's drawer, then its bell. Plain C#, so it is tested. Samples run from -1 to 1.</summary>
    public static class KaChing
    {
        public static float[] Samples(int rate)
        {
            const double drawer = 0.09, length = 0.9;
            var sound = new float[(int)(rate * length)];
            var random = new Downhill.Rules.SeededRandom(5);
            for (int i = 0; i < sound.Length; i++)
            {
                double t = i / (double)rate, s = random.Range(-1f, 1f) * 0.5 * Math.Exp(-t * 60);
                double bell = t - drawer;
                // Two strikes close together. A bell's overtones aren't whole multiples, which is what makes it a bell.
                if (bell > 0) s += Strike(bell, 1760) + 0.8 * Strike(bell - 0.07, 2217);
                sound[i] = (float)Math.Max(-1, Math.Min(1, s * Math.Min(1, (length - t) * 20))); // to silence, or it ends in a click
            }
            return sound;
        }

        static double Strike(double t, double pitch)
        {
            if (t <= 0) return 0;
            double w = 2 * Math.PI * pitch * t;
            return 0.4 * (Math.Sin(w) * Math.Exp(-t * 6) + 0.5 * Math.Sin(w * 2.76) * Math.Exp(-t * 11) + 0.25 * Math.Sin(w * 5.4) * Math.Exp(-t * 20));
        }
    }
}
