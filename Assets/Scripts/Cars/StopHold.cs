using System;

namespace Downhill.Cars
{
    /// <summary>
    /// What stopping means. A car braked to a stop, or stopped on the handbrake, stays there with the pedals let go, until
    /// the driver presses the gas or reverses. The brake pedal only reverses when it is pressed anew, so holding it on a
    /// slope stops the car instead of backing it up. Plain C#, so it is tested.
    /// </summary>
    public sealed class StopHold
    {
        /// <summary>The car is held where it is. Also set for one that was just put down, which waits for its driver.</summary>
        public bool On { get; set; }

        /// <summary>The brake pedal is down, and has been a brake since it was pressed.</summary>
        public bool Braking { get; private set; }

        bool wasBack;

        /// <param name="throttle">-1..1, negative for the brake and reverse pedal.</param>
        /// <param name="forwardSpeed">m/s, negative going backwards.</param>
        /// <param name="speed">In any direction, m/s.</param>
        /// <param name="free">It can't be held: it is in the air, or something is towing it.</param>
        public void Tick(float throttle, bool handbrake, float forwardSpeed, float speed, bool free)
        {
            bool gas = throttle > LampRules.Pressed, back = throttle < -LampRules.Pressed;
            // Rolling forwards it is a brake, whenever that starts.
            Braking = back && (forwardSpeed > LampRules.BrakesAbove || wasBack && Braking);
            wasBack = back;

            if (gas || back && !Braking) On = false;
            else if (!free && (handbrake || Braking) && Math.Abs(speed) < HandbrakeMath.HoldsBelow) On = true;
        }
    }
}
