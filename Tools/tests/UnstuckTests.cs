// Tests for getting unstuck (Assets/Scripts/OnFoot/UnstuckRules.cs), on real generated mountains.
using System;
using System.Linq;
using Downhill.OnFoot;
using Downhill.Rules.Mountain;

static class UnstuckTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        Console.WriteLine("Getting unstuck");
        var hold = new HoldTimer();
        int fired = 0, firedAt = 0;
        for (int i = 1; i <= 100; i++) if (hold.Tick(true, 3f, .1f)) { fired++; firedAt = i; }
        Check(fired == 1 && firedAt >= 30 && firedAt <= 31, "holding the button asks once, after 3 seconds");
        hold.Tick(false, 3f, .1f);
        for (int i = 0; i < 25; i++) hold.Tick(true, 3f, .1f);
        bool early = !hold.Waiting || hold.Tick(false, 3f, .1f);
        for (int i = 0; i < 25; i++) early |= hold.Tick(true, 3f, .1f);
        Check(!early, "and letting go starts it again, so a tap only flips the car");

        Check(UnstuckRules.Check(0, float.PositiveInfinity) == UnstuckAnswer.Done && UnstuckRules.Check(1, 31) == UnstuckAnswer.Done, "someone who is still gets put back");
        Check(UnstuckRules.Check(5, 31) == UnstuckAnswer.Moving && UnstuckRules.Check(float.NaN, 31) == UnstuckAnswer.Moving, "nobody who is on the move");
        Check(UnstuckRules.Check(0, 29) == UnstuckAnswer.TooSoon, "and nobody twice in half a minute");

        bool found = true, neverDown = true, nearest = true, backIsUp = true, level = true, shortOfCamp = true, ravines = true, clear = true;
        int seen = 0;
        double furthest = 0;
        foreach (var (seed, number) in new[] { (12345UL, 1), (7UL, 8), (99UL, 4) })
        {
            var m = MountainGenerator.Build(seed, number);
            foreach (var stage in m.Stages)
            {
                foreach (var r in stage.Ravines)
                foreach (double t in new[] { 0, .5, 1 })
                {
                    seen++;
                    var p = new MapPoint(r.A.X + (r.B.X - r.A.X) * t, r.A.Z + (r.B.Z - r.A.Z) * t);
                    ravines &= UnstuckRules.InRavine(m, p);
                    if (!UnstuckRules.FindStation(m.Trail, p, double.PositiveInfinity, out double station)) { found = false; continue; }
                    var to = m.Trail.PointAt(station);
                    neverDown &= to.Z <= p.Z + 1e-6;
                    double d = p.DistanceTo(to);
                    furthest = Math.Max(furthest, d);
                    nearest &= m.Trail.Points.All(q => q.Z > p.Z || p.DistanceTo(q) >= d - 1e-6);
                    backIsUp &= m.Trail.PointAt(Math.Max(0, station - UnstuckRules.StepBack)).Z <= to.Z;
                    clear &= !UnstuckRules.InRavine(m, to) && m.SurfaceAt(to.X, to.Z) == Surface.Trail;
                }
                // Beside the next camp, but not in it.
                var camp = m.Camps[stage.Index + 1];
                var beside = new MapPoint(camp.X + 60, camp.EndZ - 1);
                found &= UnstuckRules.FindStation(m.Trail, beside, camp.StartZ - UnstuckRules.ShortOfCamp, out double before);
                shortOfCamp &= m.Trail.PointAt(before).Z < camp.StartZ;
            }
            foreach (double station in new[] { 0, 100, m.Trail.Length / 2, m.Trail.Length })
            {
                found &= UnstuckRules.FindStation(m.Trail, m.Trail.PointAt(station), double.PositiveInfinity, out double same);
                level &= Math.Abs(same - station) <= Trail.Step + 1e-6;
            }
            ravines &= !UnstuckRules.InRavine(m, m.Trail.PointAt(500));
            level &= UnstuckRules.IsOn(m, m.Trail.PointAt(500)) && !UnstuckRules.IsOn(m, new MapPoint(-200, 50)) && !UnstuckRules.IsOn(m, new MapPoint(double.NaN, 50));
        }
        Console.WriteLine($"        {seen} places in ravines, at most {furthest:F0} m from where they come out");
        Check(found && seen > 20 && ravines, "every ravine is known as one, and has a way back to the trail");
        Check(neverDown && backIsUp, "never further down the mountain, even when the first place is taken");
        Check(nearest, "but the nearest there is");
        Check(clear, "on the trail itself, and not in another ravine");
        Check(level, "someone already on the trail stays where they are");
        Check(shortOfCamp, "and someone who missed the camp isn't put into it");
        Check(Enum.GetValues(typeof(UnstuckAnswer)).Cast<UnstuckAnswer>().Select(a => UnstuckRules.Words(a, 7)).Distinct().Count() == 5 && UnstuckRules.Words(UnstuckAnswer.TooSoon, 7).Contains("7"), "every answer says something else");
        return failures;
    }
}
