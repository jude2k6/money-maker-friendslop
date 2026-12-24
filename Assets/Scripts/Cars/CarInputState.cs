using System;

namespace Downhill.Cars
{
    /// <summary>
    /// Everything a driver can do in one tick. Kept as a plain struct so the same data can come
    /// from the local keyboard, a network client, or a bot.
    /// </summary>
    [Serializable]
    public struct CarInputState
    {
        /// <summary>-1..1. Forward drives, back brakes then reverses.</summary>
        public float throttle;

        /// <summary>-1..1. Negative is left.</summary>
        public float steer;

        /// <summary>Keys steered last, not a stick, so the wheel springs back faster.</summary>
        public bool keySteering;

        public bool handbrake;

        /// <summary>One-shot: attach or detach the tow rope.</summary>
        public bool towPressed;

        /// <summary>One-shot: flip the car upright where it is.</summary>
        public bool resetPressed;

        /// <summary>One-shot: switch the lights on or off.</summary>
        public bool lightsPressed;

        /// <summary>One-shot: get out of the car.</summary>
        public bool usePressed;

        /// <summary>Held: sounding the horn. The car's physics ignores it, and CarHorn doesn't.</summary>
        public bool horn;

        /// <summary>Held: talking on the CB. The car's physics ignores it.</summary>
        public bool talk;
    }
}
