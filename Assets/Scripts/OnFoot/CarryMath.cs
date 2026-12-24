using System;

namespace Downhill.OnFoot
{
    /// <summary>
    /// How carrying something changes the way a player moves: shares of what they do with empty arms, 1 for all of it.
    /// Get one from <see cref="CarryMath.Handling"/>.
    /// </summary>
    public readonly struct CarryHandling
    {
        /// <summary>Of walking and sprinting speed, and of how hard they can steer in the air.</summary>
        public readonly float speed;
        /// <summary>Of the upward speed of a jump, or of a hop on something they ride. The height goes with its square.</summary>
        public readonly float jump;
        public readonly float acceleration, turn;
        /// <summary>Of the knock it takes to make them stumble or fall.</summary>
        public readonly float balance;

        public CarryHandling(float speed, float jump, float acceleration, float turn, float balance)
        {
            this.speed = speed;
            this.jump = jump;
            this.acceleration = acceleration;
            this.turn = turn;
            this.balance = balance;
        }
    }

    /// <summary>The sums behind carrying things. Plain C#, so they are tested.</summary>
    public static class CarryMath
    {
        /// <summary>Share of normal running speed left when carrying this much: 71% for a crate, 29% for a piano.</summary>
        public static float SpeedShare(float kg) => kg > 0f ? Math.Max(0.25f, 100f / (100f + kg)) : 1f;

        // Placeholders, never playtested.
        const float HalvesJump = 60f;       // kg that halve the height of a jump
        const float HalvesBalance = 300f;   // kg that halve the knock it takes to fall over
        const float LeastAcceleration = 8f / 30f, LeastTurn = 180f / 720f;

        /// <summary>Everything that carrying this much changes. Every machine knows what someone holds, so they all get the same answer.</summary>
        public static CarryHandling Handling(float kg)
        {
            if (!(kg > 0f)) return new CarryHandling(1f, 1f, 1f, 1f, 1f);
            float share = SpeedShare(kg);
            return new CarryHandling(share, (float)Math.Sqrt(1f / (1f + kg / HalvesJump)),
                Math.Max(LeastAcceleration, share), Math.Max(LeastTurn, share), 1f / (1f + kg / HalvesBalance));
        }

        /// <summary>
        /// Ranks the things in reach when one button could mean any of them. The lowest wins: the nearest, except
        /// that facing something counts as being up to 60 cm nearer to it than having your back to it.
        /// </summary>
        /// <param name="gap">Metres away.</param>
        /// <param name="facing">1 straight ahead, 0 to the side, -1 behind.</param>
        public static float Rank(float gap, float facing) => gap - 0.3f * facing;

        /// <summary>
        /// How high the solid part of a held item starts, metres. Something that sticks out far would otherwise catch
        /// on the ground ahead when walking uphill. This clears a slope of about 30 degrees, and always leaves at least the top 20 cm solid.
        /// </summary>
        /// <param name="bottom">Height of its underside, and <paramref name="top"/> of its top.</param>
        /// <param name="front">How far ahead of the walker it reaches.</param>
        public static float SolidFrom(float bottom, float top, float front) =>
            Math.Max(bottom, Math.Min(front * 0.6f, top - 0.2f));

        /// <summary>How high to hold the bottom of something this tall, metres: arms round its middle, but off the ground.</summary>
        public static float HoldHeight(float itemHeight) => Math.Min(0.8f, Math.Max(0.25f, 0.98f - itemHeight * 0.5f));
    }
}
