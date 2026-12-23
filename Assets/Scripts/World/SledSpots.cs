using System;
using System.Collections.Generic;
using Downhill.OnFoot;
using Downhill.Rules;
using Downhill.Rules.Mountain;

namespace Downhill.World
{
    /// <summary>Something to ride down on, lying beside the trail.</summary>
    public struct SledSpot
    {
        public RideKind kind;
        public MapPoint at;
        public float yaw; // degrees
    }

    /// <summary>
    /// Where sleds lie on a stage: every few hundred metres of trail, so a driver without a car is never far from one.
    /// The host puts them out. Plain C#, so it is tested.
    /// </summary>
    public static class SledSpots
    {
        const double Spacing = 400; // metres of trail. A placeholder
        const double Verge = 2.5, VergeWidth = 4;

        public static List<SledSpot> For(MountainLayout layout, Stage stage)
        {
            var random = SeededRandom.Stream(layout.Seed + (ulong)layout.MountainNumber, 3000 + stage.Index);
            var spots = new List<SledSpot>();
            for (double from = stage.StartStation + 60; from + Spacing / 2 < stage.EndStation; from += Spacing)
            {
                for (int tries = 0; tries < 12; tries++)
                {
                    double station = from + random.Value() * Spacing / 2;
                    double right = (layout.Config.trailHalfWidth + Verge + random.Value() * VergeWidth) * (random.Chance(0.5f) ? 1 : -1);
                    var on = layout.Trail.PointAt(station);
                    layout.Trail.DirectionAt(station, out double dx, out double dz);
                    var at = new MapPoint(on.X + dz * right, on.Z - dx * right);
                    if (!IsClear(layout, stage, at)) continue;
                    spots.Add(new SledSpot { kind = (RideKind)random.Range(0, 4), at = at, yaw = random.Range(0f, 360f) });
                    break;
                }
            }
            return spots;
        }

        static bool IsClear(MountainLayout layout, Stage stage, MapPoint p)
        {
            var ground = layout.SurfaceAt(p.X, p.Z);
            if (ground == Surface.Cliff || ground == Surface.Trees || ground == Surface.Trail) return false;
            foreach (var b in stage.Boulders) if (p.DistanceTo(b.Position) < b.Radius + 1.5) return false;
            return true;
        }
    }
}
