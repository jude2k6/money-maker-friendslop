using System;
using System.Collections.Generic;
using Downhill.Rules;
using Downhill.Rules.Mountain;

namespace Downhill.World
{
    /// <summary>What each animal is like to meet and to ride. All placeholders. Metres, seconds, kg and degrees.</summary>
    public sealed class AnimalSpec
    {
        public float walk, flee, ridden;      // speeds
        public float acceleration, turn;
        public float jump;                    // upward speed
        public float weight, strength;        // strength: the load that halves its speed
        public float swerve;                  // how far it strays from where its rider points it
        public float hopEvery, balkEvery;     // average seconds between unasked-for jumps and stops. 0 is never
        public float halfWidth, height, reach; // body: reach is how far in front and behind the legs are
        public float saddle;                  // height of its back

        /// <summary>Quick and jumpy, and won't go straight.</summary>
        static readonly AnimalSpec Goat = new AnimalSpec
        {
            walk = 1.1f, flee = 8f, ridden = 9f, acceleration = 14f, turn = 260f, jump = 5.5f, weight = 60f, strength = 40f,
            swerve = 28f, hopEvery = 5f, halfWidth = 0.21f, height = 0.72f, reach = 0.2f, saddle = 0.71f,
        };
        /// <summary>Carries a piano without noticing. Takes a field to turn or stop.</summary>
        static readonly AnimalSpec Cow = new AnimalSpec
        {
            walk = 0.9f, flee = 6f, ridden = 7.5f, acceleration = 3f, turn = 70f, jump = 2.5f, weight = 450f, strength = 500f,
            swerve = 6f, halfWidth = 0.4f, height = 1.38f, reach = 0.5f, saddle = 1.37f,
        };
        /// <summary>Turns on the spot, and stops when it smells something.</summary>
        static readonly AnimalSpec Pig = new AnimalSpec
        {
            walk = 1f, flee = 7f, ridden = 8f, acceleration = 9f, turn = 320f, jump = 3f, weight = 120f, strength = 90f,
            swerve = 12f, balkEvery = 7f, halfWidth = 0.34f, height = 0.79f, reach = 0.24f, saddle = 0.78f,
        };

        public static AnimalSpec Of(AnimalKind kind) => kind == AnimalKind.Goat ? Goat : kind == AnimalKind.Cow ? Cow : Pig;

        public float SpeedWith(float loadKg) => ridden * strength / (strength + Math.Max(0f, loadKg));
    }

    /// <summary>
    /// Decides where an animal wants to go: grazing, wandering near home, or getting out of a car's way. Plain C#, and
    /// run only by the host. It asks what the ground is like rather than knowing about mountains.
    /// </summary>
    public sealed class AnimalMind
    {
        /// <summary>Something moving that might frighten it.</summary>
        public struct Threat
        {
            public double x, z, vx, vz;
            public bool car;
        }

        const double SeesCar = 40, TooClose = 12, InTheWay = 8, Foresight = 3.5, Runner = 5.5, RunnerNear = 7;
        const double Calm = 3.5, Stray = 10, Lost = 40, Bolting = 6;

        public readonly AnimalSpec Spec;
        /// <summary>Unit direction it wants to go, and how fast.</summary>
        public double DirX { get; private set; }
        public double DirZ { get; private set; } = 1;
        public float Speed { get; private set; }
        public bool Fleeing => fear > 0;
        public bool Dazed => dazed > 0;

        readonly SeededRandom rng;
        double homeX, homeZ, goalX, goalZ;
        double fear, dazed, rest, walking;

        public AnimalMind(AnimalSpec spec, double x, double z, ulong seed)
        {
            Spec = spec;
            homeX = x;
            homeZ = z;
            rng = new SeededRandom(seed);
            rest = Roll(1, 12);
        }

        double Roll(double min, double max) => min + (max - min) * rng.Value();

        /// <summary>Knocked over: lies there, then gets up and runs.</summary>
        public void Hit() => dazed = Roll(2, 3);

        /// <summary>Out of its crate and off, this way.</summary>
        public void Bolt(double x, double z)
        {
            fear = Bolting;
            Head(x, z);
        }

        /// <summary>Somewhere new to live, for one that was ridden away.</summary>
        public void Settle(double x, double z)
        {
            homeX = x;
            homeZ = z;
            walking = 0;
            rest = Roll(3, 8);
        }

        /// <param name="open">Whether it could stand at (x, z).</param>
        public void Think(double dt, double x, double z, List<Threat> threats, Func<double, double, bool> open)
        {
            Speed = 0;
            if (dazed > 0)
            {
                dazed -= dt;
                if (dazed <= 0) fear = Calm;
                return;
            }
            fear -= dt;
            if (Frightened(x, z, threats, out double ax, out double az)) { fear = Math.Max(fear, Calm); Head(ax, az); }
            if (fear > 0)
            {
                Speed = Steer(x, z, open) ? Spec.flee : 0;
                walking = 0;
                rest = Roll(2, 6);
                return;
            }

            if (Far(x, z, homeX, homeZ) > Lost) Settle(x, z); // it ran too far to remember the way
            if (walking > 0)
            {
                walking -= dt;
                if (Far(x, z, goalX, goalZ) < 1 || walking <= 0) { walking = 0; rest = Roll(4, 14); return; }
                Head(goalX - x, goalZ - z);
                if (Steer(x, z, open)) Speed = Spec.walk;
                return;
            }
            rest -= dt;
            if (rest > 0) return;
            goalX = homeX + Roll(-Stray, Stray);
            goalZ = homeZ + Roll(-Stray, Stray);
            if (open(goalX, goalZ)) walking = 15;
            else rest = 1; // think again
        }

        static double Far(double x, double z, double tx, double tz) => Math.Sqrt((x - tx) * (x - tx) + (z - tz) * (z - tz));

        void Head(double x, double z)
        {
            double length = Math.Sqrt(x * x + z * z);
            if (length < 1e-6) return;
            DirX = x / length;
            DirZ = z / length;
        }

        /// <summary>Which way to run: out of a car's path rather than along it, and straight away from anything close.</summary>
        static bool Frightened(double x, double z, List<Threat> threats, out double awayX, out double awayZ)
        {
            awayX = awayZ = 0;
            foreach (var t in threats)
            {
                double dx = x - t.x, dz = z - t.z, far = Math.Sqrt(dx * dx + dz * dz), speed = Math.Sqrt(t.vx * t.vx + t.vz * t.vz);
                if (far < 0.01) continue;
                if (!t.car)
                {
                    if (speed < Runner || far > RunnerNear) continue; // someone walking up to it is no bother
                    awayX += dx / far;
                    awayZ += dz / far;
                    continue;
                }
                if (speed < 3 || far > SeesCar) continue;
                double ux = t.vx / speed, uz = t.vz / speed;
                double ahead = dx * ux + dz * uz, side = dx * uz - dz * ux; // to the right of its path
                bool coming = ahead > 0 && ahead / speed < Foresight && Math.Abs(side) < InTheWay;
                if (!coming && far > TooClose) continue;
                double way = side >= 0 ? 1 : -1, near = 1 / Math.Max(1, far);
                awayX += (way * uz + 0.35 * dx / far) * near;
                awayZ += (-way * ux + 0.35 * dz / far) * near;
            }
            return awayX != 0 || awayZ != 0;
        }

        static readonly double[] Turns = { 0, 35, -35, 70, -70, 110, -110, 180 };

        /// <summary>Turns away from cliffs and the like, as little as it can. False if there's no way to go.</summary>
        bool Steer(double x, double z, Func<double, double, bool> open)
        {
            foreach (double degrees in Turns)
            {
                double a = degrees * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
                double dx = DirX * c + DirZ * s, dz = DirZ * c - DirX * s;
                if (!open(x + dx * 2.5, z + dz * 2.5) || !open(x + dx * 6, z + dz * 6)) continue;
                Head(dx, dz);
                return true;
            }
            return false;
        }
    }

    /// <summary>What an animal does that its rider didn't ask for.</summary>
    public sealed class Temper
    {
        readonly AnimalSpec spec;
        readonly SeededRandom rng;
        double clock, hopIn, balkIn, balking;

        public Temper(AnimalSpec spec, ulong seed)
        {
            this.spec = spec;
            rng = new SeededRandom(seed);
            clock = rng.Value() * 100;
            hopIn = Next(spec.hopEvery);
            balkIn = Next(spec.balkEvery);
        }

        double Next(double every) => every <= 0 ? double.PositiveInfinity : every * (0.5 + rng.Value());

        /// <summary>Degrees it is pulling to the right.</summary>
        public float Swerve { get; private set; }
        public bool Balking => balking > 0;

        /// <summary>True on the tick it hops.</summary>
        public bool Step(double dt)
        {
            clock += dt;
            Swerve = spec.swerve * (float)(0.6 * Math.Sin(clock * 1.9) + 0.4 * Math.Sin(clock * 3.1 + 1));
            balking -= dt;
            balkIn -= dt;
            if (balkIn <= 0) { balking = 0.9; balkIn = Next(spec.balkEvery); }
            hopIn -= dt;
            if (hopIn > 0) return false;
            hopIn = Next(spec.hopEvery);
            return true;
        }
    }
}
