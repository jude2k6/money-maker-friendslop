using System;
using System.Collections.Generic;

namespace Downhill.Rules.Mountain
{
    public enum Surface : byte { Trail, Grass, Scree, Trees, Cliff }

    public enum AnimalKind : byte { Goat, Cow, Pig }

    public enum ShortcutType { Jump, TrickyLine, CarKiller }

    [Flags]
    public enum MountainModifiers { None = 0, Fog = 1, Ice = 2, Night = 4, Rockslides = 8, LoggingTruck = 16 }

    /// <summary>A position on the map (metres). x runs across the mountain and z runs downhill.</summary>
    public readonly struct MapPoint
    {
        public readonly double X, Z;
        public MapPoint(double x, double z) { X = x; Z = z; }

        public double DistanceTo(MapPoint o) => Math.Sqrt((X - o.X) * (X - o.X) + (Z - o.Z) * (Z - o.Z));

        /// <summary>Distance to the segment a-b, and how far along it (0..1) the nearest point is.</summary>
        public double DistanceTo(MapPoint a, MapPoint b, out double along)
        {
            double dx = b.X - a.X, dz = b.Z - a.Z;
            double lengthSq = dx * dx + dz * dz;
            along = lengthSq > 0 ? ((X - a.X) * dx + (Z - a.Z) * dz) / lengthSq : 0;
            along = Math.Max(0, Math.Min(1, along));
            return DistanceTo(new MapPoint(a.X + dx * along, a.Z + dz * along));
        }
    }

    /// <summary>A flat area on the trail. The trail runs straight downhill through its middle.</summary>
    public readonly struct Camp
    {
        public readonly double X, StartZ, EndZ;
        public Camp(double x, double startZ, double endZ) { X = x; StartZ = startZ; EndZ = endZ; }
    }

    public readonly struct Boulder
    {
        public readonly MapPoint Position;
        public readonly double Radius;
        public Boulder(MapPoint position, double radius) { Position = position; Radius = radius; }
    }

    /// <summary>A trench along the segment A-B. Already part of the height function.</summary>
    public readonly struct Ravine
    {
        public readonly MapPoint A, B;
        public readonly double HalfWidth;
        public Ravine(MapPoint a, MapPoint b, double halfWidth) { A = a; B = b; HalfWidth = halfWidth; }
    }

    /// <summary>A ramp prop to place on the ground. (DirX, DirZ) is the unit driving direction.</summary>
    public readonly struct Ramp
    {
        public readonly MapPoint Position;
        public readonly double DirX, DirZ;
        public Ramp(MapPoint position, double dirX, double dirZ) { Position = position; DirX = dirX; DirZ = dirZ; }
    }

    /// <summary>Animals of one kind that live together. Where they start: the host moves them from there.</summary>
    public sealed class Herd
    {
        public AnimalKind Kind;
        public MapPoint Home;
        public MapPoint[] Animals;
    }

    /// <summary>
    /// A place where rocks can come down across the trail. Every mountain has them, but nothing falls without the
    /// Rockslides modifier.
    /// </summary>
    public sealed class Rockslide
    {
        public double Station;              // where the middle of it crosses the trail
        public MapPoint Source;             // where the rocks wait, straight up the hill from there
        public double[] Radii;              // one per rock
    }

    public sealed class Shortcut
    {
        public ShortcutType Type;
        public MapPoint[] Path;             // first and last points are on the trail centreline
        public double HalfWidth;
        public double Length;
        public double LeaveStation, RejoinStation; // metres along the trail
        /// <summary>
        /// How obvious the way in should be: 0 is hidden, 1 is signposted. The spec hasn't settled
        /// hidden shortcuts against the "risk you can read" pillar, so nothing here acts on it.
        /// </summary>
        public double Visibility;
        public Ramp? Ramp;                  // jumps only: the take-off
        public Ravine? Gap;                 // jumps only: what is being jumped (also in Stage.Ravines)

        public double SkippedTrail => RejoinStation - LeaveStation;

        /// <summary>Distance to the path, and metres along it at the nearest point.</summary>
        internal double DistanceTo(MapPoint p, out double along)
        {
            double best = double.MaxValue, travelled = 0;
            along = 0;
            for (int i = 0; i + 1 < Path.Length; i++)
            {
                double length = Path[i].DistanceTo(Path[i + 1]);
                double d = p.DistanceTo(Path[i], Path[i + 1], out double t);
                if (d < best) { best = d; along = travelled + t * length; }
                travelled += length;
            }
            return best;
        }
    }

    /// <summary>
    /// One stage and the area its terrain covers: x from 0 to SizeX, z from MinZ to MinZ + SizeZ.
    /// Areas meet halfway down a camp, so a terrain seam always falls on flat ground.
    /// </summary>
    public sealed class Stage
    {
        public int Index;
        public double SizeX, MinZ, SizeZ;
        public double MinY, SizeY;                // every height in the area fits in this range
        public double StartStation, EndStation;   // trail between the camps, in metres along the trail
        public double DriveSeconds;               // at the config's average speed
        public readonly List<Shortcut> Shortcuts = new List<Shortcut>();
        public readonly List<Ravine> Ravines = new List<Ravine>();
        public readonly List<Boulder> Boulders = new List<Boulder>();
        public readonly List<Ramp> TrailRamps = new List<Ramp>();
        public readonly List<Herd> Herds = new List<Herd>();
        public readonly List<Rockslide> Rockslides = new List<Rockslide>();

        public double TrailLength => EndStation - StartStation;
        public double MaxZ => MinZ + SizeZ;
    }
}
