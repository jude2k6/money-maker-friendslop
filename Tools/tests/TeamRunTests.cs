// Tests for the whole run (Assets/Scripts/Rules/Run): run and garage in step, player requests, packing for the network, player ids.
using System;
using System.Linq;
using System.Text.Json;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;

static class TeamRunTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static readonly double[] DriveTimes = { 240, 200, 280 };
    static readonly JsonSerializerOptions Fields = new JsonSerializerOptions { IncludeFields = true, IgnoreReadOnlyProperties = true };

    static string Save(TeamRun run) =>
        JsonSerializer.Serialize(new object[] { run.state, run.garage, run.garages, run.lastSettlement, run.loanersIssued }, Fields);

    static TeamRun NewRun(int players = 2) => new TeamRun(RunMode.Endless, 42, Enumerable.Range(0, players));

    static TeamRun OnFirstStage(int players = 2)
    {
        var run = NewRun(players);
        run.TryStartMountain(DriveTimes);
        run.TryLeaveCamp();
        return run;
    }

    static void ArriveAll(TeamRun run)
    {
        foreach (var p in run.state.players.ToArray()) run.TryArrive(p.id);
    }

    /// <summary>To the garage after a mountain, with the quota met.</summary>
    static void FinishMountain(TeamRun run)
    {
        while (run.state.phase == RunPhase.Driving || run.state.phase == RunPhase.AtCamp)
        {
            ArriveAll(run);
            if (run.state.phase == RunPhase.AtCamp) run.TryLeaveCamp();
        }
        run.state.ledger.chippedIn = run.state.ledger.quota;
        run.TrySettle();
    }

    static GarageResult Ask(TeamRun run, int player, RunRequestKind kind, int a = 0, int b = 0, int target = 0) =>
        run.Handle(player, new RunRequest { kind = kind, a = a, b = b, target = target });

    static bool InStep(TeamRun run) => run.state.players.All(p =>
        p.ride == Ride.OnFoot ? run.DamageInWorld(p.id).totalled : run.garages[p.id].hasLoaner == (p.ride == Ride.Loaner));

    public static int Run()
    {
        failures = 0;
        Loaners();
        Requests();
        RandomPlay();
        Roster();
        return failures;
    }

    static void Loaners()
    {
        Console.WriteLine("Run and garage: loaners");
        var run = OnFirstStage();
        run.garages[0].wheelbase = Wheelbase.Long;
        run.TryTotalCar(0);
        Check(run.garages[0].damage.totalled && !run.garages[0].hasLoaner, "a totalled car is totalled in the garage too");
        run.TryArrive(0);
        Check(run.garages[0].hasLoaner && run.state.FindPlayer(0).ride == Ride.Loaner, "arriving on foot gets a loaner in both");
        Check(!run.DamageInWorld(0).totalled && run.BuildInWorld(0).packed == 0, "which is undamaged and stock");
        run.TryArrive(1);
        run.TryLeaveCamp();
        run.TryTotalCar(0);
        Check(run.garages[0].loanerDamage.totalled, "a loaner can be totalled as well");
        run.TryArrive(0);
        Check(!run.garages[0].loanerDamage.totalled && run.loanersIssued == 2 && InStep(run), "and is swapped for another at the next stop");

        FinishMountain(run);
        Check(run.state.phase == RunPhase.Garage && InStep(run), "still in step back at the garage");
        run.state.FindPlayer(0).wallet.Add(5000);
        Check(Ask(run, 0, RunRequestKind.Repair) == GarageResult.Ok && !run.garages[0].hasLoaner && run.state.FindPlayer(0).ride == Ride.OwnCar,
            "paying for repairs returns the loaner in both");
        Check(run.BuildInWorld(0).Wheelbase == Wheelbase.Long, "and brings back their own build");

        run = OnFirstStage();
        run.TryTotalCar(0);
        run.TryDisconnect(0);
        run.TryArrive(1);
        run.TryConnect(0);
        Check(run.garages[0].hasLoaner && InStep(run), "someone who dropped out on foot rejoins the camp with a loaner");
    }

    static void Requests()
    {
        Console.WriteLine("Run and garage: requests");
        var run = NewRun();
        var ann = run.state.FindPlayer(0);
        var bob = run.state.FindPlayer(1);
        int money = ann.wallet.balance;
        Check(Ask(run, 0, RunRequestKind.Buy, (int)ModKind.LiftKit) == GarageResult.Ok && ann.wallet.balance < money && bob.wallet.balance == money,
            "buying spends the buyer's money only");
        Check(Ask(run, 0, RunRequestKind.Fit, 1) == GarageResult.Ok && run.BuildInWorld(0).Has(ModKind.LiftKit), "fitting changes the car");
        Check(Ask(run, 1, RunRequestKind.Sell, 1) == GarageResult.NoSuchMod, "nobody can sell someone else's mod");

        run.garages[1].damage.brakeFade = 0.5f;
        int before = ann.wallet.balance;
        Check(Ask(run, 0, RunRequestKind.Repair, 1 << (int)RepairPart.Brakes, target: 1) == GarageResult.Ok
              && run.garages[1].damage.brakeFade == 0f && ann.wallet.balance == before - 40 && bob.wallet.balance == money,
            "a teammate can pay for one part of someone's car");
        Check(Ask(run, 0, RunRequestKind.TakeLoaner) == GarageResult.NotEligibleForLoaner && InStep(run), "no loaner for a car that can be paid for");

        foreach (var (what, player, request) in new[]
        {
            ("a stranger", 9, new RunRequest { kind = RunRequestKind.Buy }),
            ("a repair for a stranger", 0, new RunRequest { kind = RunRequestKind.Repair, target = 9 }),
            ("a gift to a stranger", 0, new RunRequest { kind = RunRequestKind.Give, target = -1, a = 1 }),
            ("a mod that doesn't exist", 0, new RunRequest { kind = RunRequestKind.Buy, a = 99 }),
            ("a wheelbase that doesn't exist", 0, new RunRequest { kind = RunRequestKind.ChangeWheelbase, a = -5 }),
            ("a request that doesn't exist", 0, new RunRequest { kind = (RunRequestKind)200 }),
            ("a negative chip-in", 0, new RunRequest { kind = RunRequestKind.ChipIn, a = -100 }),
        })
        {
            string was = Save(run);
            Check(run.Handle(player, request) != GarageResult.Ok && Save(run) == was, "refused, changing nothing: " + what);
        }

        run.TryStartMountain(DriveTimes);
        Check(Ask(run, 0, RunRequestKind.Buy, 0) == GarageResult.NotAllowedHere && run.PlaceOf(0) == GaragePlace.Mountain, "the garage is shut at the start line");
        run.TryLeaveCamp();
        run.TryArrive(0);
        Check(run.PlaceOf(0) == GaragePlace.Camp && run.PlaceOf(1) == GaragePlace.Mountain, "the first one in can use the camp");
        Check(Ask(run, 0, RunRequestKind.Repair, target: 1) == GarageResult.InvalidRequest, "but not for a teammate still driving");
    }

    /// <summary>Players do anything at any time. The two halves must stay in step, and a client's copy must match.</summary>
    static void RandomPlay()
    {
        Console.WriteLine("Run and garage: random play");
        var random = new Random(7);
        bool inStep = true, copies = true;
        int over = 0, loaners = 0, returned = 0, longest = 0;
        for (int game = 0; game < 200; game++)
        {
            var run = NewRun(4);
            foreach (var p in run.state.players) p.wallet.Add(5000);
            for (int i = 0; i < 300 && !run.state.IsOver; i++)
            {
                int id = random.Next(5), other = random.Next(5);
                bool had = run.garages.TryGetValue(id, out var g) && g.hasLoaner;
                switch (random.Next(12))
                {
                    case 0: run.TryStartMountain(DriveTimes); break;
                    case 1: run.TryLeaveCamp(); break;
                    case 2: case 3: case 4: run.TryArrive(id); break;
                    case 5: run.TryTotalCar(id); break;
                    case 6: run.TryDisconnect(id); break;
                    case 7: run.TryConnect(id); break;
                    case 8:
                        if (run.state.phase == RunPhase.QuotaCheck) run.state.ledger.chippedIn = run.state.ledger.quota;
                        run.TrySettle();
                        break;
                    case 9: if (run.state.board.Count > 0) run.state.TryTakeFromBoard(id, run.state.board[0].id); break;
                    case 10: if (g != null) (run.DamageInWorld(id).axleBend, run.DamageInWorld(id).tornPanels) = (0.8f, 1); break;
                    default:
                        var kind = (RunRequestKind)random.Next(10);
                        if (run.state.phase == RunPhase.Garage && random.Next(2) == 0) kind = RunRequestKind.Repair; // or loaners rarely go back
                        int a = kind == RunRequestKind.Repair ? 0 : random.Next(12);
                        Ask(run, id, kind, a, random.Next(3), kind == RunRequestKind.Repair ? id : other);
                        break;
                }
                if (had && !g.hasLoaner) returned++;
                inStep &= InStep(run);
                byte[] bytes = RunCodec.Write(run);
                longest = Math.Max(longest, bytes.Length);
                var copy = RunCodec.Read(bytes);
                copy.state.stageSeconds = run.state.stageSeconds;
                copies &= Save(copy) == Save(run);
            }
            loaners += run.loanersIssued;
            if (run.state.IsOver) over++;
        }
        Check(inStep, "the run and the garage always agree about loaners");
        Check(copies, "a copy sent over the network is always identical");
        Check(loaners > 100 && returned > 10 && over > 10, $"and it got around: {loaners} loaners, {returned} returned, {over} runs ended");
        Check(longest < 4096, $"the largest was {longest} bytes");
    }

    static void Roster()
    {
        Console.WriteLine("Player ids");
        var roster = new PlayerRoster();
        Check(roster.Sit(0, "ann") == 0 && roster.Sit(1, "bob") == 1, "players are numbered as they join");
        roster.Leave(1);
        Check(roster.PlayerOf(1) == PlayerRoster.Nobody && roster.PlayerOf(0) == 0, "someone who left has no client");
        Check(roster.IdFor("cat") == PlayerRoster.Nobody && roster.Sit(2, "cat") == 2, "a newcomer doesn't get their seat");
        Check(roster.IdFor("bob") == 1 && roster.Sit(3, "bob") == 1 && roster.PlayerOf(3) == 1, "they get their id back under a new client id");
        Check(roster.Sit(4, "bob") == 3, "a second copy on the same machine is another player");
        roster.Leave(4);
        Check(roster.Sit(5, "bob") == 3, "and gets its own id back too");
    }
}
