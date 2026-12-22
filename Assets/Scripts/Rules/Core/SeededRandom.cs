using System;

namespace Downhill.Rules
{
    /// <summary>
    /// Random numbers that are the same for a given seed on every machine and runtime, so the host
    /// can send one seed and every client builds the same mountain. System.Random makes no such
    /// promise between runtimes. The generator is SplitMix64.
    /// </summary>
    public sealed class SeededRandom
    {
        ulong state;

        public SeededRandom(ulong seed) => state = seed;

        public ulong NextULong()
        {
            ulong z = state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>0 (included) to 1 (excluded).</summary>
        public float Value() => (NextULong() >> 40) * (1f / (1 << 24));

        public float Range(float min, float max) => min + (max - min) * Value();

        /// <summary>min (included) to max (excluded).</summary>
        public int Range(int min, int max)
        {
            if (max <= min) throw new ArgumentOutOfRangeException(nameof(max), "max must be above min.");
            return (int)(min + (long)(NextULong() % (ulong)((long)max - min)));
        }

        public bool Chance(float probability) => Value() < probability;

        /// <summary>A separate stream for a named part of the world, so adding rolls to one part doesn't reshuffle the others.</summary>
        public static SeededRandom Stream(ulong seed, int stream) =>
            new SeededRandom(new SeededRandom(seed ^ ((ulong)(uint)stream * 0xD6E8FEB86659FD93UL)).NextULong());
    }
}
