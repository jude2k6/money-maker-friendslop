using System;

namespace Downhill.Cars
{
    /// <summary>A car's lamps as bits, which is also how NetworkCar sends them. Only add to the end. The last two are the dashboard's: the car stays where it stopped, and the handbrake is pulled.</summary>
    [Flags]
    public enum Lamps : byte { None = 0, Headlights = 1, Brake = 2, Reverse = 4, Held = 8, Handbrake = 16 }

    /// <summary>
    /// When the brake and reversing lamps are lit, from what the pedals say and how the car is moving. CarController
    /// brakes and reverses by the same sum. Plain C#, so it is tested.
    /// </summary>
    public static class LampRules
    {
        /// <summary>Faster than this one way, m/s, pressing the other way brakes. Slower, it drives that way.</summary>
        public const float BrakesAbove = 1f;
        /// <summary>Less than this on the brake pedal is a trigger resting.</summary>
        public const float Pressed = 0.05f;

        /// <param name="throttle">-1..1, negative for the brake and reverse pedal.</param>
        /// <param name="forwardSpeed">m/s, negative going backwards.</param>
        public static bool Braking(float throttle, float forwardSpeed) =>
            (throttle < 0f && forwardSpeed > BrakesAbove) || (throttle > 0f && forwardSpeed < -BrakesAbove);

        /// <summary>
        /// The two lamps the driving decides. A car nobody is at the wheel of has its pedals and handbrake let go, so a
        /// parked one is dark.
        /// </summary>
        /// <param name="stopping">The brake pedal has been a brake since it was pressed, so it doesn't reverse (StopHold).</param>
        public static Lamps Of(float throttle, bool handbrake, float forwardSpeed, bool stopping = false)
        {
            var lamps = Lamps.None;
            if (handbrake || stopping || Math.Abs(throttle) > Pressed && Braking(throttle, forwardSpeed)) lamps |= Lamps.Brake;
            if (!stopping && throttle < -Pressed && forwardSpeed <= BrakesAbove) lamps |= Lamps.Reverse;
            return lamps;
        }
    }
}
