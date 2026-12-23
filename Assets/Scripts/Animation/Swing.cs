using System;

namespace Downhill.Animation
{
    /// <summary>
    /// A panel swinging on its hinge: a door, bonnet, boot or hanging bumper. Plain C#, so it is tested.
    /// Forces are given along two directions: "out", the way it first moves when it opens, and "along", from the
    /// hinge to its far edge when shut.
    /// </summary>
    public struct Flap
    {
        /// <summary>How far open, in radians, and how fast it is opening.</summary>
        public float angle, speed;
        /// <summary>How fast it struck either stop in the last step, radians per second, or 0.</summary>
        public float struck;

        const float Length = 0.8f;    // metres from hinge to middle of swing
        const float Friction = 1.2f;  // per second
        const float Bounce = 0.35f;   // speed kept when it hits a stop
        const float Gap = 0.12f;      // a sprung panel never sits flush, so wind can get under it
        const float MaxStep = 1f / 120f;

        /// <param name="limit">Fully open, in radians.</param>
        /// <param name="feltOut">Pull on the panel (gravity plus being thrown about), m/s^2.</param>
        /// <param name="airOut">Air rushing past, m/s.</param>
        /// <param name="catchesWind">How hard air pushes it: 0 for a bumper.</param>
        public void Step(float dt, float limit, float feltOut, float feltAlong, float airOut, float airAlong, float catchesWind)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Min(dt, 0.1f) / MaxStep));
            float h = Math.Min(dt, 0.1f) / steps;
            float airSpeed = (float)Math.Sqrt(airOut * airOut + airAlong * airAlong);
            struck = 0f;
            for (int i = 0; i < steps; i++)
            {
                float push = Along(angle, feltOut, feltAlong) + Along(angle + Gap, airOut, airAlong) * airSpeed * catchesWind;
                speed += push / Length * h;
                speed *= (float)Math.Exp(-Friction * h);
                angle += speed * h;
                if (angle < 0f || angle > limit) struck = Math.Max(struck, Math.Abs(speed));
                if (angle < 0f) { angle = 0f; speed = Math.Abs(speed) * Bounce; }
                else if (angle > limit) { angle = limit; speed = -Math.Abs(speed) * Bounce; }
            }
        }

        /// <summary>Repaired: pull it shut.</summary>
        public void Shut(float dt)
        {
            speed = 0f;
            angle = Math.Max(0f, angle - 6f * dt);
        }

        static float Along(float angle, float outward, float along) =>
            outward * (float)Math.Cos(angle) - along * (float)Math.Sin(angle);
    }

    /// <summary>A springy value that overshoots and settles, like a whip aerial.</summary>
    public struct Wobble
    {
        public float value, speed;

        /// <param name="rate">Swings per second.</param>
        /// <param name="damping">0 rings for ever, 1 settles without overshooting.</param>
        public void Step(float dt, float target, float rate, float damping)
        {
            dt = Math.Min(dt, 0.1f);
            int steps = Math.Max(1, (int)Math.Ceiling(dt * 120f));
            float h = dt / steps, w = rate * 2f * (float)Math.PI;
            for (int i = 0; i < steps; i++)
            {
                speed += ((target - value) * w * w - 2f * damping * w * speed) * h;
                value += speed * h;
            }
        }
    }

    /// <summary>How hard loose parts are pushed about: cake tiers, canopies, milk bottles.</summary>
    public static class Rattle
    {
        /// <summary>
        /// The push that turns a part about its hinge, m/s^2. Positive turns it the positive way.
        /// (rx, ry, rz) is where the part's middle is from the hinge, f the push on it and a the hinge's direction.
        /// </summary>
        public static float Turn(float rx, float ry, float rz, float fx, float fy, float fz, float ax, float ay, float az)
        {
            float reach = (float)Math.Sqrt(rx * rx + ry * ry + rz * rz);
            if (reach < 0.001f) return 0f;
            return ((ry * fz - rz * fy) * ax + (rz * fx - rx * fz) * ay + (rx * fy - ry * fx) * az) / reach;
        }
    }
}
