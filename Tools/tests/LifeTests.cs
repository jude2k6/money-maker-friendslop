// Tests for what moves on the mountain (animals, rocks, the logging truck) and how the ground looks: the
// Unity-free half of MountainLife.
using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Mountain;
using Downhill.World;

static class LifeTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        Console.WriteLine("Life on the mountain");
        Truck();
        Timetable();
        Slides();
        Animals();
        Codec();
        Tracks();
        Paint();
        Cover();
        Sounds();
        return failures;
    }

    static void Truck()
    {
        double widest = 0, sharpest = 0, nearestRamp = 99;
        for (int i = 0; i < 20; i++)
        {
            var m = MountainGenerator.Build((ulong)i * 31 + 5, i % 8 + 1);
            var route = new TruckRoute(m);
            var ramps = m.Stages.SelectMany(s => s.TrailRamps).ToList();
            for (double s = 10; s < m.Trail.Length - 10; s += 4)
            {
                widest = Math.Max(widest, Math.Abs(route.LaneAt(s)) + TruckRoute.HalfWidth);
                sharpest = Math.Max(sharpest, Math.Abs(route.LaneAt(s + 1) - route.LaneAt(s)));
                foreach (var r in ramps) if (Math.Abs(r.Position.Z - m.Trail.PointAt(s).Z) < 20) nearestRamp = Math.Min(nearestRamp, route.PointAt(s).DistanceTo(r.Position));
            }
        }
        Check(widest < 6, $"the truck stays on the trail (its side gets {widest:F1} m from the middle, the edge is at 6)");
        Check(sharpest < 0.3, "it changes lanes gently");
        Check(nearestRamp > 2.5 + TruckRoute.HalfWidth, $"it goes round ramps (comes within {nearestRamp:F1} m of the middle of one)");

        var layout = MountainGenerator.Build(12345, 1);
        var road = new TruckRoute(layout);
        double lane = road.LaneAt(900);
        Check(road.Gap(1000, 900, lane) > 90 && road.Gap(1000, 900, lane) < 100 && double.IsInfinity(road.Gap(1000, 900, -lane)) && double.IsInfinity(road.Gap(1000, 1010, lane)),
            "it only minds what is ahead of it and in its own lane");
        var at = road.PointAt(900);
        Check(TruckRoute.Locate(layout.Trail, at, out double station, out double right) && Math.Abs(station - 900) < 1 && Math.Abs(right - lane) < 0.1, "places on the trail are found again");

        var truck = new TruckDriver { Station = 1000 };
        for (int i = 0; i < 500; i++) truck.Step(0.02, double.PositiveInfinity, 0);
        double afterTen = 1000 - truck.Station;
        Check(Math.Abs(truck.Speed - TruckDriver.Cruise) < 0.01 && !truck.Horn, "on an empty road it gets up to speed, quietly");
        // A car broken down 100 m ahead.
        double car = truck.Station - 100;
        bool honked = false;
        int ticks = 0;
        while (truck.Speed > 0.01 && ticks++ < 5000) { truck.Step(0.02, truck.Station - car, 0); honked |= truck.Horn; }
        Check(honked && truck.Station - car > 0.5 && truck.Station - car < 8, $"it stops short of a broken-down car, honking ({truck.Station - car:F1} m)");
        for (int i = 0; i < 50 * 12; i++) truck.Step(0.02, Math.Max(0, truck.Station - car), 0);
        Check(truck.Station < car, "after a while it shoves through");
        truck.Station = 30;
        for (int i = 0; i < 50 * 60; i++) truck.Step(0.02, double.PositiveInfinity, 20);
        Check(truck.Station == 20 && truck.Speed < 0.01, "it stops at the top of its stage");
    }

    static void Timetable()
    {
        var m = MountainGenerator.Build(3, 2);
        var stage = m.Stages[1];
        var times = new TruckTimetable(4);
        double lead = stage.StartStation + 100, clock = 0, station;
        while (!times.SetsOff(0.1, lead, stage, out station) && clock < 200) clock += 0.1;
        Check(Math.Abs(clock - TruckTimetable.FirstWait) < 0.5 && Math.Abs(station - lead - TruckTimetable.Ahead) < 1e-6, "the first truck sets off well below the leader");
        bool early = false;
        for (int i = 0; i < 2000; i++) early |= times.SetsOff(0.1, stage.EndStation - 100, stage, out _);
        Check(!early, "none sets off right in front of someone near the camp");
        Check(times.SetsOff(0.1, lead, stage, out station) && station + TruckRoute.Tail <= stage.EndStation, "it never starts inside a camp");
        Check(!TruckTimetable.Finished(500, 100, 600, 50) && TruckTimetable.Finished(500, 100, 900, 250) && !TruckTimetable.Finished(500, 100, 400, 250) && TruckTimetable.Finished(100, 100, 50, 250),
            "it goes only when it has passed everyone or reached the top, out of sight");
    }

    static void Slides()
    {
        Check(SlideClock.Notices(500, 440) && !SlideClock.Notices(500, 400) && !SlideClock.Notices(500, 490) && !SlideClock.Notices(500, 520), "a slide starts for someone coming down to it, not past it");
        var slide = new SlideClock();
        for (int i = 0; i < 100; i++) slide.Step(0.1, 5, false);
        Check(slide.Now == SlideClock.Phase.Waiting && slide.Released == 0, "nothing falls until someone comes");
        slide.Step(0.1, 5, true);
        double time = 0;
        Check(slide.Now == SlideClock.Phase.Trembling, "it trembles first");
        while (slide.Released == 0) { slide.Step(0.02, 5, true); time += 0.02; }
        Check(Math.Abs(time - SlideClock.Tremble) < 0.05, "a warning's worth of trembling");
        while (slide.Released < 5) { slide.Step(0.02, 5, true); time += 0.02; }
        Check(time < 4 && slide.Now == SlideClock.Phase.Resting, "every rock goes within a few seconds");
        for (int i = 0; i < 100; i++) slide.Step(0.1, 5, true);
        Check(slide.Now == SlideClock.Phase.Resting && slide.Released == 5, "it doesn't go off again at once");
        for (int i = 0; i < 700; i++) slide.Step(0.1, 5, false);
        slide.Step(0.1, 5, true);
        Check(slide.Now == SlideClock.Phase.Trembling && slide.Released == 0, "but later it does");
    }

    static void Animals()
    {
        bool Anywhere(double x, double z) => true;
        var none = new List<AnimalMind.Threat>();
        // Left alone for ten minutes. Speeds are followed exactly here.
        double furthest = 0, walked = 0;
        for (int n = 0; n < 6; n++)
        {
            var spec = AnimalSpec.Of((AnimalKind)(n % 3));
            var mind = new AnimalMind(spec, 100, 100, (ulong)n);
            double x = 100, z = 100;
            for (int i = 0; i < 3000; i++)
            {
                mind.Think(0.2, x, z, none, Anywhere);
                x += mind.DirX * mind.Speed * 0.2;
                z += mind.DirZ * mind.Speed * 0.2;
                walked += mind.Speed * 0.2;
                furthest = Math.Max(furthest, Math.Max(Math.Abs(x - 100), Math.Abs(z - 100)));
            }
        }
        Check(walked / 6 > 50 && furthest < 12, $"animals wander about but stay near home (walked {walked / 6:F0} m, never more than {furthest:F0} m away)");

        // A car at 15 m/s straight at them, and passing.
        int saved = 0, panicked = 0, tries = 0;
        for (int n = 0; n < 30; n++)
        {
            var mind = new AnimalMind(AnimalSpec.Of((AnimalKind)(n % 3)), 0, 0, (ulong)n);
            double x = 0, z = 0, carX = (n % 10 - 4.5) * 0.4, carZ = -60, nearest = 99;
            for (int i = 0; i < 40; i++)
            {
                mind.Think(0.2, x, z, new List<AnimalMind.Threat> { new AnimalMind.Threat { x = carX, z = carZ, vz = 15, car = true } }, Anywhere);
                for (int k = 0; k < 10; k++)
                {
                    x += mind.DirX * mind.Speed * 0.02;
                    z += mind.DirZ * mind.Speed * 0.02;
                    carZ += 15 * 0.02;
                    nearest = Math.Min(nearest, Math.Sqrt((x - carX) * (x - carX) + (z - carZ) * (z - carZ)));
                }
            }
            tries++;
            if (nearest > 2) saved++;
            for (int i = 0; i < 60; i++) mind.Think(0.2, x, z, none, Anywhere);
            if (!mind.Fleeing) panicked++;
        }
        Check(saved == tries, $"they get out of the way of a car with room to ({saved} of {tries})");
        Check(panicked == tries, "and calm down after it has gone");

        var calm = new AnimalMind(AnimalSpec.Of(AnimalKind.Goat), 0, 0, 1);
        AnimalMind.Threat Person(double speed) => new AnimalMind.Threat { x = 0, z = -4, vz = speed };
        calm.Think(0.2, 0, 0, new List<AnimalMind.Threat> { Person(4.8) }, Anywhere);
        bool stayed = !calm.Fleeing;
        calm.Think(0.2, 0, 0, new List<AnimalMind.Threat> { Person(7) }, Anywhere);
        Check(stayed && calm.Fleeing && calm.DirZ > 0.9, "someone can walk up to one, but not sprint");

        // A cliff in the way.
        bool fell = false;
        var cornered = new AnimalMind(AnimalSpec.Of(AnimalKind.Pig), 0, 0, 2);
        double px = 0, pz = 0;
        for (int i = 0; i < 50; i++)
        {
            cornered.Think(0.2, px, pz, new List<AnimalMind.Threat> { new AnimalMind.Threat { x = px, z = pz - 5, vz = 7 } }, (x, z) => z < 10);
            px += cornered.DirX * cornered.Speed * 0.2;
            pz += cornered.DirZ * cornered.Speed * 0.2;
            fell |= pz >= 10;
        }
        Check(!fell, "a frightened animal doesn't run off a cliff");
        cornered.Hit();
        cornered.Think(0.2, 0, 0, none, Anywhere);
        bool down = cornered.Dazed && cornered.Speed == 0;
        for (int i = 0; i < 18; i++) cornered.Think(0.2, 0, 0, none, Anywhere);
        Check(down && !cornered.Dazed && cornered.Fleeing, "one that is hit lies there, then runs");

        int Count(AnimalKind kind, Func<Temper, bool> what)
        {
            var temper = new Temper(AnimalSpec.Of(kind), 5);
            int count = 0;
            bool was = false;
            for (int i = 0; i < 50 * 60; i++) { bool hop = temper.Step(0.02), now = what(temper) || hop; if (now && !was) count++; was = now; }
            return count;
        }
        Check(Count(AnimalKind.Goat, t => false) >= 6 && Count(AnimalKind.Cow, t => t.Balking) == 0 && Count(AnimalKind.Pig, t => t.Balking) >= 4, "goats hop, pigs stop, cows just go");
        Check(AnimalSpec.Of(AnimalKind.Cow).SpeedWith(250) > AnimalSpec.Of(AnimalKind.Goat).SpeedWith(250) * 2 && AnimalSpec.Of(AnimalKind.Goat).SpeedWith(0) > AnimalSpec.Of(AnimalKind.Cow).SpeedWith(0),
            "a goat is quickest with nothing to carry, and a cow with a piano");
    }

    static void Codec()
    {
        var news = new LifeNews { mountain = 60000, sequence = 65535, truck = true, horn = true, truckStation = 9876.54, truckSpeed = 9.8f };
        for (int i = 0; i < 100; i++) news.entries.Add(new LifeEntry { id = (ushort)(i * 600), x = i * 5.5f, y = i * 13.37f - 40f, z = i * 80.01f, yaw = i * 3.6f, state = (byte)i });
        byte[] first = LifeCodec.Pack(news), second = LifeCodec.Pack(news, LifeCodec.MostEntries);
        var got = new LifeNews();
        Check(first.Length < 1000, $"a full packet is {first.Length} bytes");
        bool ok = LifeCodec.TryUnpack(first, got) && got.mountain == 60000 && got.sequence == 65535 && got.truck && got.horn
            && Math.Abs(got.truckStation - 9876.54) < 0.006 && Math.Abs(got.truckSpeed - 9.8f) < 0.06 && got.entries.Count == LifeCodec.MostEntries;
        var all = got.entries.ToList();
        ok &= LifeCodec.TryUnpack(second, got) && got.entries.Count == 20;
        all.AddRange(got.entries);
        Check(ok, "news survives packing, split over two packets");
        Check(all.Zip(news.entries, (a, b) => a.id == b.id && a.state == b.state && Math.Abs(a.x - b.x) < 0.01 && Math.Abs(a.y - b.y) < 0.01 && Math.Abs(a.z - b.z) < 0.01 && Math.Abs(a.yaw - b.yaw) < 0.8).All(x => x),
            "everything is within a centimetre of where it was");
        Check(!LifeCodec.TryUnpack(null, got) && !LifeCodec.TryUnpack(new byte[3], got) && !LifeCodec.TryUnpack(first.Take(200).ToArray(), got) && !LifeCodec.TryUnpack(new byte[] { 0, 0, 0, 0, 1 }, got), "nonsense is refused");
        Check(LifeCodec.TryUnpack(LifeCodec.Pack(new LifeNews()), got) && !got.truck && got.entries.Count == 0, "no news is fine too");
    }

    static void Tracks()
    {
        // Something at a steady 5 m/s, heard of ten times a second and drawn at 60.
        var track = new LifeTrack();
        float now = 0f, fastest = 0f, slowest = 99f;
        for (int send = 0; send < 20; send++)
        {
            track.Hear(new LifeEntry { x = 0.5f * send, yaw = (350 + send) % 360 }, now);
            for (int f = 0; f < 6; f++)
            {
                float was = track.x;
                track.Step(0.1f / 6f);
                now += 0.1f / 6f;
                if (send < 3) continue;
                fastest = Math.Max(fastest, (track.x - was) * 60f);
                slowest = Math.Min(slowest, (track.x - was) * 60f);
            }
        }
        Check(fastest < 5.2f && slowest > 4.8f, $"steady movement looks steady ({slowest:F2} to {fastest:F2} m/s)");
        Check(Math.Abs(track.yaw - 369f) < 0.5f, "it turns the short way round");
        track.Hear(new LifeEntry { x = 500f }, now);
        Check(track.x == 500f, "a rock put back at the top doesn't slide there");
    }

    static void Paint()
    {
        var surfaces = (Surface[])Enum.GetValues(typeof(Surface));
        var mean = new Dictionary<Surface, double[]>();
        bool valid = true, repeats = true;
        foreach (var s in surfaces)
        {
            var sum = new double[3];
            double inside = 0, across = 0;
            double Light(int x, int y) { GroundPaint.Pixel(s, x, y, out float r, out float g, out float b); return 0.3 * r + 0.59 * g + 0.11 * b; }
            for (int y = 0; y < GroundPaint.Size; y++)
            {
                for (int x = 0; x < GroundPaint.Size; x++)
                {
                    GroundPaint.Pixel(s, x, y, out float r, out float g, out float b);
                    valid &= r >= 0 && r <= 1 && g >= 0 && g <= 1 && b >= 0 && b <= 1;
                    sum[0] += r; sum[1] += g; sum[2] += b;
                }
                across += Math.Abs(Light(GroundPaint.Size - 1, y) - Light(0, y)) + Math.Abs(Light(y, GroundPaint.Size - 1) - Light(y, 0));
                inside += (Math.Abs(Light(40, y) - Light(41, y)) + Math.Abs(Light(77, y) - Light(78, y)) + Math.Abs(Light(y, 40) - Light(y, 41)) + Math.Abs(Light(y, 77) - Light(y, 78))) / 2;
            }
            repeats &= across < inside * 2 + 0.5;
            mean[s] = sum.Select(v => v / GroundPaint.Size / GroundPaint.Size).ToArray();
        }
        Check(valid, "ground colours are real colours");
        Check(repeats, "ground textures repeat without a visible seam");
        double Bright(Surface s) => 0.3 * mean[s][0] + 0.59 * mean[s][1] + 0.11 * mean[s][2];
        var order = new[] { Surface.Scree, Surface.Grass, Surface.Trail, Surface.Trees, Surface.Cliff };
        double least = Enumerable.Range(1, 4).Min(i => Bright(order[i - 1]) - Bright(order[i]));
        Check(least > 0.04, "every kind of ground has its own brightness, for anyone who can't tell the colours apart: " + string.Join(", ", order.Select(s => $"{s} {Bright(s):F2}")));
    }

    static void Cover()
    {
        var m = MountainGenerator.Build(7, 3);
        var g = new StageGround(m, m.Stages[0], heightResolution: 129);
        const int n = GroundCover.Resolution;
        foreach (CoverKind kind in Enum.GetValues(typeof(CoverKind)))
        {
            var counts = GroundCover.For(m, g, kind);
            int total = 0, wrong = 0;
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                total += counts[z, x];
                if (counts[z, x] > 0 && m.SurfaceAt((x + 0.5) / n * g.Stage.SizeX, g.Stage.MinZ + (z + 0.5) / n * g.Stage.SizeZ) != GroundCover.GrowsOn(kind)) wrong += counts[z, x];
            }
            Check(total > 10000 && wrong < total * 0.05, $"{kind} covers its own kind of ground ({total}, {100.0 * wrong / total:F1}% over the edge)");
        }
    }

    static void Sounds()
    {
        var pig = new AnimalMind(AnimalSpec.Of(AnimalKind.Pig), 0, 0, 1);
        pig.Bolt(1, 0);
        bool Running(double seconds)
        {
            for (double t = 0; t < seconds; t += 0.2) pig.Think(0.2, 0, 0, new System.Collections.Generic.List<AnimalMind.Threat>(), (x, z) => true);
            return pig.Fleeing && pig.Speed == AnimalSpec.Of(AnimalKind.Pig).flee;
        }
        Check(Running(4) && pig.DirX > 0.99 && !Running(4), "a pig out of its crate runs for it, and then calms down enough to be caught");
        foreach (var (name, s) in new[] { ("horn", LifeSounds.Horn()), ("rumble", LifeSounds.Rumble()), ("squeal", LifeSounds.Squeal()) })
            Check(s.All(v => Math.Abs(v) <= 1f) && s.Max() > 0.4f && Math.Abs(s[0] - s[^1]) < 0.35f, $"the {name} is loud enough, isn't clipped and loops");
        float Loud(float condition) => LifeSounds.SquealVolume(condition, 0.5f);
        Check(Loud(1f) > 0f && Loud(1f) < 0.1f && Loud(0.75f) > Loud(0.9f) && Loud(0.5f) == 1f && Loud(0f) == 1f, "a pig squeals louder the worse its crate is");
    }
}
