using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Mountain;
using Downhill.Rules.Run;
using Downhill.World;

namespace Downhill.EditorTools.Checks
{
    /// <summary>
    /// Looks over a generated mountain's props and camps. The height of the ground is asked for, so that it can be what
    /// Unity stored and not what the generator meant. Plain C#, so it is tested.
    /// </summary>
    public static class MountainRules
    {
        /// <summary>Height of the ground of a stage at x, z, in the mountain's own space.</summary>
        public delegate double GroundHeight(int stage, double x, double z);

        // How far from their middle these reach. The arch stands across the way in, so cars pass under it.
        static double Size(PropKind kind)
        {
            switch (kind)
            {
                case PropKind.Shack: return 3.7;
                case PropKind.Tent: return 1.8;
                case PropKind.ScrapPile: return 1.5;
                case PropKind.CargoBoard: case PropKind.RepairBench: return 1.2;
                case PropKind.Campfire: return 0.9;
                default: return 0.5;
            }
        }

        static bool IsCampProp(PropKind kind) => kind == PropKind.Arch || kind == PropKind.Tent || kind == PropKind.Campfire || kind >= PropKind.CargoBoard;

        /// <summary>The biggest gap between a prop and the ground, up or down, and what it is. Ramps lie across the ground, so only their ends count.</summary>
        public static double WorstFooting(MountainLayout layout, int stage, IEnumerable<Prop> props, GroundHeight ground, out string which)
        {
            double worst = 0;
            which = "";
            foreach (var p in props)
            {
                double gap = p.Kind == PropKind.Ramp ? RampStep(p, stage, ground) : Math.Abs(p.Y - ground(stage, p.X, p.Z));
                if (!(gap <= worst)) { worst = gap; which = $"{p.Kind} at ({p.X:0}, {p.Z:0}) on stage {stage + 1}"; } // so that NaN counts
            }
            return worst;
        }

        /// <summary>How high the step on to a ramp is, in the middle of its way on.</summary>
        static double RampStep(in Prop p, int stage, GroundHeight ground)
        {
            double back = -new MountainConfig().rampLength / 2;
            return Math.Abs(p.Y + p.RiseAhead * back - ground(stage, p.X + p.DirX * back, p.Z + p.DirZ * back));
        }

        /// <summary>The steepest ground in a camp, as metres up per metre along, over 4 m steps.</summary>
        public static double Steepest(MountainLayout layout, int stop, GroundHeight ground)
        {
            const double step = 4;
            var zone = StopZone.Of(layout, stop);
            double worst = 0;
            for (double z = zone.StartZ; z + step <= zone.EndZ; z += step)
            for (double x = zone.X - zone.HalfWidth; x + step <= zone.X + zone.HalfWidth; x += step)
            {
                // Terrains meet in the middle of a camp, so each step is taken on one of them.
                int stage = layout.StageAt(z + step / 2).Index;
                var on = layout.Stages[stage];
                double z0 = Math.Max(z, on.MinZ), z1 = Math.Min(z + step, on.MaxZ), here = ground(stage, x, z0);
                worst = Math.Max(worst, Math.Max(Math.Abs(ground(stage, x + step, z0) - here) / step, Math.Abs(ground(stage, x, z1) - here) / step));
            }
            return worst;
        }

        /// <summary>What is in the way in the camps: trees and rocks, or furniture where cars and cargo are put down.</summary>
        public static List<string> InTheWay(MountainLayout layout, IEnumerable<Prop> props)
        {
            var found = new List<string>();
            var zones = Enumerable.Range(0, layout.Camps.Length).Select(i => StopZone.Of(layout, i)).ToArray();
            foreach (var p in props)
            {
                var at = new MapPoint(p.X, p.Z);
                int stop = Array.FindIndex(zones, z => z.Contains(at));
                if (stop < 0) continue;
                if (!IsCampProp(p.Kind))
                {
                    if (p.Kind != PropKind.TrailMarker) found.Add($"{p.Kind} in camp {stop}");
                    continue;
                }
                if (p.Kind == PropKind.Arch) continue;
                double size = Size(p.Kind);
                for (int i = 0; i < 4; i++) if (zones[stop].CarSpot(i).DistanceTo(at) < size + 2.5) found.Add($"{p.Kind} where car {i + 1} is put down in camp {stop}");
                for (int i = 0; i < 9; i++) if (zones[stop].CargoSpot(i).DistanceTo(at) < size + 0.6) found.Add($"{p.Kind} where cargo is put down in camp {stop}");
                for (int i = 0; i < 8; i++)
                {
                    // They lie along the camp, two metres each way.
                    var s = zones[stop].LongCargoSpot(i);
                    double along = Math.Max(0, Math.Abs(s.Z - p.Z) - 2), across = Math.Abs(s.X - p.X);
                    if (Math.Sqrt(along * along + across * across) < size + 0.4) found.Add($"{p.Kind} where the log is put down in camp {stop}");
                }
            }
            return found;
        }

        /// <summary>Trees and boulders standing on the trail.</summary>
        public static List<string> OnTheTrail(MountainLayout layout, IEnumerable<Prop> props)
        {
            double half = new MountainConfig().trailHalfWidth;
            var found = new List<string>();
            foreach (var p in props)
            {
                if (p.Kind != PropKind.Tree && p.Kind != PropKind.Boulder) continue;
                double reach = p.Kind == PropKind.Boulder ? p.Size : 0.3;
                if (layout.Trail.Nearest(new MapPoint(p.X, p.Z), out double away, out _, out _) && away < half + reach) found.Add($"{p.Kind} at ({p.X:0}, {p.Z:0})");
            }
            return found;
        }

        /// <summary>How many props, trees and pieces of ground cover there are, as one line.</summary>
        public static string Describe(IReadOnlyCollection<Prop> props, long cover) =>
            $"{props.Count} props ({props.Count(p => p.Kind == PropKind.Tree)} trees, {props.Count(p => p.Kind == PropKind.Boulder)} boulders) and {cover} pieces of ground cover";
    }
}
