using System;

namespace Downhill.Controls
{
    /// <summary>
    /// The arithmetic behind driving input, kept free of UnityEngine so Tools/run-tests.sh can
    /// check it outside the editor.
    /// </summary>
    public static class DriveMath
    {
        /// <summary>
        /// Stick steering response: sign(x) * |x|^curve. A curve of 1 is linear; higher values
        /// give finer control near the centre while still reaching full lock at the edge.
        /// </summary>
        public static float ShapeSteer(float x, float curve)
        {
            if (float.IsNaN(x)) return 0f;
            x = Clamp(x, -1f, 1f);
            if (curve <= 0f || float.IsNaN(curve)) curve = 1f;
            return Math.Sign(x) * (float)Math.Pow(Math.Abs(x), curve);
        }

        /// <summary>
        /// Combined throttle from the two pedals: accelerate pushes towards +1, brake towards -1
        /// (the car brakes, then reverses). Holding both cancels out, as it did before rebinding.
        /// </summary>
        public static float Throttle(float accelerate, float brake) => Clamp(Sanitize(accelerate) - Sanitize(brake), -1f, 1f);

        /// <summary>Whichever value is further from zero, so a light touch on one device doesn't mask a full press on another.</summary>
        public static float Strongest(float a, float b) => Math.Abs(b) > Math.Abs(a) ? b : a;

        public static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;

        static float Sanitize(float v) => float.IsNaN(v) ? 0f : v;
    }
}
