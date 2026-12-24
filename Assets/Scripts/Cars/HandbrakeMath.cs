using System;

namespace Downhill.Cars
{
    /// <summary>
    /// The handbrake's sums. It locks the rear wheels, which slows the car, and once the car has all but stopped it
    /// holds it there. Plain C#, so it is tested.
    /// </summary>
    public static class HandbrakeMath
    {
        /// <summary>Each rear wheel's share of the car's brake force. Together they have half.</summary>
        public const float RearShare = 0.25f;
        /// <summary>Slower than this, m/s, the tyres hold instead of sliding.</summary>
        public const float HoldsBelow = 1f;

        /// <summary>
        /// Pulls a held car back to where it stopped, newtons per metre. That is what holds it against a tow rope, whose
        /// pull isn't known beforehand.
        /// </summary>
        public const float PullBack = 40000f;

        /// <summary>
        /// The force of one wheel along one direction, in newtons. It cancels what pushes the car that way, so the car
        /// doesn't creep down a slope, and resists moving. It is never more than the wheel can give: a tow rope
        /// or a steep enough slope still drags the car along.
        /// </summary>
        /// <param name="speed">Along that direction, m/s.</param>
        /// <param name="perSpeed">Newtons for each m/s.</param>
        /// <param name="push">This wheel's share of what pushes the car along, N.</param>
        /// <param name="most">The most it can give, N.</param>
        public static float Hold(float speed, float perSpeed, float push, float most)
        {
            float force = -speed * perSpeed - push;
            return float.IsNaN(force) ? 0f : Math.Max(-most, Math.Min(most, force));
        }

        /// <summary>
        /// How far the car has crept from where it is held. Never further than its wheels could pull it back from: beyond
        /// that they slip, and it is held wherever it ends up.
        /// </summary>
        /// <param name="most">The most all the wheels can give, N.</param>
        public static float Creep(float crept, float speed, float most, float dt)
        {
            float now = crept + speed * dt, limit = Math.Max(0f, most) / PullBack;
            return float.IsNaN(now) ? 0f : Math.Max(-limit, Math.Min(limit, now));
        }
    }
}
