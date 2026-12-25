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
        /// <summary>How fast it turns with all the rider's weight to one side, radians a second, and the most that can ask of its hold on the ground, m/s^2. So the faster it goes, the slower it turns.</summary>
        public float turn, corner;
        /// <summary>How quickly the rider gets their weight from the middle to one side, as shares a second, and how quickly the ride answers to it, the same.</summary>
        public float shifts, answers;
        /// <summary>Share of its hold sideways that weight to one side adds, by digging in an edge.</summary>
        public float dig;
        /// <summary>How fast it spins with too much weight to one side at speed, radians a second. 0 for never.</summary>
        public float spin;
        /// <summary>How far it tilts under weight to one side, radians. Only for looks. A trolley's own balance does that.</summary>
        public float tilt;
        /// <summary>A knock, m/s, that makes the rider drop what they hold, and one that throws them off.</summary>
        public float dropsAt, throwsAt;
        /// <summary>A landing that throws them off, as the speed straight into the ground, m/s. See SledMath.Lands.</summary>
        public float landsAt;

        static readonly SledSpec[] All =
        {
            // Fast, and leaning is both how it turns and what holds it down. Its wheels hold just well enough to tip it over: see TrolleyMath.
            new SledSpec { name = "shopping cart", weight = 25f, glide = 0.03f, edge = 0.45f, air = 0.006f, turn = 1.3f, corner = 5.2f, shifts = 3f, answers = 8f, dropsAt = 4f, throwsAt = 6f, landsAt = 6.7f },
            // The best of them, being the only one meant for it. A runner digs in at once.
            new SledSpec { name = "sled", weight = 12f, glide = 0.05f, edge = 0.6f, air = 0.005f, turn = 1.8f, corner = 7f, shifts = 3.5f, answers = 12f, dig = 0.25f, tilt = 0.05f, dropsAt = 5f, throwsAt = 8f, landsAt = 7f },
            // Comes round lazily, and carries on the way it was going.
            new SledSpec { name = "tea tray", weight = 5f, glide = 0.04f, edge = 0.1f, air = 0.005f, turn = 1.6f, corner = 7f, shifts = 2.5f, answers = 2f, dig = 1f, spin = 4.5f, tilt = 0.09f, dropsAt = 4.5f, throwsAt = 7f, landsAt = 6.8f },
            // Slow and steady, and slow to do as it is told.
            new SledSpec { name = "car door", weight = 25f, glide = 0.09f, edge = 0.35f, air = 0.007f, turn = 1.1f, corner = 5f, shifts = 1.8f, answers = 3f, dig = 0.3f, tilt = 0.02f, dropsAt = 5f, throwsAt = 8f, landsAt = 7f },
        };

        public static SledSpec Of(RideKind kind) => All[(int)kind < All.Length ? (int)kind : (int)RideKind.CarDoor];
    }

    /// <summary>What a knock does to whoever is riding.</summary>
    public enum RideKnock : byte { Holds, Drops, Throws }

    /// <summary>The sums behind sliding down a mountain on something, and behind a car. Plain C#, so they are tested.</summary>
    public static class SledMath
    {
        const float PaddleSpeed = 2f, PaddleForce = 4f, FeetDown = 4f; // hands and feet, m/s and m/s^2
        const float TuckedAir = 0.85f; // share of its air drag left for someone tucked in

        /// <summary>
        /// One step of sliding along the ground, from speeds along the sled and across it. Friction can only stop
        /// it, never push it back, so it stays put on a gentle slope. Gravity is allowed for but left for the physics to add.
        /// </summary>
        /// <param name="pullAlong">Gravity along the sled, m/s^2, and <paramref name="pullAcross"/> across it.</param>
        /// <param name="press">Gravity into the ground.</param>
        /// <param name="tuck">Weight forward, 0..1: they paddle while it is slow, and give the air less to push on once it isn't.</param>
        /// <param name="brake">Feet down. Like the air, they slow it whichever way it goes, or a tray turned sideways would
        /// have no top speed and no brakes.</param>
        /// <param name="grip">Share of its hold sideways that it has now: see WeightMath.Grip and TrolleyMath. <paramref name="drag"/> is added to its drag along, for an empty trolley.</param>
        /// <param name="surface">Grip of the ground it is on, 0..1, from SurfaceGrip as for tyres.</param>
        public static void Slide(SledSpec spec, ref float along, ref float across, float pullAlong, float pullAcross, float press, float tuck, float brake, float dt, float grip = 1f, float drag = 0f, float surface = 1f)
        {
            float a = along + pullAlong * dt, c = across + pullAcross * dt;
            if (a < PaddleSpeed) a = Math.Min(PaddleSpeed, a + PaddleForce * tuck * dt);
            float speed = (float)Math.Sqrt(a * a + c * c), slows = speed > 0f ? (spec.air * (1f - (1f - TuckedAir) * tuck) * speed * speed + FeetDown * Footing(surface) * brake) / speed : 0f;
            a = Towards0(a, ((spec.glide + drag) * press + slows * Math.Abs(a)) * dt);
            c = Towards0(c, (spec.edge * grip * surface * press + slows * Math.Abs(c)) * dt);
            along = a - pullAlong * dt;
            across = c - pullAcross * dt;
        }

        /// <summary>
        /// Share of their usual hold that heels and turning keep on ground with this grip. They dig in, so they lose only half
        /// of what sliding sideways loses. That is what makes a ride slide out on ice: it still turns, but doesn't go where it points.
        /// </summary>
        public static float Footing(float surface) => 0.5f + 0.5f * surface;

        // ---------- Knocks ----------

        /// <summary>Ground at least this level is landed on, as the height of its normal. Steeper, and it is run into.</summary>
        public const float LandsOn = 0.7f;
        /// <summary>Share of the landing that throws them at which they drop what they hold.</summary>
        const float LandingDrops = 0.97f;

        /// <summary>
        /// How much of its speed over the ground a ride has lost since it ran into something that doesn't give, such as a
        /// tree, m/s. All of it at most, as its rider only goes on the way they were going. Not the knocks the physics
        /// engine reports: a hit is shared between all the parts that touch, and goes on for some steps.
        /// </summary>
        /// <param name="wasX">Its speed before that, and what is left of it now.</param>
        public static float Lost(float wasX, float wasZ, float x, float z)
        {
            float was = (float)Math.Sqrt(wasX * wasX + wasZ * wasZ);
            return was <= 0f ? 0f : Math.Max(0f, Math.Min(was, was - (x * wasX + z * wasZ) / was));
        }
        /// <summary>For this long after running into it, seconds, the speed it loses is all one hit. A few physics steps: a heavy ride takes three or so to stop.</summary>
        public const float HitLasts = 0.1f;

        /// <summary>A knock from a tree or a car, as the change in the speed of the ride, m/s. For what can't move see <see cref="Lost"/>.</summary>
        public static RideKnock Hits(SledSpec spec, float change) => change >= spec.throwsAt ? RideKnock.Throws : change >= spec.dropsAt ? RideKnock.Drops : RideKnock.Holds;

        /// <summary>
        /// Coming down on the ground, by the speed straight into it, m/s. Not by the knock on the ride, which is shared between
        /// its two runners and so counted at half. That is why landings have a limit of their own.
        /// </summary>
        public static RideKnock Lands(SledSpec spec, float into) => into >= spec.landsAt ? RideKnock.Throws : into >= spec.landsAt * LandingDrops ? RideKnock.Drops : RideKnock.Holds;

        /// <summary>Whether something this far along a stage's terrain, in metres, is where it meets the next one. See Sled.OnSeam.</summary>
        public static bool AtSeam(float along, float length) => along < 0.05f || along > length - 0.05f;

        /// <summary>Getting off faster than this ends in a tumble, m/s. As fast as out of a car.</summary>
        public const float BailSpeed = 5f;

        static float Towards0(float v, float by) => v > 0f ? Math.Max(0f, v - by) : Math.Min(0f, v + by);

        // Being dragged on foot.
        /// <summary>Someone's feet hold this well while a rope pulls them, m/s^2. Running they manage 30.</summary>
        public const float DraggedGrip = 7f;
        /// <summary>Faster than this on their feet, m/s, and they go over.</summary>
        public const float TripSpeed = 13f;
    }
}
