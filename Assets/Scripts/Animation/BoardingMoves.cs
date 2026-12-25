using System;

namespace Downhill.Animation
{
    /// <summary>How someone gets to a place on a car: in through a door, up on to the roof, or over from the seat beside it.</summary>
    public enum BoardingWay : byte { Door, Roof, Slide }

    /// <summary>
    /// The timing of getting in and out of a car, for looks only: by then they already have the seat, or are already on
    /// their feet. Every share goes from 0 beside the car to 1 in the seat, at a time from 0 to 1 of the way in. Getting out
    /// is the same thing backwards. Plain C#, so it is tested. PLACEHOLDERS, never seen in play.
    /// </summary>
    public static class BoardingMoves
    {
        /// <summary>How long it takes, seconds.</summary>
        public const float Seconds = 0.5f;
        /// <summary>The door goes on after that, until it is shut behind them.</summary>
        public const float DoorSeconds = 0.8f;
        /// <summary>How far a door that isn't broken is opened, as a share of how far it can.</summary>
        public const float DoorOpens = 0.8f;
        /// <summary>Degrees the body bends forwards to get under the roof.</summary>
        public const float DuckChest = 38f, DuckHead = 14f;
        /// <summary>How far they can be from the door, along the ground, and still be seen to walk up to it, metres. Anyone further off starts beside it.</summary>
        public const float NearDoor = 1.2f;
        /// <summary>Further from the seat than this, metres, they have been put somewhere else and it is over.</summary>
        public const float Farthest = 3.2f;
        /// <summary>
        /// News of someone leaving a place and of them turning up elsewhere can be this far apart, seconds. A car or a player
        /// who hasn't been here for as long as this was there before we were, so nothing is shown.
        /// </summary>
        public const float News = 0.5f;

        /// <summary>
        /// Which door someone who has left a seat went out by, from where they are now in the car's space: -1 left, 1 right, or
        /// 0 for neither, or not yet. On a client they are still in the seat at first.
        /// </summary>
        /// <param name="ahead">Metres in front of the seat.</param>
        /// <param name="halfWidth">The body's.</param>
        /// <param name="up">How upright the car is, as transform.up.y. On its side a door would swing into the ground.</param>
        /// <param name="elsewhere">They were put behind the car or on top of it, or it lies on its side, so it won't be by a door however they move now.</param>
        public static int DoorSide(float x, float y, float ahead, float halfWidth, float up, out bool elsewhere)
        {
            const float mostHigh = 1.5f, leastUp = 0.5f;
            elsewhere = !(Math.Abs(ahead) <= NearDoor && Math.Abs(y) <= mostHigh && up >= leastUp); // NaN too
            return elsewhere ? 0 : x >= halfWidth ? 1 : x <= -halfWidth ? -1 : 0;
        }

        /// <summary>Along the ground.</summary>
        public static float Over(BoardingWay way, float t) =>
            way == BoardingWay.Roof ? Smooth((t - 0.45f) / 0.55f) : way == BoardingWay.Slide ? Smooth(t) : Smooth((t - 0.12f) / 0.78f);

        /// <summary>Upwards. On to a roof that comes first, or they would go through the car.</summary>
        public static float Up(BoardingWay way, float t) => way == BoardingWay.Roof ? Smooth(t / 0.6f) : Over(way, t);

        /// <summary>Round to face the way the seat does.</summary>
        public static float Turn(float t) => Smooth((t - 0.1f) / 0.65f);

        /// <summary>How far they duck, 0 to 1. Not at all at either end.</summary>
        public static float Duck(BoardingWay way, float t) =>
            way == BoardingWay.Slide ? 0f : Smooth(t / 0.4f) * (1f - Smooth((t - 0.6f) / 0.4f)) * (way == BoardingWay.Roof ? 0.5f : 1f);

        /// <summary>One foot follows the other.</summary>
        public static float Foot(bool first, float t) => Smooth((t - (first ? 0.12f : 0.42f)) / 0.5f);

        /// <summary>How high a foot is lifted on its way, metres.</summary>
        public static float Lift(bool first, float t)
        {
            float share = Foot(first, t);
            return 0.6f * share * (1f - share);
        }

        /// <summary>A hand on the door's handle.</summary>
        public static float Touch(float t) => Smooth(t / 0.16f);

        /// <summary>From there to where the hands go in the seat. It has to let go before the body has turned away from the door.</summary>
        public static float Hands(BoardingWay way, float t) => way == BoardingWay.Roof ? Settle(t) : Smooth((t - 0.16f) / 0.5f);

        /// <summary>Getting out: how much of the pose is still that of sitting.</summary>
        public static float Settle(float t) => Smooth((t - 0.35f) / 0.6f);

        /// <summary>How far open the door is, 0 to 1, this many seconds in. The same both ways.</summary>
        public static float Door(float seconds)
        {
            const float shuts = 0.3f;
            return Smooth(seconds / 0.14f) * (1f - Smooth((seconds - (DoorSeconds - shuts)) / shuts));
        }

        static float Smooth(float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return t * t * (3f - 2f * t);
        }
    }
}
