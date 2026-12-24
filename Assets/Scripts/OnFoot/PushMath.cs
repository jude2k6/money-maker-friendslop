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
        /// <summary>A car they push or lift can't knock them over while it moves slower than this, m/s. Above it, it is a car like any other.</summary>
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

    /// <summary>What a car on its side is doing in this tick. Angles in degrees, and turning is upwards if positive.</summary>
    public struct TippedCar
    {
        /// <summary>0 flat on its side and 90 upright.</summary>
        public float angle;
        /// <summary>How fast it comes up, radians a second.</summary>
        public float rate;
        /// <summary>Its weight's own turning force about the edge it rests on, newton metres. Above 0 it falls on to its wheels by itself.</summary>
        public float gravity;
        /// <summary>Its resistance to turning about that edge, kg m².</summary>
        public float inertia;
        public int wheelsDown;
        /// <summary>How many people have their hands on it.</summary>
        public int people;
        /// <summary>Someone is where it would come down on its wheels, or where it would fall back.</summary>
        public bool someoneAhead, someoneUnder;
    }

    /// <summary>
    /// Turns a car on its side back onto its wheels: two people can, and one can only rock it. It only ever turns the car,
    /// never pushes it anywhere, and no faster than it says here, whatever the car weighs and whatever hangs from it. The car
    /// is also let down gently if they give up, and not at all while there is someone underneath. ALL PLACEHOLDERS.
    /// </summary>
    public sealed class Righting
    {
        /// <summary>Radians a second, up and back down.</summary>
        public const float UpRate = 0.9f, DownRate = 0.5f;
        /// <summary>How far one person rocks it, degrees, and how long there and back takes.</summary>
        public const float Rocks = 10f, RockSeconds = 1.6f;
        /// <summary>The turning force one person has, newton metres, and how many count.</summary>
        public const float PerPerson = 8000f;
        public const int MostPeople = 3;
        const float Upright = 80f, Answers = 0.15f, Longest = 8f;

        float from, time, alone;

        /// <summary>It is being lifted, or let down.</summary>
        public bool Active { get; private set; }

        /// <summary>Whether a car leans like one that people can right. On its roof they can't.</summary>
        /// <param name="up">The y of the car's up, and <paramref name="side"/> of its right.</param>
        public static bool OnItsSide(float up, float side) => up > -0.35f && up < 0.5f && Math.Abs(side) > 0.7f;

        public void Stop() => Active = false;

        /// <returns>The turning force to put on the car, newton metres, upwards if positive.</returns>
        public float Tick(in TippedCar car, float dt)
        {
            if (!Active)
            {
                if (car.people < 1) return 0f;
                Active = true;
                from = car.angle;
                time = alone = 0f;
            }
            time += dt;
            alone = car.people > 0 ? 0f : alone + dt;
            bool falls = car.gravity > 0f; // on to its wheels
            if (car.angle > Upright || car.wheelsDown >= 3 && car.angle > 45f
                || alone > 0f && !falls && !car.someoneUnder && car.angle < from + 2f || alone > Longest && !car.someoneUnder && !car.someoneAhead)
            {
                Active = false;
                return 0f;
            }

            float wanted;
            if (car.people >= 2 || falls) wanted = car.someoneAhead ? 0f : UpRate;
            else if (car.people == 1)
            {
                float to = from + Rocks * 0.5f * (1f - (float)Math.Cos(time * 2 * Math.PI / RockSeconds));
                wanted = Math.Max(-DownRate, Math.Min(DownRate, (to - car.angle) * 0.1f));
                if (wanted < 0f && car.someoneUnder) wanted = 0f;
            }
            else wanted = car.someoneUnder ? 0f : -DownRate;

            float most = PerPerson * (car.people > 0 ? Math.Min(MostPeople, car.people) : 2), torque = car.inertia * (wanted - car.rate) / Answers - car.gravity;
            return float.IsNaN(torque) ? 0f : Math.Max(-most, Math.Min(most, torque));
        }
    }
}
