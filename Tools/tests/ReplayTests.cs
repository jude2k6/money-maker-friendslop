// Tests for the best-crash replay: recording, scoring, sending and playing back (Assets/Scripts/Replay).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Downhill.Replay;
using Downhill.Rules.Mountain;
using Downhill.World;

static class ReplayTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static readonly ReplayConfig Config = new ReplayConfig();
    static int Rate => Config.samplesPerSecond;

    static CarSample Car(object car, float x, float z) => new CarSample
    {
        car = car, player = 1, paint = 0xABCDEF0123456789, look = 77, color = 0x204060, driverColor = 0x112233, build = 0x14, speed = 20f, state = ReplayCar.Driven,
        pose = new ReplayPose { at = new Vector3(500f + x, 300f, 900f + z), turn = Quaternion.Identity },
    };

    /// <summary>Records this many frames. The car is at 20 m/s unless change says otherwise.</summary>
    static void Drive(CrashRecorder r, int from, int count, Action<int, List<CarSample>> cars, Action<int> after = null, Func<int, IEnumerable<PartSample>> parts = null)
    {
        for (int f = from; f < from + count; f++)
        {
            r.Begin();
            var here = new List<CarSample>();
            cars(f, here);
            foreach (var car in here) r.Add(car);
            if (parts != null) foreach (var part in parts(f)) r.Add(part);
            r.End();
            after?.Invoke(f);
        }
    }

    public static int Run()
    {
        Recording();
        Gaps();
        Scoring();
        Sending();
        Showing();
        Ground();
        return failures;
    }

    static void Recording()
    {
        Console.WriteLine("Recording crashes");
        object a = new object(), b = new object(), far = new object(), door = new object();
        var r = new CrashRecorder(Config);
        r.Move(9, 2);
        void Cars(int f, List<CarSample> here)
        {
            here.Add(Car(a, 0f, f * 20f / Rate));
            here.Add(Car(b, 10f, f * 20f / Rate));
            here.Add(Car(far, 400f, 0f));
        }
        IEnumerable<PartSample> Parts(int f)
        {
            if (f > 101) yield return new PartSample { part = door, car = a, kind = 1, pose = new ReplayPose { at = new Vector3(500f, 300f, 900f + 100 * 20f / Rate), turn = Quaternion.Identity } };
        }
        Drive(r, 0, 100, Cars);
        Check(r.Best == null && !r.Busy, "driving along isn't a crash");
        r.Hit(a, 3f);
        Check(!r.Busy, "nor is a bump");
        Drive(r, 100, 1, Cars);
        r.Hit(a, 8f);
        r.Hit(a, 12f);
        r.Hit(b, 5f);
        Drive(r, 101, (int)(Config.after * Rate) - 1, Cars, null, Parts);
        Check(r.Best == null && r.Busy, "it isn't kept until it is over");
        Drive(r, 200, 1, (f, here) => Cars(145, here), null, Parts);
        var clip = r.Best;
        Check(clip != null && !r.Busy && clip.seed == 9 && clip.mountain == 2, "then it is, with the mountain it was on");
        Check(clip.cars.Length == 2 && clip.Star.hit == 12f && clip.cars[1 - clip.hitCar].hit == 5f, "the cars nearby are in it with their hardest hits, and far ones aren't");
        Check(Math.Abs(clip.HitSecond - Config.before) < 0.1f && Math.Abs(clip.Seconds - Config.before - Config.after) < 0.1f, "with the seconds before and after");
        Check(clip.Star.TryPose(clip.hitFrame, out var at) && at.at.Length() < 0.01f, "measured from where it hit");
        Check(clip.parts.Length == 1 && clip.parts[0].first > clip.hitFrame && clip.parts[0].car == clip.hitCar, "and the door that came off, from when it did");

        var first = clip;
        r.Hit(a, 7f);
        Drive(r, 146, 60, Cars);
        Check(r.Best == first, "a smaller one later doesn't replace it");
        Drive(r, 206, 60, Cars);
        r.Hit(b, 15f);
        Drive(r, 266, 20, Cars);
        r.Hit(b, 24f);
        Drive(r, 286, 60, Cars);
        Check(r.Best != first && r.Best.Star.hit == 24f, "a bigger one does, and is about its hardest hit");

        Drive(r, 400, 10, Cars);
        r.Hit(a, 25f);
        r.Move(9, 3);
        Check(!r.Busy && r.Best != null, "a new mountain ends what was going on, but not the best so far");
        r.Hit(a, 25f);
        Check(!r.Busy, "and nothing can crash before it is recorded there");
        r.Clear();
        Check(r.Best == null, "a new run starts with none");

        // A long tumble: something harder every half second.
        Drive(r, 0, 50, Cars);
        for (int i = 0; i < 20; i++) { r.Hit(a, 7f + i); Drive(r, 50 + i * 7, 7, Cars); }
        Check(r.Best != null, "a crash that keeps getting worse still ends");
    }

    static void Gaps()
    {
        Console.WriteLine("Cars that jump, change or leave");
        object a = new object(), b = new object();
        CrashClip With(Action<int, List<CarSample>> cars)
        {
            var r = new CrashRecorder(Config);
            r.Move(1, 1);
            Drive(r, 0, 60, cars);
            r.Hit(a, 10f);
            Drive(r, 60, 60, cars);
            return r.Best;
        }
        var clip = With((f, here) => here.Add(Car(a, f < 80 ? 0f : 50f, 0f)));
        Check(clip.Star.Last == clip.hitFrame + 20 && !clip.Star.TryPose(clip.Star.Last + 1, out _), "one that is moved to camp is gone from then on");
        clip = With((f, here) => { var c = Car(a, 0f, 0f); if (f < 50) c.body = 1; here.Add(c); });
        Check(clip.Star.first == clip.hitFrame - 9, "one with another body before the crash comes in when it gets this one");
        clip = With((f, here) => { here.Add(Car(a, 0f, 0f)); if (f < 70) here.Insert(0, Car(b, 5f, 0f)); });
        Check(clip.cars.Length == 2 && clip.Star.poses.Length == clip.frames && clip.cars[1 - clip.hitCar].Last == clip.hitFrame + 10, "a player who leaves takes only their own car");
        Check(With((f, here) => { if (f > 65) here.Add(Car(a, 0f, 0f)); }) == null, "and a car that isn't there can't crash");
        clip = With((f, here) => { var c = Car(a, 0f, 0f); if (f > 62) c.build = 4; here.Add(c); });
        Check(clip.Star.BuildAt(0) == 0x14 && clip.Star.BuildAt(clip.frames - 1) == 4 && CrashFacts.Of(clip).mods == 1, "a mod that breaks off is there until then");

        // The truck comes up from 100 m further on, is swapped for another after the hit, and rocks roll past.
        var road = new CrashRecorder(Config);
        object door = new object(), near = new object(), late = new object();
        PartSample Loose(object part, byte kind, object of, float z) => new PartSample { part = part, car = of, kind = kind, index = 7, pose = new ReplayPose { at = new Vector3(500f, 300f, 900f + z), turn = Quaternion.Identity } };
        for (int f = 0; f < 120; f++)
        {
            road.Begin();
            road.Add(Car(a, 0f, 0f));
            if (f > 65) road.Add(Loose(door, 1, a, 0f));
            for (int i = 0; i < 9 && f <= 65; i++) road.Add(Loose(i, ReplayPart.Rock, null, 3f + i));
            if (f > 65) { road.Add(Loose(near, ReplayPart.Rock, null, 5f)); road.Add(Loose(late, ReplayPart.Rock, null, 100f - (f - 65) * 2f)); }
            if (f >= 40) road.AddTruck(f < 80 ? 700f - f : 200f, new Vector3(500f, 300f, 900f + 60f - f));
            road.End();
            if (f == 59) road.Hit(a, 10f);
        }
        clip = road.Best;
        Check(clip.truck != null && clip.truck.first == clip.hitFrame - 19 && clip.truck.stations.Length == 40 && clip.truck.TryStation(clip.hitFrame + 0.5f, out float station) && Math.Abs(station - 640.5f) < 0.01f
            && !clip.truck.TryStation(clip.truck.first - 1, out _) && !clip.truck.TryStation(clip.truck.first + 40, out _), "the truck is there while it was, and smooth between frames");
        Check(clip.parts.Length == Config.parts && clip.parts[0].kind == 1 && clip.parts.Skip(1).All(p => p.kind == ReplayPart.Rock && p.index == 7), "rocks are in it too, but never instead of a part that came off");
        Check(CrashFacts.Of(clip).Score(Config) == clip.score && clip.score == 10f, "and neither changes the score");
        road = new CrashRecorder(Config);
        for (int f = 0; f < 120; f++)
        {
            road.Begin();
            road.Add(Car(a, 0f, 0f));
            road.Add(Loose(late, ReplayPart.Rock, null, 100f - f));
            road.AddTruck(700f, new Vector3(500f, 300f, 1100f));
            road.End();
            if (f == 59) road.Hit(a, 10f);
        }
        Check(road.Best.truck == null && road.Best.parts.Length == 1 && road.Best.parts[0].first == 40 - (59 - road.Best.hitFrame), "a truck far away isn't, and a rock is from when it rolls near");

        var full = new CrashRecorder(Config);
        Drive(full, 0, 60, (f, here) => { for (int i = 0; i < 9; i++) here.Add(Car(i == 0 ? a : i, i, 0f)); });
        full.Hit(a, 10f);
        Drive(full, 60, 60, (f, here) => { for (int i = 0; i < 9; i++) here.Add(Car(i == 0 ? a : i, i, 0f)); });
        Check(full.Best != null && full.Best.cars.Length <= Config.cars, "no more cars than there is room for");
    }

    static CrashClip Clip(int frames = 80, int cars = 1, int parts = 0)
    {
        var random = new Random(3);
        ReplayPose Pose(int i) => new ReplayPose
        {
            at = new Vector3(i * 1.3f - 50f, (float)random.NextDouble(), 0.5f * i),
            turn = Quaternion.CreateFromYawPitchRoll((float)random.NextDouble() * 6f, (float)random.NextDouble() * 6f, 0.1f),
        };
        var clip = new CrashClip { seed = ulong.MaxValue - 5, mountain = 3, origin = new Vector3(512.25f, 288f, 1033f), samplesPerSecond = Rate, frames = frames, hitFrame = frames / 2, speed = 21f, score = 33f };
        clip.cars = Enumerable.Range(0, cars).Select(n => new ReplayCar
        {
            player = n - 1, paint = ulong.MaxValue, look = 5, color = 0xFFFFFF, driverColor = 1, build = 0xF0000001, buildAfter = 2, hit = n == 0 ? 11f : 0f,
            poses = Enumerable.Range(0, frames).Select(Pose).ToArray(), loose = new byte[frames], torn = new byte[frames], state = new byte[frames],
        }).ToArray();
        clip.parts = Enumerable.Range(0, parts).Select(n => new ReplayPart { kind = 1, index = 1, car = 0, first = 10, poses = Enumerable.Range(0, frames - 10).Select(Pose).ToArray() }).ToArray();
        return clip;
    }

    static void Scoring()
    {
        Console.WriteLine("Scoring crashes");
        var clip = Clip();
        for (int i = 0; i < clip.frames; i++) clip.Star.poses[i].turn = Quaternion.Identity;
        float plain = CrashFacts.Of(clip).Score(Config);
        Check(plain == 11f, "a plain knock scores its change in speed");
        var car = clip.Star;
        int last = clip.frames - 1;
        car.state[0] = 1; // had lost one before
        car.state[last] = 0b111;
        car.torn[last] = 1;
        for (int i = 20; i < 35; i++) car.state[i] |= ReplayCar.InAir;
        for (int i = 0; i < clip.frames; i++) car.poses[i].turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 4f * (float)Math.PI * i / last);
        var facts = CrashFacts.Of(clip);
        Check(facts.wheels == 2 && facts.doors == 1 && facts.rolls == 2 && Math.Abs(facts.inAir - 1f) < 0.01f, "it counts what came off in the crash, the rolls and the time in the air");
        Check(facts.Score(Config) > plain + 20f, "which all make it better");
        Check(facts.Describe(20f) == "72 km/h, 2 wheels lost, a door torn off, rolled 2 times" && new CrashFacts().Describe(10f) == "36 km/h", "and says so");
        Check(new CrashFacts().Describe(10f, true) == "22 mph", "in miles for those who count in them");
        for (int i = 0; i < clip.frames; i++) car.poses[i].turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)Math.PI);
        Check(CrashFacts.Of(clip).rolls == 0, "lying on its roof all along isn't rolling");
        var two = Clip(cars: 2);
        float alone = CrashFacts.Of(two).Score(Config);
        two.cars[1].hit = 4f;
        Check(CrashFacts.Of(two).Score(Config) == alone + Config.perOtherCar, "taking a friend along is worth more, but not one who only drove past");
    }

    static void Sending()
    {
        Console.WriteLine("Sending the best crash");
        int frames = (int)((Config.before + Config.after) * Rate) + 1;
        var clip = Clip(frames, Config.cars, Config.parts);
        clip.truck = new ReplayTruck { stations = Enumerable.Range(0, frames).Select(i => 5000f - i * 0.67f).ToArray() };
        byte[] bytes = ReplayCodec.Write(clip);
        Check(bytes.Length < 13000, $"the biggest there can be is small ({bytes.Length} bytes)");
        var back = ReplayCodec.Read(bytes);
        float off = 0f, turned = 0f;
        for (int c = 0; c < clip.cars.Length; c++)
        for (int i = 0; i < frames; i++)
        {
            off = Math.Max(off, Vector3.Distance(clip.cars[c].poses[i].at, back.cars[c].poses[i].at));
            turned = Math.Max(turned, 1f - Math.Abs(Quaternion.Dot(clip.cars[c].poses[i].turn, back.cars[c].poses[i].turn)));
        }
        Check(off < 0.01f && 2f * Math.Acos(1f - turned) * 180f / Math.PI < 0.25f, "it arrives to the centimetre, and turned the right way");
        Check(ReplayCodec.Write(back).SequenceEqual(ReplayCodec.Write(ReplayCodec.Read(ReplayCodec.Write(back)))) && back.cars[1].build == clip.cars[1].build && back.seed == clip.seed && back.cars[0].player == -1
            && back.parts[0].first == 10 && back.hitFrame == clip.hitFrame && back.truck.first == 0 && back.truck.stations.SequenceEqual(clip.truck.stations)
            && ReplayCodec.Read(ReplayCodec.Write(Clip())).truck == null, "with everything else as it was");
        Check(ReplayCodec.Read(null) == null && ReplayCodec.Read(new byte[0]) == null, "none is none");
        bool refused = true, threw = false;
        var random = new Random(1);
        for (int cut = 0; cut < bytes.Length; cut += 37) refused &= ReplayCodec.Read(bytes.Take(cut).ToArray()) == null;
        try
        {
            for (int n = 0; n < 3000; n++)
            {
                var bad = (byte[])bytes.Clone();
                for (int k = 0; k < 4; k++) bad[random.Next(n % 2 == 0 ? 90 : bad.Length)] = (byte)random.Next(256);
                var read = ReplayCodec.Read(bad);
                if (read == null) continue;
                CrashFacts.Of(read);
                ReplayView.Ground(read);
                read.Star.TryPose(read.hitFrame, out _);
            }
        }
        catch (Exception e) { Console.WriteLine(e); threw = true; }
        Check(refused && !threw, "a broken one is refused, or at least harmless");
        Check(Math.Abs(Quaternion.Dot(ReplayCodec.UnpackTurn(ReplayCodec.PackTurn(default)), Quaternion.Identity)) > 0.999f, "a turn that is no turn is none");
    }

    static void Showing()
    {
        Console.WriteLine("Showing the best crash");
        var clip = Clip();
        float length = ReplayView.Length(clip, Config), before = 0f;
        bool forwards = true;
        for (float t = 0f; t < length; t += 0.01f)
        {
            float now = ReplayView.ClipSecond(clip, t, Config);
            forwards &= now >= before && now - before < 0.0101f;
            before = now;
        }
        Check(forwards && Math.Abs(before - clip.Seconds) < 0.02f, "it runs from start to end without jumping");
        Check(length > clip.Seconds + 1f && length < 12f, $"slowed round the hit, but over soon ({length:F1} s)");
        float slowAt = clip.HitSecond - Config.slowBefore;
        Check(Math.Abs(ReplayView.ClipSecond(clip, slowAt + 1f, Config) - slowAt - Config.slow) < 0.01f, "at the speed in the config");

        clip.Star.poses[3] = new ReplayPose { at = new Vector3(1f, 0f, 0f), turn = Quaternion.Identity };
        clip.Star.poses[4] = new ReplayPose { at = new Vector3(2f, 0f, 0f), turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1f) };
        Check(clip.Star.TryPose(3.5f, out var half) && Math.Abs(half.at.X - 1.5f) < 1e-4f && Math.Abs(Quaternion.Dot(half.turn, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.5f))) > 0.9999f, "smooth between frames");
        Check(clip.Star.TryPose(clip.Star.Last, out _) && !clip.Star.TryPose(-0.1f, out _) && !clip.Star.TryPose(float.NaN, out _), "and only where there are any");

        var (x, z, size) = ReplayView.Ground(clip);
        Check(size <= ReplayView.MostGround && clip.Star.poses.All(p => Math.Abs(p.at.X - x) < size / 2f && Math.Abs(p.at.Z - z) < size / 2f), $"the ground is under all of it ({size:F0} m)");
        clip.Star.poses[0].at = new Vector3(-310f, 0f, 0f);
        (x, z, size) = ReplayView.Ground(clip);
        Check(size == ReplayView.MostGround && x == 0f && z == 0f, "but never bigger than it may be, with the hit in the middle");

        // Parked at the origin in a ring of trees with one gap.
        var still = Clip();
        for (int i = 0; i < still.frames; i++) still.Star.poses[i].at = new Vector3(0f, 0f, i * 0.001f);
        var trees = new List<Vector2>();
        for (int i = 0; i < 64; i++)
        {
            double t = 2 * Math.PI * i / 64;
            if (Math.Abs(t - Math.PI / 2) > 0.45) trees.Add(new Vector2((float)Math.Sin(t), (float)Math.Cos(t)) * 6f);
        }
        float angle = ReplayView.BestAngle(still, trees, 11f);
        Check(Math.Abs(Math.Sin(angle) - 1f) < 0.05f, "the camera looks through a gap in the trees");
        angle = ReplayView.BestAngle(still, new Vector2[0], 11f);
        Check(Math.Cos(angle) > 0.2f && Math.Cos(angle) < 0.8f, "and with none, from ahead and to one side");
    }

    static void Ground()
    {
        Console.WriteLine("The ground under the replay");
        var layout = MountainGenerator.Build(77, 2);
        var camp = layout.Camps[1];
        foreach (double across in new[] { camp.X, 3 })
        {
            var clip = Clip();
            clip.seed = 77;
            clip.mountain = 2;
            clip.origin = new Vector3((float)across, (float)layout.HeightAt(across, camp.EndZ), (float)camp.EndZ); // where two stages meet, more or less
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var ground = new ReplayGround(clip);
            double most = 0;
            var random = new Random(5);
            for (int i = 0; i < 2000; i++)
            {
                double x = ground.X + random.NextDouble() * ground.Size, z = ground.Z + random.NextDouble() * ground.Size;
                most = Math.Max(most, Math.Abs(ground.HeightAt(x, z) - layout.HeightAt(x, z)));
            }
            Check(most < 1.5, $"it is the mountain that was driven on, planned again (at most {most:F2} m off, {clock.ElapsedMilliseconds} ms)");
            Check(ground.X >= 0 && ground.Z >= 0 && ground.X + ground.Size <= layout.TotalWidth, "and stays inside its edges");
            Check(ground.Props.Count > 5 && ground.Props.Count < 1500 && ground.Props.All(p => Math.Abs(p.Y - ground.HeightAt(p.X, p.Z)) < 1), $"with its {ground.Props.Count} props standing on it");
            Check(ground.Colors.Any(c => c > 0) && new ReplayGround(clip, layout).Props.Count == ground.Props.Count, "the same as from the mountain itself, if that is still there");
        }
    }
}
