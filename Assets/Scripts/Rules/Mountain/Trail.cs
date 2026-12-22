using System;
using System.Collections.Generic;

namespace Downhill.Rules.Mountain
{
    /// <summary>
    /// The trail centreline as points a fixed distance apart. z always increases, so the trail
    /// can't cross itself, and any height that falls with z makes it descend all the way.
    /// </summary>
    public sealed class Trail
    {
        public const double Step = 2;
        const double CellSize = 16;

        public readonly MapPoint[] Points;
        /// <summary>tan(angle / 2) from straight downhill for each segment. Gives direction without Sin or Cos.</summary>
        public readonly double[] Headings;

        // For each map cell, the range of segments that can be within searchRadius of it.
        readonly double searchRadius;
        readonly int cellsX, cellsZ;
        readonly int[] first, last;

        internal Trail(List<MapPoint> points, List<double> headings, double width, double searchRadius)
        {
            Points = points.ToArray();
            Headings = headings.ToArray();
            this.searchRadius = searchRadius;
            cellsX = (int)(width / CellSize) + 1;
            cellsZ = (int)(Points[Points.Length - 1].Z / CellSize) + 1;
            first = new int[cellsX * cellsZ];
            last = new int[cellsX * cellsZ];
            for (int i = 0; i < first.Length; i++) { first[i] = int.MaxValue; last[i] = -1; }

            double reach = searchRadius + Step;
            for (int i = 0; i < Headings.Length; i++)
            {
                int x0 = CellX(Points[i].X - reach), x1 = CellX(Points[i].X + reach);
                int z0 = CellZ(Points[i].Z - reach), z1 = CellZ(Points[i].Z + reach);
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    int c = z * cellsX + x;
                    first[c] = Math.Min(first[c], i);
                    last[c] = i;
                }
            }
        }

        public double Length => Headings.Length * Step;

        public MapPoint PointAt(double station)
        {
            int i = SegmentAt(station);
            double t = station / Step - i;
            return new MapPoint(Points[i].X + (Points[i + 1].X - Points[i].X) * t, Points[i].Z + (Points[i + 1].Z - Points[i].Z) * t);
        }

        /// <summary>Unit driving direction.</summary>
        public void DirectionAt(double station, out double dx, out double dz) => Direction(Headings[SegmentAt(station)], out dx, out dz);

        /// <summary>
        /// Distance to the centreline and the nearest point on it. Returns false (and infinite
        /// distance) further away than anything here cares about.
        /// </summary>
        public bool Nearest(MapPoint p, out double distance, out double station, out double trailZ)
        {
            distance = double.PositiveInfinity;
            station = trailZ = 0;
            int c = CellZ(p.Z) * cellsX + CellX(p.X);
            for (int i = first[c]; i <= last[c]; i++)
            {
                // Cheap reject: most segments in range are further than the best so far.
                double dz = p.Z - Points[i].Z;
                if (dz > distance + Step || -dz > distance + Step) continue;
                double d = p.DistanceTo(Points[i], Points[i + 1], out double t);
                if (d >= distance) continue;
                distance = d;
                station = (i + t) * Step;
                trailZ = Points[i].Z + (Points[i + 1].Z - Points[i].Z) * t;
            }
            if (distance <= searchRadius) return true;
            distance = double.PositiveInfinity;
            return false;
        }

        internal static void Direction(double heading, out double dx, out double dz)
        {
            double h2 = heading * heading;
            dx = 2 * heading / (1 + h2);
            dz = (1 - h2) / (1 + h2);
        }

        int SegmentAt(double station) => Math.Max(0, Math.Min(Headings.Length - 1, (int)(station / Step)));
        int CellX(double x) => Math.Max(0, Math.Min(cellsX - 1, (int)(x / CellSize)));
        int CellZ(double z) => Math.Max(0, Math.Min(cellsZ - 1, (int)(z / CellSize)));
    }
}
