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

    /// <summary>
    /// Makes keys, which are only ever on or off, turn the wheel and press the accelerator over a moment. Sticks and
    /// triggers do that by themselves and pass straight through. Placeholder numbers.
    /// </summary>
    public sealed class KeyRamp
    {
        /// <summary>How fast keys turn the wheel, in full turns a second: when slow, at speed, and back to the middle.</summary>
        public const float TurnSlow = 5f, TurnFast = 3.5f, Return = 8f;
        /// <summary>What counts as slow and as at speed, m/s.</summary>
        public const float SlowSpeed = 5f, FastSpeed = 20f;
        /// <summary>Seconds for the accelerator to go all the way down. Letting go and braking are instant.</summary>
        public const float PedalSeconds = 0.15f;

        public float Steer { get; private set; }
        public float Throttle { get; private set; }
        /// <summary>Keys steered last, not a stick.</summary>
        public bool ByKeys { get; private set; }

        public void Reset()
        {
            Steer = Throttle = 0f;
            ByKeys = false;
        }

        /// <summary>One frame. The speed is the car's own, negative when it rolls backwards.</summary>
        public void Tick(float steer, bool steerKeys, float throttle, bool throttleKeys, float forwardSpeed, float dt)
        {
            if (steerKeys) ByKeys = true;
            else if (steer != 0f) ByKeys = false;
            Steer = ByKeys ? Turn(Steer, steer, Math.Abs(forwardSpeed), dt) : steer;

            // While it rolls backwards the accelerator is the brake.
            bool eased = throttleKeys && throttle > 0f && forwardSpeed > -1f;
            Throttle = eased ? Math.Min(throttle, Math.Max(0f, Throttle) + dt / PedalSeconds) : throttle;
        }

        static float Turn(float from, float to, float speed, float dt)
        {
            bool back = from != 0f && (from * to < 0f || Math.Abs(to) < Math.Abs(from));
            float share = DriveMath.Clamp((speed - SlowSpeed) / (FastSpeed - SlowSpeed), 0f, 1f);
            float step = (back ? Return : TurnSlow + (TurnFast - TurnSlow) * share) * dt;
            if (from * to < 0f) to = 0f; // through the middle first
            return Math.Abs(to - from) <= step ? to : from + Math.Sign(to - from) * step;
        }
    }
}
