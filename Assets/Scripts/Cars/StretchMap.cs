using System;

namespace Downhill.Cars
{
    /// <summary>
    /// Where each part of a car's body goes when its wheelbase isn't the one it was modelled with. Only z changes.
    /// Each end moves with its axle and keeps its shape, so wheels stay in round arches. The middle makes up the
    /// difference, mostly behind the doors, where nobody sits. The default value leaves everything where it is.
    /// "Stock" is the car as modelled.
    /// </summary>
    public readonly struct StretchMap : IEquatable<StretchMap>
    {
        /// <summary>From an axle to where its arch ends and the middle begins, metres.</summary>
        const float Arch = 0.48f;
        // Share of the change taken by the cabin. A shorter car has too little behind the doors to take it all.
        const float CabinShrinks = 0.42f, CabinGrows = 0.15f;

        // Edges of the zones in stock z, front to back, and where each one goes.
        readonly float front, split, rear, newFront, newSplit, newRear;
        readonly bool changes;

        /// <param name="frontAxle">Axle positions as modelled.</param>
        /// <param name="stretch">New wheelbase as a share of that.</param>
        /// <param name="behindDoors">Where the cabin ends, as modelled.</param>
        public StretchMap(float frontAxle, float rearAxle, float stretch, float behindDoors)
        {
            float shift = (frontAxle - rearAxle) * (stretch - 1f) / 2f;
            front = frontAxle - Arch;
            rear = rearAxle + Arch;
            split = Math.Min(Math.Max(behindDoors, rear + 0.01f), front - 0.01f);
            newFront = front + shift;
            newRear = rear - shift;
            newSplit = newFront - (front - split) - 2f * shift * (shift < 0f ? CabinShrinks : CabinGrows);
            changes = Math.Abs(shift) > 0.0001f;
        }

        public bool IsStock => !changes;

        /// <summary>From where something was modelled to where it is on this car.</summary>
        public float Map(float z) => changes ? Move(z, front, split, rear, newFront, newSplit, newRear) : z;

        /// <summary>The other way, for asking what part of the car is here.</summary>
        public float ToStock(float z) => changes ? Move(z, newFront, newSplit, newRear, front, split, rear) : z;

        static float Move(float z, float a, float b, float c, float toA, float toB, float toC)
        {
            if (z >= a) return z + toA - a;
            if (z >= b) return toB + (z - b) * (toA - toB) / (a - b);
            if (z >= c) return toC + (z - c) * (toB - toC) / (b - c);
            return z + toC - c;
        }

        public bool Equals(StretchMap o) =>
            changes == o.changes && front == o.front && split == o.split && rear == o.rear &&
            newFront == o.newFront && newSplit == o.newSplit && newRear == o.newRear;
        public override bool Equals(object obj) => obj is StretchMap o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(changes, front, split, rear, newFront, newSplit, newRear);
    }
}
