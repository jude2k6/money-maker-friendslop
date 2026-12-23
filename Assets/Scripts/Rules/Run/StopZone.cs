using System;
using Downhill.Rules.Mountain;

namespace Downhill.Rules.Run
{
    /// <summary>
    /// The ground of one stop, 0 at the top to 3 at the base, and who counts as being there. Positions are the
    /// mountain layout's own: x across and z downhill, metres.
    /// </summary>
    public readonly struct StopZone
    {
        // Placeholders, never playtested.
        /// <summary>A car further than this from the camp isn't there. Its driver left it behind.</summary>
        public const double LeftBehind = 60;
        /// <summary>How far below a camp someone can stray before the team has set off.</summary>
        public const double HeadStart = 30;

        public readonly double X, HalfWidth, StartZ, EndZ;

        public StopZone(double x, double halfWidth, double startZ, double endZ)
        {
            X = x;
            HalfWidth = halfWidth;
            StartZ = startZ;
            EndZ = endZ;
        }

        public static StopZone Of(MountainLayout layout, int stop)
        {
            var camp = layout.Camps[stop];
            return new StopZone(camp.X, layout.Config.campHalfWidth, camp.StartZ, camp.EndZ);
        }

        public bool Contains(MapPoint p) => DistanceTo(p) <= 0;

        /// <summary>In the camp, or already below it: the mountain is much wider than a camp, so some will miss it.</summary>
        public bool Reached(MapPoint p) => Contains(p) || p.Z > EndZ;

        /// <summary>Metres to the nearest edge, or 0 inside.</summary>
        public double DistanceTo(MapPoint p)
        {
            double dx = Math.Max(0, Math.Abs(p.X - X) - HalfWidth), dz = Math.Max(0, Math.Max(StartZ - p.Z, p.Z - EndZ));
            return Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// Someone who has arrived must be put back in camp. Nobody gets a head start, but until the whole team is
        /// waiting they may go back up to help the others.
        /// </summary>
        public bool MustComeBack(MapPoint p, bool everyoneWaiting) =>
            p.Z > EndZ + HeadStart || (everyoneWaiting && DistanceTo(p) > LeftBehind);

        /// <summary>Where cars are put down: two columns on the camp's top half, clear of the arch and the tents.</summary>
        public MapPoint CarSpot(int i) => new MapPoint(X + (i % 2 == 0 ? -3 : 3), StartZ + 18 + i / 2 % 2 * 9);

        /// <summary>Where cargo from the board is put when nobody has room to hold it.</summary>
        public MapPoint CargoSpot(int i) => new MapPoint(X - 12 - i % 3 * 2.5, StartZ + 18 + i / 3 % 3 * 2.5);

        /// <summary>The same for cargo that goes between two cars: behind the tents, with room to drive up to both ends. They lie along the camp.</summary>
        public MapPoint LongCargoSpot(int i) => new MapPoint(X + 21 + i % 2 * 5, StartZ + 17 + i / 2 % 4 * 6);
    }
}
