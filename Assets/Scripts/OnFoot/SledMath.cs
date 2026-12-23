using System;

namespace Downhill.OnFoot
{
    /// <summary>Things that were never meant to be ridden. Sent by number.</summary>
    public enum RideKind : byte { ShoppingCart, Sled, TeaTray, CarDoor }

    /// <summary>How each one handles. PLACEHOLDER numbers, never playtested.</summary>
    public sealed class SledSpec
    {
        public string name;
        public float weight;
        /// <summary>Drag along its length and across it, as shares of its weight. The gap between them is what makes it steer.</summary>
        public float glide, edge;
        /// <summary>Air drag, per metre. Sets the top speed.</summary>
        public float air;
        /// <summary>How fast it turns, radians a second.</summary>
        public float turn;
        /// <summary>A knock, m/s, that makes the rider drop what they hold, and one that throws them off.</summary>
        public float dropsAt, throwsAt;

        static readonly SledSpec[] All =
        {
            // Fast and hard to turn.
            new SledSpec { name = "shopping cart", weight = 25f, glide = 0.03f, edge = 0.25f, air = 0.006f, turn = 1.3f, dropsAt = 4f, throwsAt = 6f },
            // The best of them, being the only one meant for it.
            new SledSpec { name = "sled", weight = 12f, glide = 0.05f, edge = 0.6f, air = 0.005f, turn = 1.8f, dropsAt = 5f, throwsAt = 8f },
            // Turns on the spot, and carries on the way it was going.
            new SledSpec { name = "tea tray", weight = 5f, glide = 0.04f, edge = 0.1f, air = 0.005f, turn = 3.5f, dropsAt = 4.5f, throwsAt = 7f },
            // Slow and steady.
            new SledSpec { name = "car door", weight = 25f, glide = 0.09f, edge = 0.35f, air = 0.007f, turn = 1.5f, dropsAt = 5f, throwsAt = 8f },
        };

        public static SledSpec Of(RideKind kind) => All[(int)kind < All.Length ? (int)kind : (int)RideKind.CarDoor];
    }

    /// <summary>The sums behind sliding down a mountain on something, and behind a car. Plain C#, so they are tested.</summary>
    public static class SledMath
    {
        const float PaddleSpeed = 2f, PaddleForce = 4f, FeetDown = 4f; // hands and feet, m/s and m/s^2

        /// <summary>
        /// Turns the way a player pushes into what a sled can do: steering -1..1, paddling along and braking with
        /// their feet, both 0..1.
        /// </summary>
        /// <param name="angle">From where the sled points to where they push, in degrees, right being positive.</param>
        /// <param name="push">How hard, 0..1.</param>
        public static void Controls(float angle, float push, out float steer, out float paddle, out float brake)
        {
            steer = paddle = brake = 0f;
            if (!(push > 0.05f)) return;
            float off = Math.Abs(angle);
            if (off > 120f) { brake = push; return; }
            steer = Math.Max(-1f, Math.Min(1f, angle / 45f)) * push;
            if (off < 60f) paddle = push;
        }

        /// <summary>
        /// One step of sliding along the ground, from speeds along the sled and across it. Friction can only stop
        /// it, never push it back, so it stays put on a gentle slope. Gravity is allowed for but left for the physics to add.
        /// </summary>
        /// <param name="pullAlong">Gravity along the sled, m/s^2, and <paramref name="pullAcross"/> across it.</param>
        /// <param name="press">Gravity into the ground.</param>
        public static void Slide(SledSpec spec, ref float along, ref float across, float pullAlong, float pullAcross, float press, float paddle, float brake, float dt)
        {
            float a = along + pullAlong * dt, c = across + pullAcross * dt;
            if (a < PaddleSpeed) a = Math.Min(PaddleSpeed, a + PaddleForce * paddle * dt);
            a = Towards0(a, (spec.glide * press + spec.air * a * a + FeetDown * brake) * dt);
            c = Towards0(c, spec.edge * press * dt);
            along = a - pullAlong * dt;
            across = c - pullAcross * dt;
        }

        static float Towards0(float v, float by) => v > 0f ? Math.Max(0f, v - by) : Math.Min(0f, v + by);

        // Being dragged on foot.
        /// <summary>Someone's feet hold this well while a rope pulls them, m/s^2. Running they manage 30.</summary>
        public const float DraggedGrip = 7f;
        /// <summary>Faster than this on their feet, m/s, and they go over.</summary>
        public const float TripSpeed = 13f;
    }
}
