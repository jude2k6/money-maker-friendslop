using System;

namespace Downhill.OnFoot
{
    /// <summary>
    /// The sums behind pushing a car by hand. Someone pushes by walking into the car with nothing in their hands. Plain C#,
    /// so they are tested. ALL PLACEHOLDERS, never playtested.
    /// </summary>
    public static class PushMath
    {
        /// <summary>What one person pushes with, newtons.</summary>
        public const float Person = 900f;
        /// <summary>No more than this many count, however many there are.</summary>
        public const float MostPeople = 3f;
        /// <summary>All of it up to the first speed, and nothing from the second, m/s. Nobody gets a car going faster than a stroll.</summary>
        public const float FullUpTo = 0.8f, NoneFrom = 1.6f;
        /// <summary>Seconds of leaning on a car before it counts, so that walking up to one doesn't nudge it, and until it is all they have.</summary>
        public const float LeanFor = 0.3f, AllAfter = 0.7f;
        /// <summary>How much a parked car resists rolling while it is being pushed, per second.</summary>
        public const float Rolls = 0.3f;
        /// <summary>A car they push can't knock them over while it moves slower than this, m/s. Above it, it is a car like any other.</summary>
        public const float Harmless = 2.5f;

        /// <summary>Share of someone's strength they are using, after leaning on the car for so long.</summary>
        public static float Effort(float seconds) => Clamp01((seconds - LeanFor) / (AllAfter - LeanFor));

        /// <summary>Share left at this speed in the direction of the push. Pushing against a car that rolls the other way is all of it.</summary>
        public static float Fade(float speed) => float.IsNaN(speed) ? 0f : 1f - Clamp01((speed - FullUpTo) / (NoneFrom - FullUpTo));

        /// <summary>The force along the car, newtons, forwards if positive.</summary>
        /// <param name="along">Everyone's effort added up, those pushing backwards counting as less than nothing.</param>
        /// <param name="speed">Of the car, forwards.</param>
        public static float Force(float along, float speed)
        {
            if (float.IsNaN(along)) return 0f;
            float people = Math.Max(-MostPeople, Math.Min(MostPeople, along));
            return people * Person * Fade(people < 0f ? -speed : speed);
        }

        /// <summary>
        /// What is left of a push on a parked car. Its brake holds it against the slope either way, so the hill never
        /// helps, and has to be beaten when pushing up it.
        /// </summary>
        /// <param name="gravity">The pull of the slope along the car, newtons, forwards if positive.</param>
        public static float Parked(float force, float gravity)
        {
            if (force * gravity >= 0f) return force;
            return Math.Sign(force) * Math.Max(0f, Math.Abs(force) - Math.Abs(gravity));
        }

        static float Clamp01(float v) => Math.Max(0f, Math.Min(1f, v));
    }
}
