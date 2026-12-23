using System;

namespace Downhill.Cargo
{
    /// <summary>
    /// The price of a cargo rack: what is on the roof catches on branches when the car passes close to a tree at
    /// speed. A light brush tugs at the car, and a hard one takes the item off. Plain C#, so it is tested.
    /// </summary>
    public static class CargoSnag
    {
        // Placeholders, never playtested.
        /// <summary>Slower than this, m/s, branches just bend out of the way.</summary>
        public const float SafeSpeed = 5f;
        /// <summary>How far branches reach from the trunk of a tree of ordinary size, metres.</summary>
        public const float BranchReach = 1.6f;
        /// <summary>How much of the tug the item itself feels, as a knock.</summary>
        public const float KnockShare = 0.5f;
        /// <summary>The hardest a snag slows the item's own weight down before it lets go, m/s.</summary>
        const float MostTug = 5f;

        /// <summary>
        /// Whether the item goes past the trunk in this physics step, and by how much it misses. All flat: rel is
        /// from the item to the trunk, v how fast the item moves, and halfWidth how far it sticks out sideways.
        /// </summary>
        public static bool Passes(float relX, float relZ, float vX, float vZ, float dt, float halfWidth, out float gap)
        {
            gap = float.MaxValue;
            float speed = (float)Math.Sqrt(vX * vX + vZ * vZ);
            if (!(speed > 0.01f)) return false;
            float ahead = (relX * vX + relZ * vZ) / speed;
            if (ahead < 0f || ahead >= speed * dt) return false;
            gap = Math.Max(0f, Math.Abs(relX * vZ - relZ * vX) / speed - halfWidth);
            return true;
        }

        /// <summary>How hard the branches grab, m/s: harder the faster it goes and the nearer to the trunk. 0 is a clean miss.</summary>
        public static float Bite(float speed, float gap, float reach) =>
            speed > SafeSpeed && gap < reach ? speed * (1f - gap / reach) : 0f; // NaN is a miss too

        /// <summary>The pull backwards on the car, where the item is, in N·s.</summary>
        public static float Tug(float bite, float kg) => Math.Min(bite, MostTug) * kg;
    }
}
