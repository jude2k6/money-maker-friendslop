// Tests for the route strip (Rules/Run/RouteProgress.cs).
using System;
using System.Linq;
using Downhill.Rules;
using Downhill.Rules.Mountain;
using Downhill.Rules.Run;

static class RouteTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        failures = 0;
        Console.WriteLine("The route strip");
        var layouts = new[] { MountainGenerator.Build(12345, 1), MountainGenerator.Build(777, 4) };
        foreach (var layout in layouts) Along(layout);
        Strip(layouts[0]);
        Steady();
        return failures;
    }

    static void Along(MountainLayout layout)
    {
        var trail = layout.Trail;
        string which = $"mountain {layout.MountainNumber}: ";
        double off = 0;
        for (double s = 0; s <= trail.Length; s += 7.3) off = Math.Max(off, Math.Abs(RouteProgress.StationAt(trail, trail.PointAt(s).Z) - s));
        Check(off < 0.01, which + "on the trail it is the distance along it");
        Check(RouteProgress.StationAt(trail, -50) == 0 && RouteProgress.StationAt(trail, 1e9) == trail.Length && RouteProgress.StationAt(trail, double.NaN) == 0,
            which + "above the top and below the bottom it stops at the ends");

        // Straight down the map, right across every bend, half a metre at a time.
        double last = 0, jump = 0, back = 0;
        for (double z = 0; z < layout.TotalLength; z += 0.5)
        {
            double s = RouteProgress.StationAt(trail, z);
            jump = Math.Max(jump, s - last);
            back = Math.Max(back, last - s);
            last = s;
        }
        Check(back == 0 && jump < 2.5, which + $"cutting across the bends it only goes on, and never jumps (at most {jump:0.0} m for each half metre)");

        // Along both edges of the trail, where being on the inside of a bend might seem like going back.
        bool forwards = true;
        foreach (double side in new[] { -6.0, 6.0 })
        {
            last = 0;
            for (double s = 0; s < trail.Length; s += 1)
            {
                var p = trail.PointAt(s);
                trail.DirectionAt(s, out double dx, out double dz);
                double now = RouteProgress.StationAt(trail, p.Z - dx * side);
                forwards &= now >= last - 12; // where the trail's own segments meet
                last = Math.Max(last, now);
            }
        }
        Check(forwards, which + "nor does driving along the edge of the trail go backwards");

        for (int stop = 1; stop <= 3; stop++)
        {
            var camp = layout.Camps[stop];
            double start = RouteProgress.StationOf(layout, stop - 1);
            double all = RouteProgress.ToGo(layout, stop, trail.PointAt(start));
            Check(Math.Abs(all - (RouteProgress.StationOf(layout, stop) - start)) < 1 && RouteProgress.ToGo(layout, stop, new MapPoint(camp.X, camp.StartZ + 1)) == 0,
                which + $"to stop {stop} it is the whole stage from the last one, {all:0} m, and nothing once there");
            Check(RouteProgress.ToGo(layout, stop, new MapPoint(camp.X + 100, camp.StartZ + 20)) > 60, which + "someone level with it, but off to the side, isn't there yet");
        }
    }

    static void Strip(MountainLayout layout)
    {
        for (int stage = 0; stage < 3; stage++)
        {
            var at = Enumerable.Range(0, 4).Select(i => RouteProgress.PlaceOf(layout, stage, RouteProgress.StationOf(layout, i))).ToArray();
            Check(at[0] == 0f && Math.Abs(at[3] - 1f) < 1e-5 && Math.Abs(at[stage + 1] - at[stage] - RouteProgress.CurrentShare) < 1e-5 && at[0] < at[1] && at[1] < at[2] && at[2] < at[3],
                $"on stage {stage + 1} the camps are in order, and that stage has the most room");
            float last = 0f;
            bool on = true;
            for (double s = -20; s < layout.Trail.Length + 20; s += 1)
            {
                float now = RouteProgress.PlaceOf(layout, stage, s);
                on &= now >= last && now - last < 0.01f && now <= 1f;
                last = now;
            }
            Check(on, "and from top to bottom nothing jumps or leaves the bar");
        }
        Check(RouteProgress.StageTo(0) == 0 && RouteProgress.StageTo(1) == 0 && RouteProgress.StageTo(3) == 2, "the start line shows the first stage");
        Check(RouteProgress.Name(0) == "Start line" && RouteProgress.Name(2) == "Camp 2" && RouteProgress.Name(3) == "Base", "the stops have names");
    }

    static void Steady()
    {
        var shown = new SteadyMetres();
        Check(shown.Tick(642) == 640, "distances are rounded to 10 m");
        var random = new SeededRandom(5);
        bool still = true;
        for (int i = 0; i < 500; i++) still &= shown.Tick(645 + random.Range(-2f, 2f)) == 640;
        Check(still, "and don't flicker on the border between two");
        Check(shown.Tick(630) == 630 && shown.Tick(3) == 10 && shown.Tick(double.NaN) == 10, "they move on when they should, and never say 0");
        Check(shown.Tick(3240) == 3200 && shown.Tick(3260) == 3200 && shown.Tick(3290) == 3300, "from a kilometre up it is to 100 m");
    }
}
