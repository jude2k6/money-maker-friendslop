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
        /// <summary>Held.</summary>
        public bool sprint;
        /// <summary>Which way to face even when standing still, from WalkMath.PackFacing. 0 is whichever way they go.</summary>
        public byte facing;
        /// <summary>One-shot.</summary>
        public bool jumpPressed;
        /// <summary>One-shot: get in the car, or pick up, stow or put down cargo. See WalkerHands.</summary>
        public bool usePressed;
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
        public static float Recentre(float yaw, float heading, float degreesPerSecond, float dt)
        {
            float gap = heading - yaw;
            gap -= 360f * (float)Math.Floor((gap + 180f) / 360f);
            float turn = (float)Math.Sin(gap / Deg) * degreesPerSecond * dt;
            return yaw + (Math.Abs(turn) > Math.Abs(gap) ? gap : turn);
        }

        /// <summary>Whether someone knocked over gets up: once they have stopped tumbling, or have been down for long enough.</summary>
        public static bool ShouldGetUp(float secondsDown, float speed) => secondsDown > 5f || (secondsDown > 1.5f && speed < 0.8f);

        /// <summary>
        /// Whether a knock puts someone on the ground. Being hit by something moving takes less than a hard landing.
        /// Both are changes in the walker's own speed, m/s.
        /// </summary>
        public static bool KnocksDown(float change, float hitBySpeed, float landingLimit) =>
            change > (hitBySpeed > 2f ? landingLimit * 0.55f : landingLimit);
    }
}
