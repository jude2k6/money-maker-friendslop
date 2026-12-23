using System;

namespace Downhill.Cars
{
    /// <summary>
    /// The noises that no machine but the host can work out, in one byte: the horn, and how often the tow rope has
    /// snapped. Snaps are counted, not flagged, as for RocketState.
    /// </summary>
    public readonly struct HornState : IEquatable<HornState>
    {
        public readonly byte packed;

        public HornState(byte packed) => this.packed = packed;

        public HornState(bool sounding, bool jammed, int snaps) =>
            packed = (byte)((sounding ? 1 : 0) | (jammed ? 2 : 0) | (snaps & 63) << 2);

        /// <summary>Its driver is on the horn.</summary>
        public bool Sounding => (packed & 1) != 0;
        /// <summary>It is stuck on, whatever the driver does.</summary>
        public bool Jammed => (packed & 2) != 0;
        /// <summary>Goes round from 63 to 0.</summary>
        public int Snaps => packed >> 2;

        public bool Equals(HornState other) => packed == other.packed;
        public override bool Equals(object obj) => obj is HornState other && Equals(other);
        public override int GetHashCode() => packed;
    }

    /// <summary>Placeholder numbers.</summary>
    public sealed class HornConfig
    {
        /// <summary>A hit that changes the car's speed by this much, m/s, may jam the horn. CarDamage's worst is 16.</summary>
        public float jamsAt = 9f;
        public float jamChance = 0.35f;
        /// <summary>How many thumps free it, and how many are forgotten each second.</summary>
        public float thumps = 5f, forgets = 0.5f;
        /// <summary>It runs its battery flat after this long, seconds.</summary>
        public float lasts = 45f;
        /// <summary>A stuck horn is at its loudest this long, and has faded to a drone by the second.</summary>
        public float blares = 3f, drones = 12f;
        /// <summary>What is left of its loudness then.</summary>
        public float drone = 0.3f;
    }

    /// <summary>
    /// A horn that a hard crash can jam on. The host runs it. Thumping the horn button over and over frees it, and so do a
    /// repair, another hard crash, or waiting until the battery is flat. Free of Unity, so it is tested.
    /// </summary>
    public sealed class HornJam
    {
        readonly HornConfig config;
        bool wasPressed, letGo = true;
        float age, thumped;

        public HornJam(HornConfig config) => this.config = config;

        public bool Jammed { get; private set; }
        public bool Sounding { get; private set; }

        /// <param name="roll">Chance, from 0 to 1.</param>
        public void Crash(float changeInSpeed, float roll)
        {
            if (!(changeInSpeed >= config.jamsAt)) return;
            if (Jammed) { if (age > 1f) Free(); } // knocked loose again. Not by the same crash
            else if (roll < config.jamChance)
            {
                Jammed = true;
                age = thumped = 0f;
            }
        }

        public void Free()
        {
            if (!Jammed) return;
            Jammed = false;
            letGo = false; // the thump that did it isn't also a honk
        }

        public void Step(float dt, bool pressed)
        {
            if (!pressed) letGo = true;
            if (Jammed)
            {
                age += dt;
                thumped = Math.Max(0f, thumped - config.forgets * dt);
                if (pressed && !wasPressed) thumped++;
                if (thumped > config.thumps - 1f || age > config.lasts) Free();
            }
            wasPressed = pressed;
            Sounding = pressed && letGo && !Jammed;
        }
    }

    /// <summary>How a horn sounds, worked out on every machine.</summary>
    public static class HornSound
    {
        /// <summary>
        /// A stuck horn blares, sags, then drones and splutters, so that nobody has to put up with it for long.
        /// </summary>
        /// <param name="seconds">Since it jammed.</param>
        /// <param name="thumped">Its driver is hitting it now, which it doesn't like.</param>
        public static void Stuck(float seconds, bool thumped, HornConfig config, out float loudness, out float pitch)
        {
            seconds = seconds > 0f ? seconds : 0f;
            float faded = EngineSound.Clean((seconds - config.blares) / (config.drones - config.blares));
            float flat = EngineSound.Clean((seconds - config.drones) / (config.lasts - config.drones));
            loudness = (1f - faded * (1f - config.drone)) * (1f - 0.8f * flat);
            pitch = 1f - 0.12f * faded - 0.3f * flat + 0.02f * (1f + 2f * faded) * (float)Math.Sin(seconds * 7.0);
            // Cuts out now and then, more as it goes on.
            double splutter = Math.Sin(seconds * 2.3) + Math.Sin(seconds * 5.9 + 1) + Math.Sin(seconds * 11.7 + 2);
            if (splutter < -2.2 + 2.6 * faded) loudness *= 0.08f;
            if (thumped) { loudness *= 0.55f; pitch *= 1.25f; }
        }

        /// <summary>Leaning on a horn gets quieter too, down to half.</summary>
        public static float Held(float seconds) => 1f - 0.5f * EngineSound.Clean((seconds - 1.5f) / 4f);
    }
}
