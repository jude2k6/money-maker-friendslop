// Tests for steering by shifting weight (OnFoot/WeightMath.cs), by riding every ride with keys and with a stick. TrolleyTests has the trolley's balance.
using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Cars;
using Downhill.OnFoot;
using Downhill.Rules.Mountain;

static class RideTests
{
    static readonly RideKind[] Kinds = (RideKind[])Enum.GetValues(typeof(RideKind));
    const float Step = RideSim.Step, Deg = 180f / (float)Math.PI;
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        failures = 0;
        Console.WriteLine("Steering by weight");
        Shifting();
        Bytes();
        Feel();
        ByItself();
        Tray();
        Caught();
        Ice();
        Towed();
        Trails();
        return failures;
    }

    static RideSim Go(RideSim r, float seconds, float grade, float right, float forward)
    {
        for (float t = 0f; t < seconds && !r.Over; t += r.Dt) r.Tick(0, -grade, right, forward);
        return r;
    }

    static double Wrap(double a) => a - 2 * Math.PI * Math.Floor((a + Math.PI) / (2 * Math.PI));

    static void Shifting()
    {
        bool gradual = true, back = true, part = true, nonsense = true, steps = true;
        foreach (var kind in Kinds)
        {
            var spec = SledSpec.Of(kind);
            var w = new RideWeight();
            float was = 0f, outFor = 0f, backFor = 0f;
            for (; w.side < 1f && outFor < 5f; outFor += Step)
            {
                WeightMath.Shift(spec, ref w, 1f, 0f, 5f, Step);
                gradual &= w.side > was && w.side - was <= spec.shifts * Step * 1.01f;
                was = w.side;
            }
            gradual &= outFor > 0.2f && outFor < 0.7f;
            for (; w.side != 0f && backFor < 5f; backFor += Step) WeightMath.Shift(spec, ref w, 0f, 0f, 5f, Step);
            back &= backFor < outFor;
            for (int i = 0; i < 100; i++) WeightMath.Shift(spec, ref w, 0.3f, -0.4f, 5f, Step);
            part &= Math.Abs(w.side - 0.3f) < 1e-5f && Math.Abs(w.Brake - 0.4f) < 1e-5f && w.Tuck == 0f;
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1e30f })
            {
                for (int i = 0; i < 100; i++) WeightMath.Shift(spec, ref w, bad, bad, 5f, Step);
                nonsense &= Math.Abs(w.side) <= 1f && Math.Abs(w.along) <= 1f;
            }
            var fine = Go(new RideSim(kind) { VZ = 8, Dt = 0.01f }, 0.8f, 0.1f, 0.6f, 0f);
            var coarse = Go(new RideSim(kind) { VZ = 8, Dt = 0.02f }, 0.8f, 0.1f, 0.6f, 0f);
            steps &= Math.Abs(fine.Yaw - coarse.Yaw) < 0.03;
        }
        Check(gradual, "weight takes a moment to get to one side");
        Check(back, "and less to come back once the key is let go");
        Check(part, "a stick pushed part of the way shifts part of it");
        Check(nonsense, "nonsense from the network never puts it further out than it goes");
        Check(steps, "it is much the same with smaller steps");
    }

    static void Bytes()
    {
        bool near = true, stays = true, safe = true;
        for (float side = -1f; side <= 1f; side += 0.05f)
        for (float along = -1f; along <= 1f; along += 0.05f)
        {
            var back = WeightMath.Unpack(WeightMath.Pack(new RideWeight { side = side, along = along }));
            near &= Math.Abs(back.side - side) < 0.0715f && Math.Abs(back.along - along) < 0.0715f;
            stays &= WeightMath.Pack(back) == WeightMath.Pack(new RideWeight { side = side, along = along });
        }
        for (int b = sbyte.MinValue; b <= sbyte.MaxValue; b++)
        {
            var w = WeightMath.Unpack((sbyte)b);
            safe &= Math.Abs(w.side) <= 1f && Math.Abs(w.along) <= 1f;
        }
        Check(near && stays && WeightMath.Pack(default) == 0, "both ways fit in one byte, near enough to show");
        Check(safe && WeightMath.Pack(new RideWeight { side = float.NaN, along = float.NaN }) == 0, "and any byte is safe");
    }

    /// <summary>Weight to one side from a straight line at a speed. How long until it turns at 63% of the most it will in the first second and a half, and the tightest curve.</summary>
    static (float answers, double radius) Turned(RideKind kind, float speed, float right)
    {
        // On about the slope that keeps it going.
        float grade = SledSpec.Of(kind).glide + 0.02f;
        var r = new RideSim(kind) { VZ = speed };
        var way = new List<double>();
        var turning = new List<float>();
        double tightest = 0;
        for (int i = 0; i < 150 && !r.Over; i++)
        {
            r.Tick(0, -grade, right, 0f);
            way.Add(r.Travel);
            turning.Add(r.Weight.turning);
            if (i >= 25) tightest = Math.Max(tightest, Wrap(way[i] - way[i - 25]) / 0.5 / Math.Max(1f, r.Speed));
        }
        float most = turning.Take(75).Max();
        return ((turning.FindIndex(t => t >= 0.63f * most) + 1) * Step, tightest > 1e-6 ? 1 / tightest : 9999);
    }

    static void Feel()
    {
        // With the most weight that neither tips a trolley nor spins a tray: a stick, or a key with forwards or back.
        var at10 = Kinds.ToDictionary(k => k, k => Turned(k, 10f, 0.7f));
        foreach (var kind in Kinds)
        {
            var curves = new[] { 5f, 10f, 15f }.Select(v => Turned(kind, v, 0.7f).radius).ToArray();
            Check(curves[0] < curves[1] && curves[1] < curves[2], $"a {SledSpec.Of(kind).name} answers in {at10[kind].answers:F2} s, and turns in {curves[0]:F0}, {curves[1]:F0} and {curves[2]:F0} m at 5, 10 and 15 m/s");
        }
        Check(Kinds.All(k => k == RideKind.Sled || at10[k].answers > at10[RideKind.Sled].answers && at10[k].radius > at10[RideKind.Sled].radius), "a sled is the most precise");
        Check(at10[RideKind.CarDoor].answers > at10[RideKind.ShoppingCart].answers * 1.3f, "a door is slow to answer");
        Check(at10[RideKind.TeaTray].radius > 2 * Kinds.Where(k => k != RideKind.TeaTray).Max(k => at10[k].radius), "and a tray goes where it was going");
        Check(Kinds.All(k => Go(new RideSim(k), 3f, 0f, 0f, 1f).Z > 2), "all of them can be paddled off on the flat");
        Check(Kinds.All(k => { var r = Go(new RideSim(k) { VZ = 10 }, 6f, 0.2f, 0f, -1f); return r.Speed < 0.5f && r.Z < 25; }), "and braked on a slope");
        Check(Kinds.All(k => Go(new RideSim(k), 3f, 0f, 1f, 0f).Yaw > 1), "and turned on the spot");
    }

    static void ByItself()
    {
        bool down = true, calm = true, flat = true;
        foreach (var kind in Kinds)
        foreach (float grade in new[] { 0.18f, 0.24f, 0.336f })
        foreach (double yaw in new[] { 0, 0.5, -1.2, 1.57, 2.6, Math.PI, -3 })
        foreach (float speed in new[] { 0f, 8f })
        {
            var r = new RideSim(kind) { Yaw = yaw, VX = speed * Math.Sin(yaw), VZ = speed * Math.Cos(yaw) };
            Go(r, 20f, grade, 0f, 0f);
            down &= r.Sane && !r.Over && Math.Abs(Wrap(r.Yaw)) < 0.25 && Math.Abs(r.Travel) < 0.25 && r.VZ > 3;
            // It comes round once, and doesn't swing past and back.
            int swings = 0;
            float last = 0f;
            var again = new RideSim(kind) { Yaw = yaw, VX = speed * Math.Sin(yaw), VZ = speed * Math.Cos(yaw) };
            for (int i = 0; i < 1000; i++)
            {
                again.Tick(0, -grade, 0f, 0f);
                float t = again.Weight.turning;
                if (Math.Abs(t) < 0.02f) continue;
                if (t * last < 0f) swings++;
                last = t;
            }
            calm &= swings <= 1;
        }
        foreach (var kind in Kinds) flat &= Math.Abs(Go(new RideSim(kind) { Yaw = 1, VX = 8, VZ = 2 }, 10f, 0f, 0f, 0f).Yaw - 1) < (kind == RideKind.ShoppingCart ? 0.1 : 1e-6);
        Check(down, "with no keys held each of them comes round and goes straight down, whichever way it was left");
        Check(calm, "without swinging from side to side");
        Check(flat, "and on the flat it keeps pointing the way it did");
    }

    static void Tray()
    {
        RideSim Held(float speed, float right, float forward, float seconds, float then)
        {
            var r = Go(new RideSim(RideKind.TeaTray) { VZ = speed }, seconds, 0.13f, right, forward);
            return Go(r, then, 0.13f, 0f, 0f);
        }
        Check(new[] { 12f, 16f }.All(v => Held(v, 1f, 0f, 3f, 0f).Yaw > 2 * Math.PI), "all their weight to one side at speed spins a tray");
        Check(new[] { 9f, 12f, 16f }.All(v => Held(v, 1f, 1f, 3f, 0f).Yaw < 2 && Held(v, 0.7f, 0f, 3f, 0f).Yaw < 2 && Held(v, 1f, 0f, 0.3f, 2f).Yaw < 1), "but not with some of it forwards, nor a tap");
        Check(Held(7f, 1f, 0f, 3f, 0f).Yaw < 4 && Kinds.Where(k => k != RideKind.TeaTray).All(k => Go(new RideSim(k) { VZ = 12 }, 3f, 0.13f, 1f, 0f).Yaw < 3), "nor slowly, nor anything else");
        var after = Held(12f, 1f, 0f, 3f, 12f);
        Check(Math.Abs(Wrap(after.Yaw)) < 0.2 && after.Sane, "and letting go brings it back");
    }

    /// <summary>A side key for a while, and then only the other one, by someone who sees where they point this late and lets go within 15 degrees of straight.</summary>
    /// <returns>Seconds from the first of the other key until it stays within 25 degrees of the way it goes. 10 for never.</returns>
    static float Settles(float speed, float grade, float seconds, float late)
    {
        var r = Go(new RideSim(RideKind.TeaTray) { VZ = speed }, seconds, grade, 1f, 0f);
        var keys = new Queue<float>(Enumerable.Repeat(1f, (int)Math.Round(late / Step)));
        float settled = 0f;
        for (int i = 0; i < 500; i++)
        {
            keys.Enqueue(Wrap(r.Yaw) * Deg > 15 ? -1f : 0f);
            r.Tick(0, -grade, keys.Dequeue(), 0f);
            if (Math.Abs(Wrap(r.Yaw)) * Deg > 25 || Math.Abs(Wrap(r.Travel - r.Yaw)) * Deg > 25) settled = (i + 1) * Step;
        }
        return settled;
    }

    static void Caught()
    {
        float longest = 0f;
        foreach (float speed in new[] { 8f, 10f, 14f })
        foreach (float grade in new[] { 0.13f, 0.21f })
        foreach (float seconds in new[] { 0.8f, 1.1f })
        foreach (float late in new[] { 0.2f, 0.25f, 0.3f }) longest = Math.Max(longest, Settles(speed, grade, seconds, late));
        Check(longest < 2.5f, $"a tray turned sideways is caught by the other key alone, in {longest:F1} s at the most"); // it used to weave on and on
        var over = Go(Go(new RideSim(RideKind.TeaTray) { VZ = 10 }, 0.8f, 0.21f, 1f, 0f), 4f, 0.21f, -1f, 0f);
        Check(over.Yaw < -Math.PI, "but holding on to that key spins it the other way");
        Check(Kinds.All(k => k == RideKind.TeaTray || Go(new RideSim(k) { VZ = 10 }, 1f, 0.21f, 0.6f, 0f).Weight.caught == 0f), "and nothing else needs catching");
    }

    static void Ice()
    {
        float ice = SurfaceGrip.On(Surface.Trail, 1f, icy: true), scree = SurfaceGrip.On(Surface.Scree, 1f);
        RideSim Turn(RideKind kind, float surface) => Go(new RideSim(kind) { VZ = 10, Surface = surface }, 1.2f, 0.1f, 0.7f, 0f);
        Check(Kinds.All(k => Turn(k, ice).X < 0.7 * Turn(k, 1f).X && Turn(k, scree).X < 0.85 * Turn(k, 1f).X), "every ride turns wider on loose rock, and wider still on ice");
        double Share(RideSim r) => (r.Yaw - r.Travel) / r.Yaw;
        Check(Kinds.All(k => Share(Turn(k, ice)) > Share(Turn(k, 1f)) + 0.05), "and slides out instead of following its nose");
        Check(Kinds.All(k => k == RideKind.TeaTray || Turn(RideKind.TeaTray, ice).X < Turn(k, ice).X), "a tray most of all");
        double Stops(RideKind kind, float surface) { var r = Go(new RideSim(kind) { VZ = 10, Surface = surface }, 20f, 0.2f, 0f, -1f); return r.Speed < 0.5f ? r.Z : 999; }
        Check(Kinds.All(k => Stops(k, ice) > 1.2 * Stops(k, 1f) && Stops(k, ice) < 100), $"feet take longer to stop it on ice, but do: a sled in {Stops(RideKind.Sled, ice):F0} m, not {Stops(RideKind.Sled, 1f):F0}");
        Check(new[] { 5f, 10f, 15f, 20f }.All(v => !Go(new RideSim(RideKind.ShoppingCart) { VZ = v, Surface = ice }, 6f, 0.13f, 1f, 0f).Over), "and a trolley slides out on it where it would tip over");
    }

    static void Towed()
    {
        // A car on the flat takes a bend, with a soft rope to someone who only sits there.
        bool follows = true, calm = true;
        double furthest = 0;
        foreach (var kind in Kinds)
        {
            var r = new RideSim(kind);
            double carX = 0, carZ = 4, heading = 0;
            int swings = 0;
            float last = 0f;
            for (float t = 0f; t < 24f; t += Step)
            {
                double speed = Math.Min(8, t * 2);
                if (t > 6f && t < 12f) heading += 0.25 * Step;
                carX += Math.Sin(heading) * speed * Step;
                carZ += Math.Cos(heading) * speed * Step;
                double dx = carX - r.X, dz = carZ - r.Z, far = Math.Sqrt(dx * dx + dz * dz), stretched = far - 5;
                double taut = Math.Max(0, Math.Min(1, (far / 5 - 0.7) / 0.3)); // as RopeGrab.Pull
                (r.RopeX, r.RopeZ) = ((float)(dx / far * taut), (float)(dz / far * taut));
                if (stretched > 0)
                {
                    double pull = (4000 * stretched + 400 * Math.Max(0, speed - (r.VX * dx + r.VZ * dz) / far)) / (75 + SledSpec.Of(kind).weight) * Step;
                    r.VX += dx / far * pull;
                    r.VZ += dz / far * pull;
                }
                r.Tick(0, 0, 0f, 0f);
                follows &= r.Sane && !r.Over && far < 8;
                furthest = Math.Max(furthest, far);
                float turning = r.Weight.turning;
                if (t < 16f || Math.Abs(turning) < 0.03f) continue;
                if (turning * last < 0f) swings++;
                last = turning;
            }
            follows &= Math.Abs(Wrap(r.Yaw - heading)) < (kind == RideKind.TeaTray ? 0.3 : 0.05); // a tray takes its time
            calm &= swings <= 2;
        }
        Check(follows, $"on a car's rope it follows the car round a bend by itself, {furthest:F1} m behind at the most");
        Check(calm, "and doesn't weave behind it");
    }

    /// <summary>
    /// Down a stage, aiming for the middle of the trail a little way ahead. They see it a fifth of a second late, and make up
    /// their mind about seven times a second.
    /// </summary>
    /// <returns>How often they left the trail or went over.</returns>
    static int Down(RideKind kind, MountainLayout m, Stage stage, bool keys, float fast, bool icy)
    {
        const int late = 10, minds = 7; // steps
        var r = new RideSim(kind) { Icy = icy };
        int bad = 0;
        var asked = new Queue<(float right, float forward)>();
        (float right, float forward) wanted = default, now = default;
        bool braking = false;
        double Heading(double station) { m.Trail.DirectionAt(Math.Min(m.Trail.Length, station), out double dx, out double dz); return Math.Atan2(dx, dz); }
        void Put(double station) { var p = m.Trail.PointAt(station); r = new RideSim(kind) { Icy = icy, X = p.X, Z = p.Z, Yaw = Heading(station) }; }
        double at = stage.StartStation + 20;
        Put(at);
        for (int i = 0; i < 90000 && at < stage.EndStation - 30; i++)
        {
            double was = at;
            if (!m.Trail.Nearest(new MapPoint(r.X, r.Z), out double off, out at, out _) || off > m.Config.trailHalfWidth || !r.Sane || r.Over)
            {
                bad++;
                Put(at = was + 3);
                continue;
            }
            if (i % minds == 0)
            {
                float v = r.Speed;
                var aim = m.Trail.PointAt(Math.Min(m.Trail.Length, at + 4 + v * 0.9));
                // Something that slides is steered by where it goes as much as by where it points.
                double heads = r.Yaw + (v > 2f ? (kind == RideKind.TeaTray ? 0.6 : 0.2) * Wrap(r.Travel - r.Yaw) : 0);
                double angle = Wrap(Math.Atan2(aim.X - r.X, aim.Z - r.Z) - heads - r.Weight.turning * 0.25);
                double bend = 1e-4;
                for (double d = 0; d < v * v / 6 + 6; d += 2) bend = Math.Max(bend, Math.Abs(Wrap(Heading(at + d + 4) - Heading(at + d))) / 4);
                double keep = Math.Min(fast, Math.Sqrt(fast * (icy ? 0.08 : 0.16) / bend));
                braking = v > keep || braking && v > keep * 0.85;
                float right = Math.Max(-1f, Math.Min(1f, (float)angle * (keys ? 5f : 2.5f)));
                wanted = (keys ? RideSim.Key(right) : right, braking ? -1f : v < keep * 0.5 ? 1f : 0f);
            }
            asked.Enqueue(wanted);
            if (asked.Count > late) now = asked.Dequeue();
            r.Tick(m, now.right, now.forward);
        }
        return at < stage.EndStation - 30 ? 999 : bad;
    }

    static void Trails()
    {
        var mountains = new[] { (12345UL, 1), (7UL, 4), (7UL, 8) }.Select(id => MountainGenerator.Build(id.Item1, id.Item2)).ToList();
        foreach (var kind in Kinds)
        {
            // Not as fast on a tray, which can't be held in a bend.
            foreach (bool icy in new[] { false, true })
            {
                float fast = kind == RideKind.TeaTray ? icy ? 5f : 8f : icy ? 7f : 10f;
                int keys = mountains.Sum(m => m.Stages.Sum(s => Down(kind, m, s, true, fast, icy))), stick = mountains.Sum(m => m.Stages.Sum(s => Down(kind, m, s, false, fast, icy)));
                Check(keys == 0 && stick == 0, $"a careful rider at up to {fast:F0} m/s gets a {SledSpec.Of(kind).name} down three {(icy ? "icy " : "")}mountains, off the trail {keys} times with keys and {stick} with a stick");
            }
        }
    }
}
