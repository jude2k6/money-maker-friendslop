// Tests for the shopping trolley's wobble, balance and rolling away (OnFoot/TrolleyMath.cs), by riding the real sums down real trails.
using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.OnFoot;
using Downhill.Rules.Mountain;
using Downhill.World;

static class TrolleyTests
{
    const float G = RideSim.G, Step = RideSim.Step;
    static readonly SledSpec Spec = SledSpec.Of(RideKind.ShoppingCart);
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        failures = 0;
        Console.WriteLine("Shopping trolley");
        Shimmy();
        Tipping();
        Keys();
        Empty();
        Trails();
        return failures;
    }

    static RideSim Go(float speed, float seconds, float grade = 0f, float side = 0f, float brake = 0f, float dt = Step, float load = 0f, RideSim from = null)
    {
        var t = from ?? new RideSim(RideKind.ShoppingCart) { VZ = speed, Dt = dt, Load = load };
        for (float s = 0f; s < seconds && !t.Over; s += dt) t.Tick(0, -grade, side, -brake);
        return t;
    }

    static void Shimmy()
    {
        Check(Go(TrolleyMath.ShimmyFrom - 1f, 5f).MaxShake == 0f, "its castors are quiet at a gentle speed");
        var tops = new[] { 0.13f, 0.24f, 0.336f }.Select(grade => Go(0.1f, 150f, grade)).ToArray();
        Check(tops[0].State.shake > 0f && tops[1].State.shake > tops[0].State.shake && tops[2].State.shake > tops[1].State.shake, "shimmy at speed, and more the faster it goes");
        Check(tops.All(t => t.Sane && !t.Over) && tops[2].Speed > 18f && tops[2].Speed < 24f, $"and going straight it stays up: {string.Join(", ", tops.Select(t => $"{t.Speed:F1}"))} m/s at the most");
        float Shaken(float side, float brake)
        {
            var t = new RideSim(RideKind.ShoppingCart) { VZ = 16 };
            for (int i = 0; i < 100; i++)
            {
                float along = 16f, across = 0f;
                TrolleyMath.Ride(Spec, ref t.State, ref along, ref across, 0f, 0f, G, new RideWeight { side = side, along = -brake }, 0.24f, 0.7f, Step);
            }
            return t.State.shake;
        }
        float wild = Shaken(0f, 0f);
        Check(Shaken(0.3f, 0f) < wild * 0.6f && Shaken(0f, 1f) < wild * 0.2f && Shaken(1f, 0f) > wild * 0.99f, "a little weight to one side calms it, feet down more so, and all of it to one side not at all");
        var once = Go(14f, 6f, 0.24f);
        var again = Go(14f, 6f, 0.24f);
        var finer = Go(14f, 6f, 0.24f, dt: Step / 2f);
        Check(once.X == again.X && once.State.shake == again.State.shake && Math.Abs(once.State.shake - finer.State.shake) < 0.01f, "it is the same every time, and much the same with smaller steps");
        TrolleyMath.Fly(ref once.State, Step);
        Check(once.State.shake < again.State.shake && once.State.lean == 0f, "in the air it dies down");
    }

    static void Tipping()
    {
        Check(new[] { 5f, 10f, 15f, 20f }.All(v => Go(v, 6f, side: 1f).Over), "all their weight into a turn at speed tips it over in the end");
        Check(!Go(2f, 6f, side: 1f).Over && !Go(10f, 6f, side: 0.4f).Over && !Go(5f, 6f, side: 0.3f).Over, "but not at a walk, nor in a gentle one");
        var early = Go(10f, 6f, side: 1f, load: 40f);
        var late = Go(10f, 6f, side: 1f);
        Check(early.Over && Math.Abs(early.Yaw) < Math.Abs(late.Yaw), "sooner with something heavy in their arms");

        // In a turn they didn't ask for, such as over a bank: the wheels are pushed sideways this hard whatever the rider does.
        float Lasts(float share, float side)
        {
            var state = new TrolleyState();
            float t = 0f;
            for (; t < 6f && Math.Abs(state.lean) < TrolleyMath.Lost; t += Step)
            {
                float along = 10f, across = 0f;
                TrolleyMath.Ride(Spec, ref state, ref along, ref across, 0f, -share * G, G, new RideWeight { side = side }, TrolleyMath.HalfTrack(RideSim.Width), 0.7f, Step);
            }
            return t;
        }
        Check(Lasts(0.38f, 1f) >= 6f && Lasts(0.38f, 0f) < 4f && Lasts(0.38f, -1f) < Lasts(0.38f, 0f), $"weight on the inside holds it down, and on the outside pulls it over: {Lasts(0.38f, -1f):F1} s, or {Lasts(0.38f, 0f):F1} with it in the middle");
        Check(Lasts(0.3f, 0f) >= 6f && Lasts(0.3f, -1f) < 6f, "even in a turn that is safe otherwise");

        // Hard over, warned by the lean, and then half a second late with one way or the other out of it.
        const float reaction = 0.45f;
        RideSim Warned(float v, float grade, float forward, out float after)
        {
            var t = new RideSim(RideKind.ShoppingCart) { VZ = v };
            for (after = 0f; Math.Abs(t.State.lean) < TrolleyMath.Gives && after < 6f; after += Step) t.Tick(0, -grade, 1f, forward);
            for (float s = 0f; s < reaction; s += Step) t.Tick(0, -grade, 1f, forward);
            return t;
        }
        // Until it is upright, and then hands off.
        RideSim Out(RideSim t, float grade, float right, float forward)
        {
            bool up = false;
            for (float s = 0f; s < 6f && !t.Over; s += Step)
            {
                up |= Math.Abs(t.State.lean) < 0.05f;
                t.Tick(0, -grade, up ? 0f : right, up ? 0f : forward);
            }
            return t;
        }
        var ways = (from v in new[] { 5f, 8f, 10f, 15f, 20f } from grade in new[] { 0f, 0.13f, 0.24f } from forward in new[] { 0f, 1f } select (v, grade, forward)).ToList();
        bool Saved(float right, float forward) => ways.All(w => !Out(Warned(w.v, w.grade, w.forward, out _), w.grade, right, forward).Over);
        var hard = Warned(10f, 0f, 0f, out float warned);
        Check(!hard.Over && hard.State.lean < -TrolleyMath.Gives, $"held hard over at 10 m/s it starts to go after {warned:F1} s, and leans {-hard.State.lean * 57.3f:F0} degrees by the time they do something");
        Check(Saved(-1f, 0f), "leaning the other way until it is upright saves it, at any speed and on any trail");
        Check(Saved(0f, -1f) && Saved(-1f, -1f), "and so do feet down, or both");
        Check(Go(0f, 6f, side: 1f, from: Warned(10f, 0f, 0f, out _)).Over, "while carrying on does not");
        Check(Out(Go(10f, 1f, side: 1f, from: Warned(10f, 0f, 0f, out _)), 0f, -1f, 0f).Over, "nor leaning the other way a second later");
        Check(new[] { Out(Warned(10f, 0f, 0f, out _), 0f, -1f, 0f), Out(Warned(10f, 0f, 0f, out _), 0f, 0f, -1f) }.All(t => { Go(0f, 15f, brake: 1f, from: t); return Math.Abs(t.State.lean) < 1e-3f && Math.Abs(t.State.leanRate) < 1e-3f; }), "and then it stops rocking");
        Check(new[] { 0.01f, 0.02f, 0.04f }.All(dt => Go(12f, 6f, side: 1f, dt: dt).Sane), "whatever the step");

        bool Across(float slope)
        {
            var t = new RideSim(RideKind.ShoppingCart);
            for (int i = 0; i < 1000 && !t.Over; i++) t.Tick(slope, 0, 0f, 0f);
            return t.Over;
        }
        // It used to stay there and go over on a bank. Now it comes round to face downhill first.
        Check(!Across(0.2f) && !Across(0.45f) && Lasts(0.45f, 0f) < 6f, "sat in across a slope it turns downhill before it can tip, even on a bank that would tip it");
    }

    /// <summary>With keys, which are all or nothing: pressed for a while, and then all let go.</summary>
    static bool Press(float speed, float grade, float right, float forward, float seconds)
    {
        var t = new RideSim(RideKind.ShoppingCart) { VZ = speed };
        for (float s = 0f; s < 8f && !t.Over; s += Step) t.Tick(0, -grade, s < seconds ? right : 0f, s < seconds ? forward : 0f);
        return !t.Over;
    }

    static void Keys()
    {
        bool All(Func<float, float, bool> ok) => new[] { 5f, 8f, 10f, 15f, 20f }.All(v => new[] { 0f, 0.13f, 0.24f }.All(g => ok(v, g)));
        Check(All((v, g) => new[] { -1f, 0f, 1f }.All(f => Press(v, g, 1f, f, 0.7f) && Press(v, g, -1f, f, 0.7f))), "0.7 seconds on a key, alone or with forwards or back, and then letting go, is safe at any speed");
        Check(All((v, g) => !Press(v, g, 1f, 0f, 8f) && !Press(v, g, -1f, 0f, 8f)), "holding it is not");
        Check(All((v, g) => g == 0f || !Press(v, g, 1f, 1f, 8f)), "nor is holding forwards as well, on a slope");
        Check(All((v, g) => Press(v, g, 1f, -1f, 8f)), "unless their feet are down too");
    }

    static void Empty()
    {
        // Until it is left to the physics engine, as Sled has it. Seconds, or as long as it was watched.
        float Leave(float grade, float yaw, out RideSim t, float speed = 0f)
        {
            t = new RideSim(RideKind.ShoppingCart) { Yaw = yaw, VZ = speed };
            float standing = 0f, top = 0f;
            for (float s = 0f; s < 100f; s += Step)
            {
                double was = t.Yaw;
                t.Roll(0, -grade, s);
                top = Math.Max(top, t.MaxShake = Math.Max(t.MaxShake, t.Speed));
                standing = t.Speed < TrolleyMath.Standing && Math.Abs(t.Yaw - was) < 0.1f * Step ? standing + Step : 0f;
                if (standing >= TrolleyMath.RestsAfter) return s;
            }
            return 100f;
        }
        var ways = new[] { 0f, 0.5f, 1.57f, 3.1f, 3.14159f, -2f };
        Check(ways.All(w => Leave(0.01f, w, out var t) < 2f && t.Z < 0.01 && Leave(0.05f, w, out t) < 2f && Math.Abs(t.Z) < 0.01), "left empty on nearly flat ground it stays put, and is left to sleep");
        Check(ways.All(w => { Leave(0.13f, w, out var t); return t.Z > 10; }), "on a slope it rolls off, whichever way it was left");
        bool ends = true, slower = true;
        float furthest = 0f;
        foreach (float grade in new[] { 0.075f, 0.13f, 0.24f, 0.336f })
        foreach (float way in ways)
        {
            ends &= Leave(grade, way, out var t) < 25f && t.Sane;
            slower &= t.MaxShake < Math.Max(4f, Go(0.1f, 150f, grade).Speed);
            furthest = Math.Max(furthest, (float)t.Z);
        }
        Check(ends && slower, $"never as fast as with a rider, and it always comes to rest: {furthest:F0} m on at the most");
        Check(Leave(0f, 0f, out _, 12f) < 15f, "let go at speed on the flat, too");
        Check(TrolleyMath.KnocksOver(7f, 7f) && !TrolleyMath.KnocksOver(2f, 2f), "rolling fast it knocks someone over, and slowly it doesn't");
        Check(!TrolleyMath.KnocksOver(0f, 7f) && !TrolleyMath.KnocksOver(7f, 1f) && !TrolleyMath.KnocksOver(-7f, 7f), "nor when they run into it, or away from it");
        float Reaches(float grade, float metres) { var t = new RideSim(RideKind.ShoppingCart); for (float s = 0f; s < 20f && t.Z < metres; s += Step) t.Roll(0, -grade, s); return t.Speed; }
        Check(Reaches(0.2f, 1f) < TrolleyMath.BowlsOver && Reaches(0.2f, 15f) > TrolleyMath.BowlsOver, $"on a trail it does {Reaches(0.2f, 1f):F1} m/s after a metre and {Reaches(0.2f, 15f):F1} after 15, so only the first is harmless");
        // The longest anyone stays down is what WalkMath says.
        Check(WalkMath.ShouldGetUp(TrolleyMath.SparesHit - 0.5f, 9f), "whoever it knocked over is up again before it can do it a second time");
    }

    /// <summary>Rides a stage, aiming for the middle of the trail a little way ahead. Returns how often it went over.</summary>
    /// <param name="careful">Keeps to a moderate speed and brakes for bends. Otherwise their feet stay up, and they steer hard.</param>
    static int Down(MountainLayout m, Stage stage, bool careful, out float top)
    {
        var t = new RideSim(RideKind.ShoppingCart);
        int over = 0;
        int key = 0;
        bool braking = false;
        top = 0f;
        double Heading(double station) { m.Trail.DirectionAt(Math.Min(m.Trail.Length, station), out double dx, out double dz); return Math.Atan2(dx, dz); }
        void Put(double station) { var p = m.Trail.PointAt(station); t = new RideSim(RideKind.ShoppingCart) { X = p.X, Z = p.Z, Yaw = Heading(station) }; }
        double at = stage.StartStation + 20;
        Put(at);
        for (int i = 0; i < 60000 && at < stage.EndStation - 30; i++)
        {
            double was = at;
            if (!m.Trail.Nearest(new MapPoint(t.X, t.Z), out double off, out at, out _) || off > m.Config.trailHalfWidth || !t.Sane)
            {
                if (careful || !t.Sane) return 999;
                Put(at = was + 3); // too fast for the bend, and off the trail
                continue;
            }
            float v = t.Speed;
            top = Math.Max(top, v);
            var aim = m.Trail.PointAt(Math.Min(m.Trail.Length, at + 4 + v * 0.9));
            double angle = (Math.Atan2(aim.X - t.X, aim.Z - t.Z) - t.Yaw) * 180 / Math.PI;
            angle -= 360 * Math.Floor((angle + 180) / 360);
            if (careful)
            {
                double bend = 1e-4;
                for (double d = 0; d < v * v / 6 + 6; d += 2) bend = Math.Max(bend, Math.Abs(Heading(at + d + 4) - Heading(at + d)) / 4);
                double keep = Math.Min(10, Math.Sqrt(1.6 / bend));
                braking = v > keep || braking && v > keep * 0.85;
            }
            // The careful one has a stick. The other holds a key down until it points where they want, as people do.
            if (careful) t.Tick(m, (float)Math.Max(-1, Math.Min(1, angle / 45)), braking ? -1f : 1f);
            else
            {
                key = Math.Abs(angle) > 15 ? Math.Sign(angle) : angle * key > 0 ? key : 0;
                t.Tick(m, key, key == 0 ? 1f : 0f);
            }
            if (!t.Over) continue;
            over++;
            Put(at);
        }
        return at < stage.EndStation - 30 ? 999 : over;
    }

    static void Trails()
    {
        // The gentlest, a middling and the steepest mountain.
        var mountains = new[] { (12345UL, 1), (7UL, 4), (7UL, 8) }.Select(id => MountainGenerator.Build(id.Item1, id.Item2)).ToList();
        var said = new List<string>();
        bool safe = true, tense = true;
        double bank = 0;
        foreach (var m in mountains)
        {
            int careful = m.Stages.Sum(s => Down(m, s, true, out _)), reckless = m.Stages.Sum(s => Down(m, s, false, out _));
            safe &= careful == 0;
            tense &= reckless >= 6 && reckless < 100;
            said.Add($"{reckless}");
            foreach (var s in m.Stages)
            foreach (var spot in SledSpots.For(m, s))
            {
                double gx = m.HeightAt(spot.at.X + 0.5, spot.at.Z) - m.HeightAt(spot.at.X - 0.5, spot.at.Z), gz = m.HeightAt(spot.at.X, spot.at.Z + 0.5) - m.HeightAt(spot.at.X, spot.at.Z - 0.5);
                bank = Math.Max(bank, Math.Sqrt(gx * gx + gz * gz));
            }
        }
        Check(safe, "a careful rider gets down every stage of three mountains without going over");
        Check(tense, $"one who never brakes goes over {string.Join(", ", said)} times, besides running off the trail");
        Check(bank < 0.6, $"where they are put out it is no steeper than {bank:F2}, which friction holds");
    }
}
