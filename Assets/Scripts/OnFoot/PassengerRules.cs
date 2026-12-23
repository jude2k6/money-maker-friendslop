using System;

namespace Downhill.OnFoot
{
    /// <summary>
    /// A passenger grabbing the wheel: one short tug to a side, and then a wait before the next. The host decides, so
    /// pressing the button faster does nothing. The numbers are placeholders.
    /// </summary>
    public sealed class WheelGrab
    {
        /// <summary>Share of full steering that a tug adds to the driver's.</summary>
        public const float Pull = 0.35f;
        public const float Seconds = 0.6f;
        /// <summary>From the start of one tug to the next.</summary>
        public const float Wait = 5f;

        float left, wait, side;

        public bool Active => left > 0f;
        /// <summary>What it adds to the steering now. Negative is left.</summary>
        public float Steer => Active ? side * Pull : 0f;

        /// <param name="towards">-1 to 1. They have to lean one way or the other to pull that way.</param>
        public bool TryGrab(float towards)
        {
            if (wait > 0f || !(Math.Abs(towards) >= 0.3f)) return false; // NaN too
            side = Math.Sign(towards);
            left = Seconds;
            wait = Wait;
            return true;
        }

        public void Tick(float dt)
        {
            left = Math.Max(0f, left - dt);
            wait = Math.Max(0f, wait - dt);
        }

        /// <summary>They are gone, but whoever sits there next still has to wait.</summary>
        public void LetGo() => left = 0f;
    }

    /// <summary>
    /// How well someone on a car's roof is holding on. One hard hit throws them off, and several lesser ones in a row
    /// do too. The numbers are placeholders.
    /// </summary>
    public sealed class RoofGrip
    {
        /// <summary>Changes in the car's speed from one hit, m/s: too little to notice, and enough to throw anyone off. The most is the same as for cargo up there.</summary>
        public const float Shrugs = 2f, Throws = 6f;
        /// <summary>Share of a full grip got back each second.</summary>
        public const float Recovers = 0.2f;
        /// <summary>The car leaning further than this throws them off, as the cosine of the angle (60 degrees).</summary>
        public const float MostLean = 0.5f;

        /// <summary>1 is a full grip, and at 0 they are off.</summary>
        public float Left { get; private set; } = 1f;

        /// <summary>True if that was too much.</summary>
        public bool Hit(float changeInSpeed)
        {
            if (!(changeInSpeed > Shrugs)) return false; // NaN too
            Left = Math.Max(0f, Left - (changeInSpeed - Shrugs) / (Throws - Shrugs));
            return Left <= 0f;
        }

        public void Tick(float dt) => Left = Math.Min(1f, Left + Recovers * dt);
        public void Reset() => Left = 1f;
    }
}
