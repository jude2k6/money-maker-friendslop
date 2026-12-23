// Tests for turning a mountain layout into terrain and props (the Unity-free half of Assets/Scripts/World).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Downhill.Rules.Mountain;
using Downhill.OnFoot;
using Downhill.World;

static class WorldTests
{
    static int failures;
    static readonly MountainConfig Config = new MountainConfig();

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    sealed class Built { public MountainLayout Layout; public StageGround[] Ground; public List<Prop>[] Props; }

    public static int Run()
    {
        Console.WriteLine("Mountain in the world");
        double groundMs = 0, propMs = 0;
        var clock = new Stopwatch();
        // Full resolution, because that is what the numbers below are about. The gentlest and the steepest mountain.
        var all = new[] { (12345UL, 1), (7UL, 8) }.Select(id =>
        {
            var m = MountainGenerator.Build(id.Item1, id.Item2);
            clock.Restart();
            var ground = m.Stages.Select(s => new StageGround(m, s)).ToArray();
            groundMs += clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            var props = ground.Select(g => StageProps.For(m, g)).ToArray();
            propMs += clock.Elapsed.TotalMilliseconds;
            return new Built { Layout = m, Ground = ground, Props = props };
        }).ToList();
        int stages = all.Sum(b => b.Ground.Length);
        Console.WriteLine($"        per stage: ground {groundMs / stages:F0} ms on {Math.Max(1, Environment.ProcessorCount - 1)} threads, props {propMs / stages:F0} ms, {all.Sum(b => b.Props.Sum(p => p.Count)) / stages} props");

        GroundRules(all);
        Ledges();
        PropRules(all);
        Sleds(all);
        double Seen(double metres) => Math.Exp(-Math.Pow(WeatherMath.FogDensity(80f) * metres, 2));
        Check(Math.Abs(Seen(80) - 0.02) < 1e-4 && Seen(20) > 0.7, "80 m fog hides things at 80 m and leaves 20 m clear");
        return failures;
    }

    static void Sleds(List<Built> all)
    {
        bool enough = true, placed = true, apart = true, same = true;
        var kinds = new HashSet<RideKind>();
        foreach (var b in all)
        foreach (var stage in b.Layout.Stages)
        {
            var spots = SledSpots.For(b.Layout, stage);
            same &= spots.SequenceEqual(SledSpots.For(b.Layout, stage));
            enough &= spots.Count >= stage.TrailLength / 600 && spots.Count <= 12;
            foreach (var s in spots)
            {
                kinds.Add(s.kind);
                placed &= b.Layout.Trail.Nearest(s.at, out double d, out _, out _) && d > b.Layout.Config.trailHalfWidth && d < 20 && s.at.Z > stage.MinZ && s.at.Z < stage.MaxZ;
                foreach (var prop in b.Props[stage.Index])
                    if (prop.Kind == PropKind.Tree || prop.Kind == PropKind.Boulder) apart &= s.at.DistanceTo(new MapPoint(prop.X, prop.Z)) > 1;
            }
        }
        Check(enough && kinds.Count == 4, "there is something to ride every few hundred metres, of every kind");
        Check(placed && apart && same, "just off the trail, clear of trees and rocks, and in the same places each time");
    }

    static bool InRange(float[,] band)
    {
        foreach (float h in band) if (!(h >= 0 && h <= 1)) return false;
        return true;
    }

    static void GroundRules(List<Built> all)
    {
        const int last = StageGround.DefaultHeightResolution - 1;
        bool range = true, seam = true;
        double worst = 0, step = 0;
        foreach (var b in all)
        {
            for (int i = 0; i < b.Ground.Length; i++)
            {
                var g = b.Ground[i];
                step = Math.Max(step, g.SizeY / 32766);
                range &= g.Heights.All(InRange) && g.BaseY <= g.Stage.MinY && g.BaseY + g.SizeY >= g.Stage.MinY + g.Stage.SizeY;
                for (int k = 0; k <= last; k += 7)
                {
                    int xi = k, zi = k * 5 % (last + 1);
                    double exact = b.Layout.HeightAt(xi / (double)last * g.Stage.SizeX, g.Stage.MinZ + zi / (double)last * g.Stage.SizeZ);
                    worst = Math.Max(worst, Math.Abs(g.Sample(xi, zi) - exact) / (g.SizeY / 32766));
                }
                if (i == 0) continue;
                for (int xi = 0; xi <= last; xi++) seam &= Math.Abs(g.Sample(xi, 0) - b.Ground[i - 1].Sample(xi, last)) < 1e-9;
            }
        }
        Check(range, "height samples are 0 to 1 and each stage's range covers its ground");
        Check(worst < 0.51, $"stored heights are within half a step of the real ones (a step is at most {step * 100:F1} cm)");
        Check(seam, "both sides of every seam store exactly the same heights, right across the map");

        var top = all[0].Ground[0];
        Check(top.Heights.Sum(h => h.GetLength(0)) == top.HeightResolution && top.Surfaces.Sum(s => s.GetLength(0)) == top.SurfaceResolution, "the bands add up to the whole map");
        bool oneEach = true, rowsMatch = true;
        int res = top.SurfaceResolution;
        for (int k = 0; k < res; k++)
        {
            int xi = k * 3 % res;
            var band = top.Surfaces[k / StageGround.BandRows];
            var weights = Enumerable.Range(0, band.GetLength(2)).Select(l => band[k % StageGround.BandRows, xi, l]).ToArray();
            oneEach &= weights.Length == 5 && weights.Sum() == 1f;
            rowsMatch &= weights[(int)all[0].Layout.SurfaceAt(xi / (res - 1.0) * top.Stage.SizeX, top.Stage.MinZ + k / (res - 1.0) * top.Stage.SizeZ)] == 1f;
        }
        Check(oneEach, "every surface sample is exactly one surface");
        Check(rowsMatch, "surface samples are in [z, x] order and match the layout");
    }

    /// <summary>Are the car-killer ledges still ledges once sampled? Compares their steepest half metre with the exact ground.</summary>
    static void Ledges()
    {
        double exact = 0, built = 0;
        int count = 0;
        for (int i = 0; i < 4; i++)
        {
            var m = MountainGenerator.Build((ulong)i * 7919, i * 2 + 1);
            foreach (var stage in m.Stages.Where(s => s.Shortcuts.Any(c => c.Type == ShortcutType.CarKiller)).Take(1))
            {
                var g = new StageGround(m, stage, surfaceResolution: 64);
                foreach (var c in stage.Shortcuts.Where(c => c.Type == ShortcutType.CarKiller))
                {
                    double spacing = c.Length / Math.Floor(c.Length / Config.ledgeSpacing);
                    MapPoint a = c.Path[0], b = c.Path[^1];
                    MapPoint At(double d) => new MapPoint(a.X + (b.X - a.X) * d / c.Length, a.Z + (b.Z - a.Z) * d / c.Length);
                    double Steepest(Func<MapPoint, double> height, double lip) =>
                        Enumerable.Range(-15, 35).Max(k => (height(At(lip + k * 0.1)) - height(At(lip + k * 0.1 + 0.5))) / 0.5);
                    for (int n = 3; n < (int)(c.Length / spacing) - 3; n++) // the ends blend into the trail
                    {
                        double lip = (n + 0.88) * spacing;
                        exact += Steepest(p => m.HeightAt(p.X, p.Z), lip);
                        built += Steepest(p => g.HeightAt(p.X, p.Z), lip);
                        count++;
                    }
                }
            }
        }
        Check(built / exact > 0.85, $"car-killer ledges stay sharp: steepest part {built / count:F2} on the terrain, {exact / count:F2} by design ({count} ledges)");
    }

    static void PropRules(List<Built> all)
    {
        var stages = all.SelectMany(b => b.Ground.Zip(b.Props, (g, p) => (b.Layout, Ground: g, Props: p))).ToList();
        var repeat = all[0].Layout;
        Check(StageProps.For(repeat, new StageGround(repeat, repeat.Stages[0])).SequenceEqual(all[0].Props[0]), "the same mountain gets the same props");
        Check(stages.All(s => s.Props.All(p => p.Z >= s.Ground.Stage.MinZ && p.Z <= s.Ground.Stage.MaxZ && p.X >= 0 && p.X <= s.Ground.Stage.SizeX)), "every prop is on its own stage's terrain");
        Check(stages.All(s => s.Props.All(p => Math.Abs(p.DirX * p.DirX + p.DirZ * p.DirZ - 1) < 1e-9 && p.Size > 0 && p.Look >= 0 && p.Look < 1)), "directions, sizes and looks are valid");
        Check(stages.All(s => s.Props.Where(p => p.Kind != PropKind.Ramp).All(p => Math.Abs(p.Y - s.Ground.HeightAt(p.X, p.Z)) < 1e-9)), "everything stands on the ground");
        Check(stages.All(s => s.Props.Where(p => p.Kind == PropKind.Boulder).Select(p => (p.X, p.Z, p.Size)).SequenceEqual(
            s.Ground.Stage.Boulders.Select(b => (b.Position.X, b.Position.Z, b.Radius)))), "every boulder is there, at its layout radius");
        Check(stages.All(s => s.Props.Count(p => p.Kind == PropKind.Tree) == s.Layout.PlaceTrees(s.Ground.Stage).Count), "every tree is there");
        Check(all.All(b => b.Props.Sum(ps => ps.Count(p => p.Kind == PropKind.Arch)) == 4), "every camp has an arch");

        // Cliffs
        Check(stages.All(s => s.Props.Where(p => p.Kind == PropKind.CliffFlag).All(p => s.Ground.Stage.Ravines.Any(r => new MapPoint(p.X, p.Z).DistanceTo(r.A, r.B, out _) < r.HalfWidth + 4)
            && s.Layout.SurfaceAt(p.X, p.Z) != Surface.Cliff)), "cliff flags stand on firm ground at the edge of a ravine");
        Check(stages.All(s => s.Ground.Stage.Ravines.All(r => s.Props.Count(p => p.Kind == PropKind.CliffFlag && new MapPoint(p.X, p.Z).DistanceTo(r.A, r.B, out _) < r.HalfWidth + 4) >= 3)), "every ravine is flagged");
        Check(stages.All(s => s.Props.Where(p => p.Kind == PropKind.CliffFlag).All(p => s.Ground.Stage.Shortcuts.All(c => c.Path.All(q => q.DistanceTo(new MapPoint(p.X, p.Z)) > c.HalfWidth)))), "no flag stands on a jump's line");
        Check(stages.All(s => StageProps.For(s.Layout, s.Ground, rockslides: true).Count(p => p.Kind == PropKind.SignDanger) ==
            s.Props.Count(p => p.Kind == PropKind.SignDanger) + s.Ground.Stage.Rockslides.Count), "rockslides get a warning sign each, only when they are on");

        // Ramps
        double worstStep = 0, worstAngle = 0;
        bool allThere = true;
        foreach (var s in stages)
        {
            var wanted = s.Ground.Stage.TrailRamps.Concat(s.Ground.Stage.Shortcuts.Where(c => c.Ramp.HasValue).Select(c => c.Ramp.Value)).ToList();
            var ramps = s.Props.Where(p => p.Kind == PropKind.Ramp).ToList();
            allThere &= ramps.Select(p => (p.X, p.Z, p.DirX, p.DirZ)).SequenceEqual(wanted.Select(r => (r.Position.X, r.Position.Z, r.DirX, r.DirZ)));
            foreach (var p in ramps)
            {
                foreach (double right in new[] { -2.5, -1.2, 0, 1.2, 2.5 })
                {
                    const double back = -3.5;
                    double x = p.X + p.DirX * back + p.DirZ * right, z = p.Z + p.DirZ * back - p.DirX * right;
                    worstStep = Math.Max(worstStep, Math.Abs(p.Y + p.RiseAhead * back + p.RiseRight * right - s.Ground.HeightAt(x, z)));
                }
                double fall = (s.Ground.HeightAt(p.X - p.DirX * 3.5, p.Z - p.DirZ * 3.5) - s.Ground.HeightAt(p.X + p.DirX * 3.5, p.Z + p.DirZ * 3.5)) / 7;
                worstAngle = Math.Max(worstAngle, Math.Abs(fall + p.RiseAhead));
            }
        }
        Check(allThere, "every ramp is there, pointing the way it is driven");
        Check(worstStep < 0.3, $"no step onto a ramp taller than a wheel can climb (worst {worstStep * 100:F0} cm)");
        Check(worstAngle < 0.05, $"ramps follow the slope along the driving direction (worst {worstAngle:F3} off)");

        // Signs and markers: beside the trail, never on it, with signs facing up the hill.
        bool IsSign(Prop p) => p.Kind >= PropKind.SignJump && p.Kind <= PropKind.SignRight;
        Check(stages.All(s => s.Props.Where(p => IsSign(p) || p.Kind == PropKind.TrailMarker).All(p =>
            s.Layout.Trail.Nearest(new MapPoint(p.X, p.Z), out double d, out _, out _) && d > Config.trailHalfWidth + 0.5 && d < Config.trailHalfWidth + 3)), "signs and markers stand just off the trail");
        Check(stages.All(s => s.Props.Where(IsSign).All(p => p.DirZ < 0)), "signs face the cars coming down");
        Check(stages.All(s => s.Props.Count(p => p.Kind == PropKind.SignLeft || p.Kind == PropKind.SignRight) ==
            s.Ground.Stage.Shortcuts.Count(c => c.Visibility >= StageProps.SignpostedFrom)), "only signposted shortcuts have an arrow");
        Check(stages.SelectMany(s => s.Ground.Stage.Shortcuts.Where(c => c.Visibility >= StageProps.SignpostedFrom).Select(c => (s.Layout, s.Props, Shortcut: c))).All(q =>
        {
            // The arrow is just up the trail from the turning. Reading it, right is towards +x when driving straight down.
            var turn = q.Shortcut.Path[0];
            var arrow = q.Props.Where(p => p.Kind == PropKind.SignLeft || p.Kind == PropKind.SignRight).OrderBy(p => turn.DistanceTo(new MapPoint(p.X, p.Z))).First();
            var later = q.Shortcut.Path[Math.Min(8, q.Shortcut.Path.Length - 1)];
            q.Layout.Trail.DirectionAt(q.Shortcut.LeaveStation, out double dx, out double dz);
            double right = (later.X - turn.X) * dz - (later.Z - turn.Z) * dx;
            return right >= 0 == (arrow.Kind == PropKind.SignRight);
        }), "arrows point the way the shortcut goes");
        Check(stages.All(s => s.Props.Where(p => p.Kind == PropKind.TrailMarker).All(p => s.Ground.Stage.Shortcuts.All(c => c.Path.All(q => q.DistanceTo(new MapPoint(p.X, p.Z)) > c.HalfWidth)))),
            "no marker blocks a shortcut");
    }
}
