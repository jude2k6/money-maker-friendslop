using System;
using Downhill.Rules.Economy;
using Downhill.Rules.Mountain;

namespace Downhill.Rules.Run
{
    /// <summary>
    /// How far down the mountain someone is, for the route strip. It only goes by how far downhill they are, never by which
    /// bit of trail is nearest: the trail always descends, so every level has one place along it. That is why it can't jump
    /// between two bends, works however far from the trail they are, and is the same measure as the storm's. It gives
    /// away nothing about bends, shortcuts or hazards. Free of Unity, so it is tested.
    /// </summary>
    public static class RouteProgress
    {
        /// <summary>How much of the strip the stage being driven gets. The others share the rest. A placeholder.</summary>
        public const float CurrentShare = 0.6f;

        /// <summary>Metres along the trail at this level of the mountain. Goes on smoothly for as long as z does, from 0 to the trail's length.</summary>
        public static double StationAt(Trail trail, double z)
        {
            var points = trail.Points;
            int low = 0, high = points.Length - 1;
            if (!(z > points[low].Z)) return 0; // NaN too
            if (z >= points[high].Z) return trail.Length;
            while (high - low > 1)
            {
                int middle = (low + high) / 2;
                if (points[middle].Z <= z) low = middle;
                else high = middle;
            }
            return (low + (z - points[low].Z) / (points[high].Z - points[low].Z)) * Trail.Step;
        }

        /// <summary>Where a camp begins, in metres along the trail.</summary>
        public static double StationOf(MountainLayout layout, int stop) => StationAt(layout.Trail, layout.Camps[stop].StartZ);

        /// <summary>
        /// Metres of trail left to a stop. Someone level with it but off to one side hasn't arrived, so it is never less than
        /// the straight line there.
        /// </summary>
        public static double ToGo(MountainLayout layout, int stop, MapPoint p)
        {
            double along = StationOf(layout, stop) - StationAt(layout.Trail, p.Z);
            return Math.Max(along, StopZone.Of(layout, stop).DistanceTo(p));
        }

        /// <summary>The stage to give the most room: the one to this stop, or at the start line the first.</summary>
        public static int StageTo(int stop) => Math.Max(0, stop - 1);

        /// <summary>How far down the strip a place is: 0 at the start line, 1 at the base. Camps are where their ground begins.</summary>
        public static float PlaceOf(MountainLayout layout, int currentStage, double station)
        {
            int stages = layout.Camps.Length - 1;
            float other = stages > 1 ? (1f - CurrentShare) / (stages - 1) : 0f, top = 0f;
            double from = StationOf(layout, 0);
            for (int i = 0; i < stages; i++)
            {
                float share = stages == 1 ? 1f : i == currentStage ? CurrentShare : other;
                double to = StationOf(layout, i + 1);
                if (station < to) return top + share * (float)Math.Max(0, (station - from) / (to - from));
                top += share;
                from = to;
            }
            return 1f;
        }

        public static string Name(int stop) => stop == 0 ? "Start line" : stop == EconomyConfig.StagesPerMountain ? "Base" : $"Camp {stop}";
    }

    /// <summary>A distance rounded for showing, which doesn't flicker between two numbers when someone stands on the border between them.</summary>
    public struct SteadyMetres
    {
        const int Least = 10;
        /// <summary>To the nearest 10 m, or 100 m from a kilometre up. Never 0, as they would have arrived.</summary>
        public int Shown { get; private set; }

        public int Tick(double metres)
        {
            if (double.IsNaN(metres) || metres > 1e6) return Shown;
            int step = metres >= 1000 ? 100 : 10;
            if (Shown == 0 || Math.Abs(metres - Shown) > step * 0.75) Shown = Math.Max(Least, (int)Math.Round(metres / step) * step);
            return Shown;
        }
    }
}
