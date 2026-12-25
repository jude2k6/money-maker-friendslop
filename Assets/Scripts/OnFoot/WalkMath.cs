using System;

namespace Downhill.OnFoot
{
    /// <summary>
    /// Everything a player on foot can do in one tick, the walking version of CarInputState. The direction is
    /// already turned to match the player's camera, so the host never needs to know where they are looking.
    /// </summary>
    [Serializable]
    public struct WalkInputState
    {
        /// <summary>World direction to go, at most 1 long. Less than 1 is slower.</summary>
        public float moveX, moveZ;
        /// <summary>That direction is to the right of what they ride and ahead of it instead, for shifting weight. See Ridable.ByWeight.</summary>
        public bool byWeight;
        /// <summary>Held.</summary>
        public bool sprint;
        /// <summary>Which way to face even when standing still, from WalkMath.PackFacing. 0 is whichever way they go.</summary>
        public byte facing;
        /// <summary>One-shot.</summary>
        public bool jumpPressed;
        /// <summary>One-shot: get in the car, or pick up, stow or put down cargo. See WalkerHands.</summary>
        public bool usePressed;
        /// <summary>Held: the same button, for giving a teammate a hand. See HelpingHand.</summary>
        public bool useHeld;
        /// <summary>A menu has their controls, so they can't walk away from anyone who takes theirs.</summary>
        public bool menu;
    }

    /// <summary>The sums behind walking about. Plain C#, so they are tested.</summary>
    public static class WalkMath
    {
        const float Deg = 180f / (float)Math.PI;

        /// <summary>Turns stick or key input into a world direction for a camera facing this way. Never longer than 1.</summary>
        public static void Heading(float yaw, float right, float forward, out float x, out float z)
        {
            float sin = (float)Math.Sin(yaw / Deg), cos = (float)Math.Cos(yaw / Deg);
            x = right * cos + forward * sin;
            z = forward * cos - right * sin;
            Limit(ref x, ref z);
        }

        /// <summary>A direction to face in one byte, to the nearest 2 degrees, and never 0.</summary>
        public static byte PackFacing(float yaw)
        {
            int step = (int)Math.Round((yaw - 360f * Math.Floor(yaw / 360f)) / 2f);
            return (byte)(step % 180 + 1);
        }

        /// <summary>False if there isn't one. Any byte from the network is safe.</summary>
        public static bool TryFacing(byte packed, out float yaw)
        {
            yaw = (packed - 1) * 2f;
            return packed > 0 && packed <= 180;
        }

        /// <summary>Caps a direction at 1 long, and turns nonsense from the network into standing still.</summary>
        public static void Limit(ref float x, ref float z)
        {
            float length = (float)Math.Sqrt(x * x + z * z);
            if (float.IsNaN(length) || float.IsInfinity(length)) { x = z = 0f; return; }
            if (length <= 1f) return;
            x /= length;
            z /= length;
        }

        /// <summary>
        /// Swings the camera round behind a walker. Quickest when they walk across the screen, and not at all when
        /// they walk straight at it, so holding "back" doesn't spin the view.
        /// </summary>
        /// <param name="fromAhead">Comes round from straight ahead of them too, for a ride: seen from there, its left is on the right.</param>
        public static float Recentre(float yaw, float heading, float degreesPerSecond, float dt, bool fromAhead = false)
        {
            float gap = heading - yaw;
            gap -= 360f * (float)Math.Floor((gap + 180f) / 360f);
            float share = (float)Math.Sin(gap / Deg);
            if (fromAhead && Math.Abs(gap) > 150f) share = gap < 0f ? -0.5f : 0.5f; // as at 150 degrees
            float turn = share * degreesPerSecond * dt;
            return yaw + (Math.Abs(turn) > Math.Abs(gap) ? gap : turn);
        }

        /// <summary>One step of a view turning along with something, eased. At most this many degrees a second.</summary>
        /// <param name="followed">How far round it has been followed, which goes the short way towards <paramref name="heading"/>.</param>
        /// <returns>How far to turn the view, degrees.</returns>
        public static float TurnWith(ref float followed, float heading, float most, float dt)
        {
            const float follows = 6f; // shares a second of what it is behind by
            float gap = heading - followed;
            gap -= 360f * (float)Math.Floor((gap + 180f) / 360f);
            float turn = gap * (1f - (float)Math.Exp(-follows * dt));
            turn = Math.Max(-most * dt, Math.Min(most * dt, turn));
            followed += turn;
            return turn;
        }

        /// <summary>Whether someone knocked over gets up: once they have stopped tumbling, or have been down for long enough.</summary>
        public static bool ShouldGetUp(float secondsDown, float speed) => secondsDown > 5f || (secondsDown > 1.5f && speed < 0.8f);

        /// <summary>
        /// Whether a knock puts someone on the ground. Being hit by something moving takes less than a hard landing.
        /// Both are changes in the walker's own speed, m/s.
        /// </summary>
        public static bool KnocksDown(float change, float hitBySpeed, float landingLimit) => change > Limit(hitBySpeed, landingLimit);

        static float Limit(float hitBySpeed, float landingLimit) => hitBySpeed > 2f ? landingLimit * 0.55f : landingLimit;

        // The rest of the numbers in this file are placeholders, never playtested.

        /// <summary>This share of the knock that would put them on the ground makes them stumble.</summary>
        public const float StumbleShare = 0.75f;
        /// <summary>How long a stumble lasts, and the share of their speed they have left meanwhile.</summary>
        public const float StumbleSeconds = 0.5f, StumbleSpeed = 0.5f;

        /// <summary>Whether a knock makes someone stumble. Ask KnocksDown first, as those do too.</summary>
        public static bool Stumbles(float change, float hitBySpeed, float landingLimit) => change > Limit(hitBySpeed, landingLimit) * StumbleShare;

        /// <summary>Share of their usual grip on ice, 0..1: a little to get going, and less to stop.</summary>
        public static float IceGrip(bool stopping) => stopping ? 0.15f : 0.25f;

        /// <summary>Highest ledge someone walks straight up, metres.</summary>
        public const float StepHeight = 0.35f;

        /// <summary>Whether what is in the way is a step: low enough, and with a top flat enough to stand on, in degrees.</summary>
        public static bool IsStep(float height, float topAngle, float maxSlope) => height > 0.03f && height <= StepHeight && topAngle <= maxSlope;

        /// <summary>
        /// Whether to send the host the direction now. At most 30 a second, as it changes every frame while they look
        /// round, but at least every so often, because the host stops anyone it hasn't heard from.
        /// </summary>
        public static bool ShouldSend(bool changed, float sinceLast, float resendInterval) =>
            sinceLast >= resendInterval || changed && sinceLast >= 0.032f; // a little under 1/30, or at 60 fps every other frame would sometimes miss it

        /// <summary>The host stops a walker it has heard nothing from for this long, seconds. Several times the resend interval, or lost packets would do it.</summary>
        public const float SilentAfter = 0.5f;
    }

    /// <summary>
    /// Forgives a jump pressed a moment too early or too late: just before landing, or just after walking off an edge.
    /// </summary>
    public struct JumpTimer
    {
        public const float Early = 0.12f, Late = 0.1f; // seconds. Placeholders

        float pressLeft, groundLeft;

        /// <summary>Call once a tick. True in the one they jump in.</summary>
        public bool Tick(bool pressed, bool grounded, float dt)
        {
            pressLeft = pressed ? Early : pressLeft - dt;
            groundLeft = grounded ? Late : groundLeft - dt;
            if (pressLeft <= 0f || groundLeft <= 0f) return false;
            this = default; // one press is one jump
            return true;
        }
    }
}
