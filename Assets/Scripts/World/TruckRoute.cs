using System;
using System.Collections.Generic;
using Downhill.Rules;
using Downhill.Rules.Mountain;

namespace Downhill.World
{
    /// <summary>
    /// Where the logging truck drives: up the trail, on its own right, changing sides to get round ramps. One number,
    /// the station of its front axle, says where all of it is, so that is all the network needs. Plain C#.
    /// </summary>
    public sealed class TruckRoute
    {
        // Metres behind the front axle, as built in Tools/blender/vehicles.py. The trailer hangs on the tractor's back axle.
        public const double RearAxle = 3.8, TrailerAxle = 11.8, Nose = -1.3, Tail = 13.6;
        public const double HalfWidth = 1.3;
        const double Lane = 2.6, ClearOfRamp = 22, ChangeLength = 35;

        readonly Trail trail;
        readonly List<double> rampsInLane = new List<double>();

        public TruckRoute(MountainLayout layout)
        {
            trail = layout.Trail;
            foreach (var stage in layout.Stages)
            foreach (var ramp in stage.TrailRamps)
                if (Locate(trail, ramp.Position, out double station, out double right) && right < 0) rampsInLane.Add(station);
        }

        /// <summary>Metres to the right of the trail's middle, for someone driving down it. The truck comes up on their left.</summary>
        public double LaneAt(double station)
        {
            double across = 0;
            foreach (double ramp in rampsInLane)
                across = Math.Max(across, 1 - Smooth((Math.Abs(station - ramp) - ClearOfRamp) / ChangeLength));
            return Lane * (2 * across - 1);
        }

        public MapPoint PointAt(double station)
        {
            station = Math.Max(0, Math.Min(trail.Length, station));
            MapPoint p = trail.PointAt(station);
            trail.DirectionAt(station, out double dx, out double dz);
            double right = LaneAt(station);
            return new MapPoint(p.X + dz * right, p.Z - dx * right);
        }

        /// <summary>
        /// Clear road between the truck's nose and someone in its way, or infinity if they aren't in its lane or it has passed them.
        /// </summary>
        public double Gap(double truck, double station, double right)
        {
            if (Math.Abs(right - LaneAt(station)) > HalfWidth + 1.2) return double.PositiveInfinity;
            double gap = truck + Nose - station - 2; // 2 for half a car
            return gap < -3 ? double.PositiveInfinity : Math.Max(0, gap);
        }

        /// <summary>How far down the trail something is, and how far to the right of its middle. False if it is nowhere near.</summary>
        public static bool Locate(Trail trail, MapPoint p, out double station, out double right)
        {
            right = 0;
            if (!trail.Nearest(p, out _, out station, out _)) return false;
            MapPoint on = trail.PointAt(station);
            trail.DirectionAt(station, out double dx, out double dz);
            right = (p.X - on.X) * dz - (p.Z - on.Z) * dx;
            return true;
        }

        static double Smooth(double t) { t = Math.Max(0, Math.Min(1, t)); return t * t * (3 - 2 * t); }
    }

    /// <summary>Drives the truck. It brakes and leans on the horn for anyone in its lane, but it is heavy, and it only waits so long.</summary>
    public sealed class TruckDriver
    {
        // Placeholders, never playtested. Metres and seconds.
        public const double Cruise = 10, Speeding = 1.2, Braking = 3.5, HornAt = 70, Patience = 5, Shove = 2;

        public double Station;
        public double Speed;
        public bool Horn { get; private set; }
        double waited;

        /// <param name="gap">Clear road ahead. Infinity for an empty one.</param>
        /// <param name="top">Station it may not go above.</param>
        public void Step(double dt, double gap, double top)
        {
            Horn = gap < HornAt && !(waited > 1 && waited < Patience); // a long blast, a sigh, and another when it runs out of patience
            double room = Math.Min(gap - 2, Station - top);
            double wanted = room <= 0 ? 0 : Math.Min(Cruise, Math.Sqrt(2 * Braking * room));
            if (gap < 6 && Speed < 0.1) waited += dt;
            else if (gap > 15) waited = 0;
            if (waited >= Patience && Station > top) wanted = Shove;
            Speed = Speed < wanted ? Math.Min(wanted, Speed + Speeding * dt) : Math.Max(wanted, Speed - Braking * dt);
            Station = Math.Max(top, Station - Speed * dt);
        }
    }

    /// <summary>When the next truck sets off, and when one can be taken away without anyone seeing it go. Placeholder numbers.</summary>
    public sealed class TruckTimetable
    {
        public const double FirstWait = 20, MinWait = 45, MaxWait = 90;
        /// <summary>It sets off this far below whoever is furthest down, but never nearer than the second number.</summary>
        public const double Ahead = 450, TooNear = 220;
        /// <summary>Further than this from everyone, in a straight line, and it can go.</summary>
        public const double OutOfSight = 200;

        readonly SeededRandom rng;
        double wait = FirstWait;

        public TruckTimetable(ulong seed) => rng = new SeededRandom(seed);

        /// <summary>Call while no truck is out and someone is on the trail between camps.</summary>
        public bool SetsOff(double dt, double lead, Stage stage, out double station)
        {
            station = Math.Min(lead + Ahead, stage.EndStation - TruckRoute.Tail);
            wait -= dt;
            if (wait > 0 || station - lead < TooNear) return false; // too near the camp: wait for the next stage
            wait = MinWait + (MaxWait - MinWait) * rng.Value();
            return true;
        }

        /// <param name="highest">Station of whoever is furthest up the trail.</param>
        public static bool Finished(double station, double top, double highest, double nearest) =>
            nearest > OutOfSight && (station <= top + 0.01 || station < highest);
    }
}
