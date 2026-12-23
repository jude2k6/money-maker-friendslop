using System;

namespace Downhill.Cars
{
    /// <summary>
    /// What everyone needs to know to see and hear the rocket booster, in one byte. Bangs are counted, not flagged,
    /// so one is never missed or repeated however the updates arrive.
    /// </summary>
    public readonly struct RocketState : IEquatable<RocketState>
    {
        public readonly byte packed;

        public RocketState(byte packed) => this.packed = packed;

        /// <summary>Lit and pushing.</summary>
        public bool Burning => (packed & 1) != 0;
        /// <summary>Died, with the driver still asking for power.</summary>
        public bool CutOut => (packed & 2) != 0;
        /// <summary>How many times it has relit with a bang. Goes round from 63 to 0.</summary>
        public int Bangs => packed >> 2;

        public RocketState Next(bool throttle, bool cutOut, bool bang) =>
            new RocketState((byte)(((Bangs + (bang ? 1 : 0)) & 63) << 2 | (throttle && cutOut ? 2 : 0) | (throttle && !cutOut ? 1 : 0)));

        public bool Equals(RocketState other) => packed == other.packed;
        public override bool Equals(object obj) => obj is RocketState other && Equals(other);
        public override int GetHashCode() => packed;
    }
}
