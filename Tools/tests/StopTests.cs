// Tests for reaching a stop on a generated mountain, and for checking that everyone built the same one (Assets/Scripts/Rules/Run).
using System;
using System.Linq;
using Downhill.Rules.Mountain;
using Downhill.Rules.Run;
using Downhill.World;

static class StopTests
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
        Zones();
        Camps();
        Agreement();
        return failures;
    }

    static void Zones()
    {
        Console.WriteLine("Reaching a stop");
        var layout = MountainGenerator.Build(12345, 1);
        var zones = Enumerable.Range(0, 4).Select(i => StopZone.Of(layout, i)).ToArray();
        var camp = zones[1];
        double middle = (camp.StartZ + camp.EndZ) / 2;
        Check(!camp.Reached(new MapPoint(camp.X, camp.StartZ - 1)) && camp.Reached(new MapPoint(camp.X, camp.StartZ + 1)), "driving in under the arch is arriving");
        Check(!camp.Reached(new MapPoint(camp.X + 100, middle)) && camp.Reached(new MapPoint(camp.X + 100, camp.EndZ + 1)), "passing the camp by counts once they are below it");
        Check(zones.All(z => layout.Trail.Points.Any(z.Contains)), "the trail runs through every stop");

        var above = new MapPoint(camp.X, camp.StartZ - 200);
        Check(!camp.MustComeBack(above, false) && camp.MustComeBack(above, true), "they may go back up for the others, until everyone is in");
        Check(camp.MustComeBack(new MapPoint(camp.X, camp.EndZ + 40), false) && !camp.MustComeBack(new MapPoint(camp.X, middle), true), "but may never go on ahead");
        Check(camp.MustComeBack(new MapPoint(-1900, 4000), true), "someone far off the mountain is fetched");

        bool inside = true, apart = true;
        foreach (var z in zones)
        {
            var spots = Enumerable.Range(0, 4).Select(z.CarSpot).ToArray();
            var cargo = Enumerable.Range(0, 9).Select(z.CargoSpot).ToArray();
            var logs = Enumerable.Range(0, 8).Select(z.LongCargoSpot).ToArray();
            inside &= spots.Concat(cargo).Concat(logs).All(z.Contains);
            // Two metres each way along the camp, and a car has to fit between them.
            apart &= logs.All(a => logs.All(b => a.X == b.X ? a.Z == b.Z || Math.Abs(a.Z - b.Z) >= 5 : Math.Abs(a.X - b.X) >= 5))
                     && logs.All(a => cargo.All(c => a.DistanceTo(c) > 5) && spots.All(s => Math.Abs(a.X - s.X) > 4));
            for (int i = 0; i < 4; i++)
            for (int j = 0; j < i; j++) apart &= spots[i].DistanceTo(spots[j]) >= 5;
            apart &= cargo.All(c => spots.All(s => s.DistanceTo(c) > 4));
        }
        Check(inside && apart, "cars and cargo are put down inside the camp, clear of each other");
        // The next stage's ground may not be there yet.
        Check(Enumerable.Range(1, 3).All(i => Enumerable.Range(0, 4).All(n => zones[i].CarSpot(n).Z < layout.Stages[i - 1].MaxZ)
              && Enumerable.Range(0, 8).All(n => zones[i].LongCargoSpot(n).Z + 2 < layout.Stages[i - 1].MaxZ)), "and on the ground of the stage they came down");
    }

    static void Camps()
    {
        Console.WriteLine("What stands in the camps");
        bool roomy = true, boards = true, garages = true, inside = true, clear = true, offTrail = true, apart = true;
        foreach (var layout in new[] { MountainGenerator.Build(12345, 1), MountainGenerator.Build(7, 8) })
        {
            // Coarse ground will do, as only the places matter here.
            var stages = layout.Stages.Select(s => StageProps.For(layout, new StageGround(layout, s, 65, 64))).ToArray();
            int[] Count(PropKind kind) => stages.Select(ps => ps.Count(p => p.Kind == kind)).ToArray();
            boards &= Count(PropKind.CargoBoard).SequenceEqual(new[] { 2, 1, 0 });
            garages &= Count(PropKind.RepairBench).SequenceEqual(new[] { 1, 1, 1 }) && Count(PropKind.Shack).SequenceEqual(new[] { 0, 0, 1 });

            var zones = Enumerable.Range(0, 4).Select(i => StopZone.Of(layout, i)).ToArray();
            var things = stages.SelectMany(ps => ps).Where(p => p.Kind >= PropKind.CargoBoard && p.Kind <= PropKind.Shack).ToArray();
            double Size(Prop p) => p.Kind == PropKind.Shack ? 3.7 : p.Kind == PropKind.ScrapPile ? 1.5 : p.Kind == PropKind.CargoBoard || p.Kind == PropKind.RepairBench ? 1.2 : 0.5;
            // Lying along the camp, two metres each way, beside tents that reach 1.5 across it.
            foreach (var p in stages.SelectMany(ps => ps).Where(p => p.Kind == PropKind.Tent || p.Kind == PropKind.Campfire))
                roomy &= zones.All(z => Enumerable.Range(0, 8).Select(z.LongCargoSpot).All(s => Math.Abs(s.X - p.X) > 3 || Math.Abs(s.Z - p.Z) > 5));
            foreach (var p in things)
            {
                var at = new MapPoint(p.X, p.Z);
                var zone = zones.FirstOrDefault(z => z.Contains(at));
                inside &= zone.Contains(at);
                clear &= Enumerable.Range(0, 4).All(i => zone.CarSpot(i).DistanceTo(at) > Size(p) + 3) && Enumerable.Range(0, 9).All(i => zone.CargoSpot(i).DistanceTo(at) > Size(p) + 1);
                clear &= Enumerable.Range(0, 8).All(i => zone.LongCargoSpot(i).DistanceTo(at) > Size(p) + 2.5);
                offTrail &= layout.Trail.Nearest(at, out double away, out _, out _) && away > layout.Config.trailHalfWidth + Size(p);
                apart &= things.All(o => o.Equals(p) || new MapPoint(o.X, o.Z).DistanceTo(at) > (p.Kind == PropKind.Shack || o.Kind == PropKind.Shack ? 3 : 1));
            }
        }
        Check(roomy, "a log doesn't land on a tent or the fire");
        Check(boards, "the top and both camps have a cargo board");
        Check(garages, "every stop below has a repair bench, and the base a garage");
        Check(inside && offTrail, "it all stands in the camp and off the trail");
        Check(clear && apart, "clear of each other and of where cars and cargo are put down");
    }

    static void Agreement()
    {
        Console.WriteLine("Building the same mountain");
        var a = new MountainAgreement();
        ulong mine = MountainGenerator.Build(5, 2).Checksum(), other = MountainGenerator.Build(6, 2).Checksum();
        a.Start(1);
        a.Report(7, 1, mine);
        Check(a.Check(7) == MountainMatch.Waiting, "a client who finishes first waits for the host's checksum");
        a.SetHost(MountainGenerator.Build(5, 2).Checksum());
        a.Report(8, 1, other);
        Check(a.Check(7) == MountainMatch.Same && a.Check(8) == MountainMatch.Different && a.Check(9) == MountainMatch.Waiting, "same, different and not heard from are told apart");
        a.SetReady(7, 1);
        a.SetReady(8, 1);
        Check(a.AllReady(new ulong[] { 7 }) && !a.AllReady(new ulong[] { 7, 8 }) && !a.AllReady(new ulong[] { 7, 9 }) && a.AllReady(new ulong[0]), "the team is ready when everyone has the right ground");
        a.SetReady(7, 1, 2);
        a.SetReady(8, 1, 3);
        Check(a.HasStages(7, 2) && !a.HasStages(7, 3) && !a.HasStages(8, 1) && !a.HasStages(9, 1), "and how far down each of them can go is known");
        a.Start(2);
        a.SetHost(mine);
        a.Report(8, 1, other);
        a.SetReady(7, 1);
        Check(a.Check(8) == MountainMatch.Waiting && !a.AllReady(new ulong[] { 7 }), "late reports about the last mountain are ignored");
    }
}
