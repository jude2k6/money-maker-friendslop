using System;
using System.Collections.Generic;

namespace Downhill.Rules
{
    /// <summary>Something bolted on, strapped down or taken out: how heavy it is and where it sits.</summary>
    [Serializable]
    public struct Weight
    {
        /// <summary>Negative for something removed, such as a stripped interior.</summary>
        public float kg;
        /// <summary>Metres from the car's origin: x right, y up, z toward the nose.</summary>
        public float x, y, z;

        public Weight(float kg, float x, float y, float z)
        {
            this.kg = kg;
            this.x = x;
            this.y = y;
            this.z = z;
        }
    }

    /// <summary>
    /// A car's total mass, balance point and resistance to turning, worked out from the empty car and
    /// everything on it. The physics does the rest: sagging, nosediving, tipping and lost grip all follow.
    /// </summary>
    public struct LoadBalance
    {
        public float mass;
        /// <summary>Centre of mass, in the car's space.</summary>
        public float x, y, z;
        /// <summary>Moment of inertia about each axis through the centre of mass, kg m².</summary>
        public float inertiaX, inertiaY, inertiaZ;

        /// <summary>
        /// Adds weights to a car. However much is taken out, a third of its mass and inertia stays,
        /// because physics engines blow up on tiny or negative values.
        /// </summary>
        public static LoadBalance Combine(LoadBalance empty, IEnumerable<Weight> weights)
        {
            // Sums are about the car's origin, then moved to the new centre at the end (parallel axis theorem).
            double m = empty.mass, sx = m * empty.x, sy = m * empty.y, sz = m * empty.z;
            double xx = m * empty.x * empty.x, yy = m * empty.y * empty.y, zz = m * empty.z * empty.z;
            foreach (var w in weights)
            {
                if (float.IsNaN(w.kg + w.x + w.y + w.z) || float.IsInfinity(w.kg + w.x + w.y + w.z)) continue;
                m += w.kg;
                sx += (double)w.kg * w.x; sy += (double)w.kg * w.y; sz += (double)w.kg * w.z;
                xx += (double)w.kg * w.x * w.x; yy += (double)w.kg * w.y * w.y; zz += (double)w.kg * w.z * w.z;
            }
            if (m < empty.mass / 3.0)
            {
                var light = empty;
                light.mass /= 3f;
                light.inertiaX /= 3f; light.inertiaY /= 3f; light.inertiaZ /= 3f;
                return light;
            }
            double cx = sx / m, cy = sy / m, cz = sz / m;
            xx -= m * cx * cx; yy -= m * cy * cy; zz -= m * cz * cz;
            return new LoadBalance
            {
                mass = (float)m,
                x = (float)cx, y = (float)cy, z = (float)cz,
                inertiaX = (float)Math.Max(empty.inertiaX / 3.0, empty.inertiaX + yy + zz),
                inertiaY = (float)Math.Max(empty.inertiaY / 3.0, empty.inertiaY + xx + zz),
                inertiaZ = (float)Math.Max(empty.inertiaZ / 3.0, empty.inertiaZ + xx + yy),
            };
        }

        /// <summary>Share of the weight on the front wheels on flat ground, 0..1. Above 1 or below 0 it would tip over.</summary>
        public float FrontShare(float frontAxleZ, float rearAxleZ) => (z - rearAxleZ) / (frontAxleZ - rearAxleZ);

        /// <summary>Share of the weight on the right-hand wheels, 0..1.</summary>
        public float RightShare(float halfTrack) => 0.5f + x / (2f * halfTrack);
    }
}
