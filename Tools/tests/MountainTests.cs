// Tests for the mountain generator (Assets/Scripts/Rules/Mountain): rules every mountain must
// keep, checked over many seeds and mountain numbers.
using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Mountain;

static class MountainTests
{
    static int failures;
    static readonly MountainConfig Config = new MountainConfig();

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    /// <summary>One rule over all mountains. Reports the first mountain that broke it.</summary>
    static void CheckAll(IEnumerable<MountainLayout> mountains, string rule, Func<MountainLayout, bool> holds)
    {
        var broken = mountains.Where(m => !holds(m)).ToList();
        Check(broken.Count == 0, rule + (broken.Count == 0 ? "" : $" ({broken.Count} broke it, first: seed {broken[0].Seed}, mountain {broken[0].MountainNumber})"));
    }

    public static int Run()
    {
        Console.WriteLine("Mountain generator");
        // 204 seeds spread over mountains 1 to 12 (the cap is 8).
        var all = Enumerable.Range(0, 204).Select(i => MountainGenerator.Build((ulong)i * 7919, i % 12 + 1)).ToList();
        var few = all.Take(12).ToList(); // for the checks that sample a lot of ground

        Determinism(all);
        TrailRules(all);
        GroundRules(all, few);
        FeatureRules(all, few);
        DifficultyRules(all);
        BadInput();
        return failures;
    }

    static void Determinism(List<MountainLayout> all)
    {
        Check(all.Take(6).All(m => MountainGenerator.Build(m.Seed, m.MountainNumber).Checksum() == m.Checksum()), "same seed and number give the same mountain");
        Check(all.Take(40).Select(m => m.Checksum()).Distinct().Count() == 40, "different seeds give different mountains");
        Check(MountainGenerator.Build(5, 1).Checksum() != MountainGenerator.Build(5, 2).Checksum(), "the next mountain of a run is different");
        // Catches accidental changes, and lets another platform prove it agrees. Update it whenever
        // the generator or the config defaults change on purpose.
        ulong pinned = MountainGenerator.Build(12345, 4).Checksum();
        Check(pinned == PinnedChecksum, $"seed 12345 mountain 4 matches the pinned checksum (got 0x{pinned:X})");
    }
    const ulong PinnedChecksum = 0xF0477656B17D36DF;

    static void TrailRules(List<MountainLayout> all)
    {
        CheckAll(all, "three stages, each 3 to 5 minutes at the assumed speed", m => m.Stages.Length == 3 &&
            m.Stages.All(s => s.DriveSeconds >= 180 && s.DriveSeconds <= 300 && Math.Abs(s.TrailLength / Config.averageTrailSpeed - s.DriveSeconds) < 1e-6));
        CheckAll(all, "stages and trail are continuous from top to bottom", m =>
        {
            var p = m.Trail.Points;
            for (int i = 1; i < p.Length; i++) if (Math.Abs(p[i].DistanceTo(p[i - 1]) - Trail.Step) > 1e-6) return false;
            return m.Stages[0].MinZ == 0 && m.Stages[1].MinZ == m.Stages[0].MaxZ && m.Stages[2].MinZ == m.Stages[1].MaxZ
                && Math.Abs(p[^1].Z - m.TotalLength) < 1e-6;
        });
        CheckAll(all, "trail and its banks stay inside the edge walls", m =>
            m.Trail.Points.All(p => p.X - Config.TrailReach > Config.edgeWallWidth && p.X + Config.TrailReach < Config.width - Config.edgeWallWidth));
        CheckAll(all, "turns are no tighter than the minimum radius", m =>
        {
            // Angle between consecutive segments, measured from the points themselves.
            var p = m.Trail.Points;
            for (int i = 2; i < p.Length; i++)
            {
                double ax = p[i - 1].X - p[i - 2].X, az = p[i - 1].Z - p[i - 2].Z, bx = p[i].X - p[i - 1].X, bz = p[i].Z - p[i - 1].Z;
                double angle = Math.Abs(Math.Atan2(ax * bz - az * bx, ax * bx + az * bz));
                if (Trail.Step / angle < Config.minTurnRadius * 0.98) return false;
            }
            return true;
        });
        CheckAll(all, "trail always descends, never steeper than the limit", m =>
        {
            const int every = 8; // points; the slope changes far more slowly than that
            var p = m.Trail.Points;
            for (int i = every; i < p.Length; i += every)
            {
                double slope = (m.HeightAt(p[i - every].X, p[i - every].Z) - m.HeightAt(p[i].X, p[i].Z)) / (Trail.Step * every);
                if (slope <= 0 || slope > Config.MaxSlope) return false;
            }
            return true;
        });
        CheckAll(all, "trail never overlaps itself, banks included", m =>
        {
            // Points further apart along the trail than a tight half turn must be further apart than two banks.
            var p = m.Trail.Points;
            double apart = 2 * Config.TrailReach;
            int skip = (int)(Math.PI * Config.minTurnRadius * 1.6 / Trail.Step);
            for (int i = 0; i < p.Length; i += 3) // every 6 m is plenty against a 44 m gap
                for (int j = i + skip; j < p.Length && p[j].Z - p[i].Z < apart; j += 3) // z only increases
                    if (p[i].DistanceTo(p[j]) < apart) return false;
            return true;
        });
        Check(all.SelectMany(m => m.Stages).Average(s => s.TrailLength / s.SizeZ) > 1.25, "trail really winds");
    }

    static void GroundRules(List<MountainLayout> all, List<MountainLayout> few)
    {
        CheckAll(all, "trail is level from side to side and surfaced as trail", m =>
        {
            for (double s = 1 + m.Seed % 110; s < m.Trail.Length; s += 110)
            {
                var c = m.Trail.PointAt(s);
                m.Trail.DirectionAt(s, out double dx, out double dz);
                foreach (double side in new[] { -5.8, -3, 0, 3, 5.8 })
                {
                    double x = c.X + dz * side, z = c.Z - dx * side;
                    if (z < 0 || z > m.TotalLength) continue;
                    if (Math.Abs(m.HeightAt(x, z) - m.HeightAt(c.X, c.Z)) > 0.35 || m.SurfaceAt(x, z) != Surface.Trail) return false;
                }
            }
            return true;
        });
        CheckAll(all, "camps are nearly flat", m => m.Camps.All(c =>
        {
            double min = double.MaxValue, max = double.MinValue;
            for (double z = c.StartZ; z <= c.EndZ; z += 8)
            for (double x = c.X - Config.campHalfWidth; x <= c.X + Config.campHalfWidth; x += 6)
            {
                double h = m.HeightAt(x, z);
                min = Math.Min(min, h); max = Math.Max(max, h);
            }
            return max - min <= Config.campLength * Config.campGrade + 0.01;
        }));
        CheckAll(all, "height is continuous where stages join, right across the map", m =>
        {
            foreach (var s in m.Stages.Skip(1))
                for (double x = 0; x <= Config.width; x += 5)
                    if (Math.Abs(m.HeightAt(x, s.MinZ - 1e-6) - m.HeightAt(x, s.MinZ + 1e-6)) > 1e-3) return false;
            return true;
        });
        CheckAll(few, "height has no breaks anywhere (sampled every 1 cm along lines)", m =>
        {
            // Down the fall line, through a different part of each mountain.
            // The steepest thing by design is a ravine wall, roughly 8 m per metre.
            double x0 = 60 + m.Seed % 440, last = double.NaN;
            var stage = m.Stages[m.MountainNumber % 3];
            for (double z = stage.MinZ; z < stage.MinZ + 250; z += 0.01)
            {
                double h = m.HeightAt(x0, z);
                if (Math.Abs(h - last) > 0.15) return false;
                last = h;
            }
            return true;
        });
        CheckAll(few, "every height fits the stage's vertical range, and samples come out as 0 to 1", m => m.Stages.All(s =>
        {
            foreach (float h in m.SampleHeights(s, 33)) if (!(h >= 0 && h <= 1)) return false;
            return s.Ravines.All(r => m.HeightAt(r.A.X, r.A.Z) >= s.MinY);
        }));
        CheckAll(few, "neighbouring stage samples agree along the seam", m =>
        {
            var a = m.SampleHeights(m.Stages[0], 33);
            var b = m.SampleHeights(m.Stages[1], 33);
            for (int x = 0; x < 33; x++)
                if (Math.Abs(a[32, x] * m.Stages[0].SizeY + m.Stages[0].MinY - b[0, x] * m.Stages[1].SizeY - m.Stages[1].MinY) > 0.001) return false;
            return true;
        });

        // Patches: a point 5 m away should nearly always be the same surface, and every surface should turn up.
        int same = 0, total = 0;
        var counts = new int[5];
        foreach (var m in few)
            for (double z = 5; z < m.TotalLength - 5; z += 31)
            for (double x = 60; x < 500; x += 23)
            {
                var here = m.SurfaceAt(x, z);
                counts[(int)here]++;
                total++;
                if (m.SurfaceAt(x + 5, z) == here) same++;
            }
        Check(same > total * 0.85, $"surfaces come in patches ({100 * same / total}% match 5 m away)");
        Check(counts.All(c => c > 0), "all five surfaces are used");
    }

    static void FeatureRules(List<MountainLayout> all, List<MountainLayout> few)
    {
        // Plain search over the points, so the generator's own lookup isn't marking its own work.
        // z only increases along the trail, so points more than 60 m up or down can be skipped.
        double TrailDistance(MountainLayout m, MapPoint p)
        {
            var points = m.Trail.Points;
            int lo = 0, hi = points.Length;
            while (lo < hi) { int mid = (lo + hi) / 2; if (points[mid].Z < p.Z - 60) lo = mid + 1; else hi = mid; }
            double best = 60;
            for (int i = lo; i < points.Length && points[i].Z < p.Z + 60; i++) best = Math.Min(best, points[i].DistanceTo(p));
            return best;
        }
        bool ClearOfCamps(MountainLayout m, MapPoint p, double margin) => m.Camps.All(c => p.Z < c.StartZ - margin || p.Z > c.EndZ + margin);
        IEnumerable<MapPoint> Along(Ravine r) => Enumerable.Range(0, 41).Select(i =>
            new MapPoint(r.A.X + (r.B.X - r.A.X) * i / 40, r.A.Z + (r.B.Z - r.A.Z) * i / 40));

        CheckAll(all, "boulders and ravines leave the trail clear", m => m.Stages.All(s =>
            s.Boulders.All(b => TrailDistance(m, b.Position) > Config.trailHalfWidth + b.Radius + 1) &&
            s.Ravines.All(r => Along(r).All(p => TrailDistance(m, p) > Config.TrailReach + r.HalfWidth))));
        var wooded = all.Take(6).ToDictionary(m => m, m => m.PlaceTrees(m.Stages[m.MountainNumber % 3])); // one stage each, mountains 1 to 6
        CheckAll(wooded.Keys, "trees leave the trail, shortcuts and camps clear", m => wooded[m].All(t =>
            m.SurfaceAt(t.X, t.Z) == Surface.Trees && TrailDistance(m, t) > Config.trailHalfWidth + 2 &&
            m.Camps.All(c => Math.Abs(t.X - c.X) > Config.campHalfWidth || t.Z < c.StartZ || t.Z > c.EndZ) &&
            m.StageAt(t.Z).Shortcuts.All(c => Math.Abs(c.Path[0].Z - t.Z) > c.Length + 10 || c.Path.All(p => p.DistanceTo(t) > c.HalfWidth))));
        Check(wooded.Values.All(trees => trees.Count > 100), "there are trees on every stage tried");
        CheckAll(all, "a trail ramp leaves a lane at least 4 m wide beside it", m => m.Stages.All(s => s.TrailRamps.All(r =>
        {
            double off = TrailDistance(m, r.Position);
            return off + Config.rampHalfWidth <= Config.trailHalfWidth && Config.trailHalfWidth + off - Config.rampHalfWidth >= 4;
        })));
        CheckAll(all, "nothing is placed in or right next to a camp", m => m.Stages.All(s =>
            s.Boulders.All(b => ClearOfCamps(m, b.Position, 30)) && s.TrailRamps.All(r => ClearOfCamps(m, r.Position, 30)) &&
            s.Ravines.All(r => Along(r).All(p => ClearOfCamps(m, p, 30))) && s.Shortcuts.All(c => c.Path.All(p => ClearOfCamps(m, p, 30)))));
        CheckAll(all, "features belong to the stage whose area they are in", m => m.Stages.All(s =>
            s.Boulders.Select(b => b.Position).Concat(s.Shortcuts.SelectMany(c => c.Path)).Concat(s.Ravines.SelectMany(Along)).All(p => p.Z > s.MinZ && p.Z < s.MaxZ)));

        CheckAll(all, "animals start on open grass, clear of the trail, camps, ravines and each other", m => m.Stages.All(s => s.Herds.All(h =>
            h.Animals.Length >= Config.minHerd && h.Animals.Length <= Config.maxHerd && h.Animals.All(p =>
                m.SurfaceAt(p.X, p.Z) == Surface.Grass && TrailDistance(m, p) > Config.trailHalfWidth + 3 && ClearOfCamps(m, p, 30) && p.Z > s.MinZ && p.Z < s.MaxZ &&
                s.Ravines.All(r => p.DistanceTo(r.A, r.B, out _) > r.HalfWidth + 6) && h.Animals.Count(o => o.DistanceTo(p) < 3) == 1))));
        CheckAll(all, "rockslides wait above the trail with a clear way down to it", m => m.Stages.All(s => s.Rockslides.All(r =>
        {
            var on = m.Trail.PointAt(r.Station);
            return r.Station > s.StartStation + 80 && r.Station < s.EndStation && ClearOfCamps(m, r.Source, 30) && TrailDistance(m, r.Source) > Config.trailHalfWidth + 3
                && Math.Abs(on.X - r.Source.X) < 1e-6 && m.HeightAt(r.Source.X, r.Source.Z) - m.HeightAt(on.X, on.Z) >= Config.minSlideDrop
                && r.Radii.All(size => size >= Config.minSlideRock && size <= Config.maxSlideRock)
                && s.Boulders.All(b => Math.Abs(b.Position.X - on.X) > Config.slideHalfWidth || b.Position.Z < r.Source.Z || b.Position.Z > on.Z);
        })));
        var stagesNow = all.SelectMany(m => m.Stages).ToList();
        Check(stagesNow.Count(s => s.Herds.Count > 0) > stagesNow.Count * 0.9, $"nearly every stage has animals (average {stagesNow.Average(s => s.Herds.Sum(h => h.Animals.Length)):F1})");
        Check(all.All(m => m.Stages.Any(s => s.Rockslides.Count > 0)), $"every mountain has somewhere for rocks to fall (average {stagesNow.Average(s => s.Rockslides.Count):F1} a stage)");

        CheckAll(all, "shortcuts start and end on the trail and are shorter than what they skip", m => m.Stages.All(s => s.Shortcuts.All(c =>
        {
            double length = 0;
            for (int i = 1; i < c.Path.Length; i++) length += c.Path[i].DistanceTo(c.Path[i - 1]);
            return c.Path[0].DistanceTo(m.Trail.PointAt(c.LeaveStation)) < 1e-6 && c.Path[^1].DistanceTo(m.Trail.PointAt(c.RejoinStation)) < 1e-6
                && Math.Abs(length - c.Length) < 1e-6 && length <= Config.maxShortcutRatio * c.SkippedTrail && c.Visibility >= 0 && c.Visibility <= 1;
        })));
        CheckAll(all, "a shortcut's own ground has no boulder on it, and no ravine except a jump's gap", m => m.Stages.All(s => s.Shortcuts.All(c =>
            c.Path.All(p => s.Boulders.All(b => b.Position.DistanceTo(p) > c.HalfWidth) &&
                s.Ravines.All(r => c.Gap.HasValue && r.Equals(c.Gap.Value) || p.DistanceTo(r.A, r.B, out _) > r.HalfWidth + c.HalfWidth)))));
        CheckAll(all, "shortcuts can be driven: no wall down or up, apart from a jump's gap", m => m.Stages.All(s => s.Shortcuts.All(c =>
        {
            for (int i = 1; i < c.Path.Length; i++)
            {
                MapPoint a = c.Path[i - 1], b = c.Path[i];
                if (c.Gap.HasValue && a.DistanceTo(c.Gap.Value.A, c.Gap.Value.B, out _) < c.Gap.Value.HalfWidth + 7) continue;
                double slope = (m.HeightAt(a.X, a.Z) - m.HeightAt(b.X, b.Z)) / a.DistanceTo(b);
                if (slope > 1 || slope < -0.25) return false;
            }
            return true;
        })));
        CheckAll(all, "jumps, and only jumps, have a ramp and a deep gap", m => m.Stages.All(s => s.Shortcuts.All(c =>
        {
            if (c.Type != ShortcutType.Jump) return !c.Gap.HasValue && !c.Ramp.HasValue;
            var mid = new MapPoint((c.Path[0].X + c.Path[^1].X) / 2, (c.Path[0].Z + c.Path[^1].Z) / 2);
            var lip = c.Ramp.Value.Position;
            return m.HeightAt(lip.X, lip.Z) - m.HeightAt(mid.X, mid.Z) > 15;
        })));
        var perStage = all.SelectMany(m => m.Stages).ToList();
        Check(perStage.All(s => s.Shortcuts.Count >= 1), $"every stage has a shortcut (average {perStage.Average(s => s.Shortcuts.Count):F1})");
        Check(perStage.All(s => s.TrailRamps.Count >= 1), $"every stage has a trail jump (average {perStage.Average(s => s.TrailRamps.Count):F1})");
        foreach (ShortcutType type in Enum.GetValues(typeof(ShortcutType)))
        {
            int n = perStage.Sum(s => s.Shortcuts.Count(c => c.Type == type));
            Check(n > perStage.Sum(s => s.Shortcuts.Count) / 10, $"{type} shortcuts are common enough ({n})");
        }
    }

    static void DifficultyRules(List<MountainLayout> all)
    {
        // Averages over the 17 seeds there are for each mountain number.
        double Grade(List<MountainLayout> ms) => ms.Average(m => m.TotalDrop / m.TotalLength);
        double Hazards(List<MountainLayout> ms) => ms.SelectMany(m => m.Stages).Average(s => (s.Boulders.Count + s.Ravines.Count) / s.TrailLength * 1000);
        double Modifiers(List<MountainLayout> ms) => ms.Average(m => Enum.GetValues(typeof(MountainModifiers)).Cast<MountainModifiers>().Count(f => f != 0 && m.Modifiers.HasFlag(f)));
        double Trees(List<MountainLayout> ms) => ms.Average(m =>
        {
            int trees = 0, total = 0;
            for (double z = 5; z < m.TotalLength; z += 97)
            for (double x = 60; x < 500; x += 53, total++)
                if (m.SurfaceAt(x, z) == Surface.Trees) trees++;
            return (double)trees / total;
        });

        List<MountainLayout> At(int number) => all.Where(m => m.MountainNumber == number).ToList();
        var first = At(1); var middle = At(4); var cap = At(Config.capMountain); var beyond = At(Config.capMountain + 3);
        foreach (var (name, value) in new (string, Func<List<MountainLayout>, double>)[] { ("steepness", Grade), ("boulders and ravines per km", Hazards), ("modifiers", Modifiers), ("share of ground that is trees", Trees) })
        {
            double a = value(first), b = value(middle), c = value(cap), d = value(beyond);
            // Past the cap only the dice differ.
            Check(a < b && b < c && Math.Abs(d - c) < (c - a) * 0.35, $"{name} rises, then caps ({a:F2}, {b:F2}, {c:F2}, then {d:F2})");
        }
        Check(Config.Difficulty(1) == 0 && Config.Difficulty(8) == 1 && Config.Difficulty(500) == 1, "difficulty goes from 0 to 1 and stays there");
        Check(first.Concat(cap).All(m => m.Modifiers != MountainModifiers.None), "every mountain has a modifier");
        var seen = first.Concat(middle).Concat(cap).Aggregate(MountainModifiers.None, (f, m) => f | m.Modifiers);
        Check((int)seen == 31, "every modifier turns up");
    }

    static void BadInput()
    {
        bool Throws<T>(Action a) where T : Exception { try { a(); return false; } catch (T) { return true; } }
        Check(Throws<ArgumentOutOfRangeException>(() => MountainGenerator.Build(1, 0)), "mountain 0 is refused");
        Check(Throws<ArgumentException>(() => MountainGenerator.Build(1, 1, new MountainConfig { minTurnRadius = 10 })), "a turn radius that would fold the banks is refused");
    }
}
