// Tests for wheel dust, skid marks and engine smoke (Assets/Scripts/Cars/WheelTracks.cs, the Unity-free half of DriveEffects).
using System;
using System.Linq;
using System.Numerics;
using Downhill.Cars;
using Downhill.Rules.Mountain;

static class TrackTests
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
        Wheels();
        Brakes();
        Lines();
        Ticks();
        Ring();
        Puffs();
        Smoke();
        FromInside();
        return failures;
    }

    static readonly Surface[] all = (Surface[])Enum.GetValues(typeof(Surface));

    static float Dust(WheelWork w, Surface s = Surface.Trail, bool icy = false) => WheelTracks.DustFrom(w, s, icy);
    static float Mark(WheelWork w, Surface s = Surface.Trail, bool icy = false) => WheelTracks.MarkFrom(w, s, icy);

    static void Wheels()
    {
        Console.WriteLine("Dust and skid marks: one wheel");
        var still = new WheelWork { braking = 1f, driving = 1f, driven = true, rear = true, handbrake = true };
        var rolling = new WheelWork { speed = 20f };
        var sliding = new WheelWork { speed = 15f, sideways = -6f };
        Check(all.All(s => Dust(still, s) == 0f && Mark(still, s) == 0f), "a car that stands still does nothing, whatever its pedals");
        Check(Dust(rolling) > 0f && Dust(new WheelWork { speed = 28f }) > Dust(rolling) && Dust(new WheelWork { speed = 3f }) == 0f, "rolling raises more dust the faster it goes, and none at a walk");
        Check(all.All(s => Mark(rolling, s) == 0f && Mark(new WheelWork { speed = 20f, sideways = 1.3f }, s) == 0f), "rolling and cornering hard leave no marks");
        Check(Dust(sliding) > Dust(new WheelWork { speed = 15f }) && Mark(sliding) > 0.3f && Mark(sliding) == Mark(new WheelWork { speed = 15f, sideways = 6f }), "sliding raises more and leaves a mark, either way");
        Check(Dust(rolling) > Dust(rolling, Surface.Scree) && Dust(rolling, Surface.Scree) > Dust(rolling, Surface.Grass) && Dust(rolling, Surface.Grass) > 0f, "the trail is dustiest, then scree, then grass");
        Check(Dust(rolling, icy: true) < Dust(rolling) && Dust(sliding, icy: true) > 0.2f && all.All(s => WheelTracks.Dust(s, true).b > 0.9f), "an icy mountain gives white spray, mostly in a slide");
        Check(Mark(sliding, Surface.Scree) == 0f && Mark(sliding, Surface.Cliff) == 0f && Mark(sliding, Surface.Scree, true) == 0f, "loose stones and bare rock take no marks");
        Check(Mark(sliding, icy: true) < Mark(sliding) && WheelTracks.Mark(Surface.Trail, true).r > 0.8f && WheelTracks.Mark(Surface.Trail, false).r < 0.3f, "ice is scratched faintly and pale, and the trail darkly");
        var broken = new WheelWork { speed = float.NaN, sideways = float.NaN, braking = float.NaN, driving = float.NaN, driven = true };
        Check(all.All(s => Dust(broken, s) == 0f && Mark(broken, s) == 0f), "numbers that aren't numbers do nothing");
    }

    static void Brakes()
    {
        Console.WriteLine("Dust and skid marks: brakes and engine");
        // The stock car.
        (float brake, float drive) Effort(float change, float downhill, bool lamps)
        {
            WheelTracks.Effort(change, downhill, 1200f, 14000f, 9000f, lamps, out float brake, out float drive);
            return (brake, drive);
        }
        Check(Effort(2f, 2f, false) == (0f, 0f), "rolling freely downhill is neither braking nor driving");
        Check(Effort(0f, 2f, true).brake > 0.1f, "keeping its speed downhill takes brakes");
        Check(Effort(-9f, 0f, false).brake == 0f, "slowing down without brake lamps, as in a crash, isn't braking");
        float Braked(float change, bool rear, bool handbrake = false) =>
            Mark(new WheelWork { speed = 15f, braking = Effort(change, 0f, true).brake, rear = rear, handbrake = handbrake });
        Check(Braked(-5.8f, true, true) > 0.3f && Braked(-5.8f, false, true) == 0f, "the handbrake locks the rear wheels and not the front");
        Check(Braked(-11.6f, true) > 0.3f && Braked(-11.6f, false) > 0.3f, "all of the brakes lock all four");
        Check(Braked(-5f, true) == 0f && Braked(-5f, false) == 0f, "gentle braking locks none");
        float full = Effort(7f, 0f, false).drive;
        Check(Dust(new WheelWork { speed = 5f, driving = full, driven = true }) > 0.2f && Dust(new WheelWork { speed = 5f, driving = full }) == 0f, "setting off hard throws dirt from the driven wheels");
    }

    static void Lines()
    {
        Console.WriteLine("Skid marks: lines");
        const float dt = 1f / 60f;
        var line = new TrackLine();
        Vector3 at = default, last = default;
        int begun = 0, drawn = 0;
        float longest = 0f;
        // Slides along x.
        void Slide(int frames, float strength, float speed = 12f, float step = dt)
        {
            for (int i = 0; i < frames; i++)
            {
                at.X += speed * step;
                var did = line.Step(step, 0.02f, at, strength);
                if (did == TrackStep.None) continue;
                if (did == TrackStep.Begin) begun++;
                else { drawn++; longest = Math.Max(longest, Vector3.Distance(last, at)); }
                last = at;
            }
        }
        Slide(60, 0.5f);
        Check(begun == 1 && drawn >= 18 && drawn <= 30 && longest < 0.65f, $"a second's slide is one line of short pieces ({drawn})");
        Slide(30, 0f);
        Slide(30, 0.5f);
        Check(begun == 2 && longest < 0.65f, "in the air it stops, and what comes after isn't joined to it");
        at += new Vector3(0f, 0f, 40f);
        Slide(30, 0.5f);
        Check(begun == 3 && longest < 0.65f, "nor across a teleport while sliding");
        line.End();
        Slide(5, 0.05f);
        Check(!line.On && begun == 3, "too weak a slide begins no mark");
        Slide(5, 0.2f);
        Slide(5, 0.05f);
        Check(line.On && begun == 4, "but goes on with one");
        Slide(5, float.NaN);
        Check(!line.On, "and one that isn't a number ends it");
        begun = 0;
        Slide(40, 0.5f, 30f, 0.05f);
        Check(begun == 1, "fast at 20 frames a second it stays one line");
        begun = drawn = 0;
        Slide(600, 0.5f, 0f);
        Check(begun == 0 && drawn == 0, "sliding on the spot adds nothing");
    }

    /// <summary>On the machine simulating a car, the ground under its wheels is only looked for 50 times a second.</summary>
    static void Ticks()
    {
        Console.WriteLine("Skid marks: physics steps and frames");
        const float tick = 0.02f;
        // One second in which the point moves in physics steps. Gives how often a mark began, and the metres drawn.
        (int begun, float length) Slide(float fps, float speed, float jumpAt = -1f, float jump = 0f)
        {
            var line = new TrackLine();
            Vector3 at = default, last = default;
            int begun = 0, steps = 0;
            float length = 0f;
            for (int f = 1; f <= fps; f++)
            {
                for (; (steps + 1) * tick <= f / fps + 1e-5f; steps++) at.X += speed * tick;
                if (jumpAt >= 0f && f / fps >= jumpAt) { at.Z += jump; jumpAt = -1f; }
                var did = line.Step(1f / fps, tick, at, 0.5f);
                if (did == TrackStep.Begin) begun++;
                if (did == TrackStep.Draw) length += Vector3.Distance(last, at);
                if (did != TrackStep.None) last = at;
            }
            return (begun, length);
        }
        // 35 and 45 frames a second have one step in some frames and two in others.
        foreach (float fps in new[] { 20f, 35f, 45f, 60f, 144f, 240f, 500f })
        {
            var speeds = new[] { 5f, 20f, 35f, 48f };
            Check(speeds.All(v => Slide(fps, v) is var s && s.begun == 1 && s.length > v * 0.85f), $"one whole line at {fps} frames a second, up to 48 m/s");
        }
        Check(new[] { 60f, 144f, 240f, 500f }.All(fps => new[] { 0f, 20f, 48f }.All(v => Slide(fps, v, 0.5f, 10f) is var s && s.begun == 2 && s.length < v + 1f)), "a teleport of 10 m still breaks it, at any of them");
    }

    static void Ring()
    {
        Console.WriteLine("Skid marks: fading and the limit");
        var ring = new TrackRing(100);
        int one = ring.Add(0f, 0.8f);
        Check(Math.Abs(ring.Solid(one, 1f) - 0.8f) < 0.001f && ring.Solid(one, TrackRing.Stays - 1f) == ring.Solid(one, 1f), "a mark stays as it was made for a while");
        float half = ring.Solid(one, TrackRing.Stays + TrackRing.Fades / 2f);
        Check(half > 0.3f && half < 0.5f, "then it fades");
        Check(ring.Solid(one, TrackRing.Stays + TrackRing.Fades + 0.1f) == 0f && !ring.Used(one), "and is gone");

        ring = new TrackRing(100);
        for (int i = 0; i < 1000; i++) ring.Add(0f, 1f);
        int used = Enumerable.Range(0, ring.Count).Count(ring.Used);
        var solid = Enumerable.Range(0, ring.Count).Select(i => ring.Solid(i, 0f)).OrderBy(v => v).ToArray();
        Check(used == 100 && ring.Count == 100, "there are never more than the limit");
        Check(solid[0] < 0.1f && solid[5] < solid[10] && solid[20] == 1f, "those about to be replaced have faded, one after the other");
        int newest = ring.Add(0f, 1f);
        Check(ring.Solid(newest, 0f) == 1f, "the newest is whole");
        ring.Remove(newest);
        Check(ring.Solid(newest, 0f) == 0f, "one can be taken away");
    }

    static void Puffs()
    {
        Console.WriteLine("Dust and smoke: how many puffs");
        foreach (int fps in new[] { 20, 60, 240 })
        {
            float owed = 0f;
            int made = 0;
            for (int i = 0; i < fps * 10; i++) made += PuffRate.Take(ref owed, 13f, 1f / fps);
            Check(made >= 129 && made <= 131, $"13 a second at {fps} frames a second ({made} in 10 s)");
        }
        float left = 0f;
        Check(PuffRate.Take(ref left, 1000f, 2f) == PuffRate.Most && left <= 1f, "a hitch doesn't end in a cloud");
        Check(PuffRate.Take(ref left, 0f, 0.1f) == 0 && left == 0f && PuffRate.Take(ref left, float.NaN, 0.1f) == 0, "none at no rate");
    }

    static void Smoke()
    {
        Console.WriteLine("Engine smoke");
        const float never = float.PositiveInfinity;
        bool Agrees(float wear) => EngineSmoke.Of(wear, true, never).rate > 0f == DashRules.Engine(wear, false) > DashLight.Off;
        Check(Enumerable.Range(0, 101).Where(i => Math.Abs(i / 100f - EngineSmoke.From) > 0.005f).All(i => Agrees(i / 100f)), "it smokes just when the dashboard's engine light is on");
        var knocked = new CarDamageState { axleBend = 0.2f, loosePanels = CarPanels.FrontBumper };
        var battered = new CarDamageState { axleBend = 0.8f, steeringJam = 0.7f, windshield = 0.8f, brakeFade = 0.5f, loosePanels = CarPanels.Bonnet };
        Check(EngineSmoke.Of(0f, true, never).rate == 0f && EngineSmoke.Of(CarNoise.EngineWear(knocked), true, never).rate == 0f, "a whole car and a small knock give none");
        SmokeLook some = EngineSmoke.Of(EngineSmoke.From + 0.08f, true, never), much = EngineSmoke.Of(CarNoise.EngineWear(battered), true, never);
        SmokeLook bad = EngineSmoke.Of(EngineSound.BackfiresFrom, true, never), worst = EngineSmoke.Of(1f, true, never);
        Check(some.rate > 0f && bad.rate > some.rate && worst.rate > bad.rate && much.rate > some.rate, "it grows with the wear");
        Check(some.shade > 0.6f && bad.shade < some.shade && worst.shade < 0.3f && worst.solid > some.solid && worst.size > some.size, "from thin and white to thick and dark");
        Check(EngineSmoke.Of(1f, false, never).rate < worst.rate && EngineSmoke.Of(1f, false, never).rate > 0f, "less with the engine off");
        battered.Repair();
        Check(EngineSmoke.Of(CarNoise.EngineWear(battered), true, never).rate == 0f, "a repair ends it");
        Check(EngineSmoke.Of(0.1f, false, 1f).rate > some.rate && EngineSmoke.Of(0.1f, false, EngineSmoke.AfterWreck).rate == 0f, "a car just totalled smokes heavily for a while");
        Check(EngineSmoke.Of(float.NaN, true, never).rate == 0f, "wear that isn't a number gives none");
    }

    static void FromInside()
    {
        Console.WriteLine("Engine smoke: from the driver's eyes, and where it comes out");
        // How much of the view is lost behind every puff there is at once. They are half as solid on average, as they come and go.
        float Hidden(SmokeLook s) => 1f - (float)Math.Pow(1f - 0.5f * s.solid, s.rate * s.seconds);
        SmokeLook worst = EngineSmoke.Of(1f, true, float.PositiveInfinity), inside = EngineSmoke.FromInside(worst);
        SmokeLook little = EngineSmoke.FromInside(EngineSmoke.Of(EngineSmoke.From + 0.08f, true, float.PositiveInfinity));
        Check(Hidden(inside) < 0.4f && Hidden(worst) > 0.9f, $"the worst engine hides {Hidden(inside):P0} at most, not {Hidden(worst):P0}");
        Check(little.rate >= 1f && little.solid > 0.03f && inside.solid > little.solid && inside.rate > little.rate, "but there is always something to notice, and more for a worse engine");
        Check(inside.follows == 1f && worst.follows < 0.5f, "it keeps up with the car, where from outside it trails behind");
        Check(inside.shade == worst.shade && EngineSmoke.FromInside(default).rate == 0f, "it is as dark, and none stays none");

        var bodies = new[] { BodyShape.Own }.Concat(((Downhill.Rules.Garage.LoanerBody[])Enum.GetValues(typeof(Downhill.Rules.Garage.LoanerBody))).Select(b => BodyShape.Of(b)));
        foreach (var body in bodies)
        {
            EngineSmoke.Outlet(body, out float y, out float z, out float depth);
            bool clear = body.boxes.Skip(1).All(b => z > b.Front + 0.05f);
            Check(clear && z >= body.frontAxle && z + depth <= body.boxes[0].Front + 0.05f && y < body.boxes[0].Top && y > body.boxes[0].y, $"on the {body.model} it comes out ahead of the cabin, at the top of the nose ({z:F2} to {z + depth:F2} m)");
        }
    }
}
