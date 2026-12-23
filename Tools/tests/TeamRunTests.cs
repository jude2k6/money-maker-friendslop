// Tests for the whole run (Assets/Scripts/Rules/Run): run and garage in step, player requests, packing for the network, player ids.
using System;
using System.Linq;
using System.Text.Json;
using Downhill.Rules;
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
        JsonSerializer.Serialize(new object[] { run.state, run.garage, run.garages, run.lastSettlement, run.loanersIssued, run.repairs, run.tallies }, Fields);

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
        p.ride == Ride.OnFoot ? (run.DamageInWorld(p.id).totalled || p.newcomer) : run.garages[p.id].hasLoaner == (p.ride == Ride.Loaner));

    public static int Run()
    {
        failures = 0;
        Loaners();
        Requests();
        SharedRepairs();
        LeftBehind();
        Carriers();
        TwoCars();
        Salvage();
        News();
        Awards();
        Texts();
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
        Check(!run.DamageInWorld(0).totalled && run.BuildInWorld(0).Equals(CarBuild.Of(run.garages[0].loanerBody)), "which is undamaged and has a body of its own");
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

        Console.WriteLine("Run and garage: newcomers");
        run = OnFirstStage();
        run.TryConnect(5);
        Check(InStep(run) && !run.garages[5].hasLoaner && !run.TryStrip(0, 5), "someone who joins mid-stage has no car here, and no wreck to strip");
        run.TryArrive(0); run.TryArrive(1);
        Check(run.garages[5].hasLoaner && InStep(run) && run.loanersIssued == 1 && run.tallies[5].walkedIn == 0, "they get a loaner when the crew is in");
        run.TryConnect(6);
        Check(run.garages[6].hasLoaner && InStep(run) && run.loanersIssued == 2, "and someone who joins at the camp gets one there");
        FinishMountain(run);
        Check(Ask(run, 5, RunRequestKind.Repair, target: 5) == GarageResult.Ok && !run.garages[5].hasLoaner && InStep(run), "at the garage their own car is waiting, with nothing to pay");
        Check(run.HasRoomFor(9, false) && !run.HasRoomFor(9, true) && run.HasRoomFor(5, true), "anyone can join, except someone who may be a player who just dropped out");
        Check(NewRun().HasRoomFor(9, true), "which doesn't matter before the first mountain");

        run = OnFirstStage();
        run.TryTotalCar(0);
        run.TryArrive(0, rodeIn: true);
        Check(run.tallies[0].walkedIn == 0 && run.garages[0].hasLoaner, "a passenger didn't walk in, but still gets a loaner");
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

    static void SharedRepairs()
    {
        Console.WriteLine("Run and garage: sharing a repair");
        const int brakes = 1 << (int)RepairPart.Brakes, axle = 1 << (int)RepairPart.Axle;
        TeamRun Broken()
        {
            var r = NewRun(3);
            r.garages[1].damage.brakeFade = 1f; // $80
            r.garages[1].damage.axleBend = -1f; // $120
            return r;
        }
        int Money(TeamRun r, int id) => r.state.FindPlayer(id).wallet.balance;
        GarageResult Pledge(TeamRun r, int who, int amount, int parts = 0) => Ask(r, who, RunRequestKind.PledgeRepair, amount, parts, target: 1);

        var run = Broken();
        Check(Pledge(run, 0, 50) == GarageResult.Ok && run.MissingFrom(run.FindRepair(1)) == 150 && Money(run, 0) == 300 && run.garages[1].damage.brakeFade == 1f,
            "a pledge costs nothing until the bill is covered");
        Check(Pledge(run, 0, 60) == GarageResult.Ok && run.FindRepair(1).Pledged == 60, "a new pledge replaces the player's old one");
        Pledge(run, 1, 100);
        string was = Save(run);
        Check(Pledge(run, 2, 50, brakes) == GarageResult.InvalidRequest && Save(run) == was, "the parts can't be changed under someone who has pledged");
        Check(Pledge(run, 2, -5) != GarageResult.Ok && Ask(run, 2, RunRequestKind.PledgeRepair, 0, target: 1) != GarageResult.Ok
              && Ask(run, 2, RunRequestKind.PledgeRepair, 10, target: 9) != GarageResult.Ok && Save(run) == was, "bad pledges change nothing");
        Check(Pledge(run, 2, 250) == GarageResult.Ok && run.repairs.Count == 0 && run.garages[1].damage.brakeFade == 0f && run.garages[1].damage.axleBend == 0f,
            "covering the bill does the repair");
        Check(Money(run, 0) == 240 && Money(run, 1) == 200 && Money(run, 2) == 260, "everyone pays their pledge, and the last one only what was missing");

        run = Broken();
        Pledge(run, 0, 50);
        Check(Pledge(run, 0, 0) == GarageResult.Ok && run.repairs.Count == 0, "backing out ends a repair nobody else is in on");
        Pledge(run, 0, 50);
        run.TryDisconnect(0);
        Check(run.repairs.Count == 0, "someone who leaves takes their pledge with them");

        run = Broken();
        Pledge(run, 0, 150);
        Ask(run, 0, RunRequestKind.Buy, (int)ModKind.RollCage);
        Check(Money(run, 0) == 80 && run.repairs.Count == 0, "spending the money elsewhere drops the pledge");

        run = Broken();
        run.garages[2].damage.axleBend = 1f;
        run.state.FindPlayer(0).wallet = new Wallet(100);
        Pledge(run, 0, 70);
        Check(Ask(run, 0, RunRequestKind.PledgeRepair, 70, target: 2) == GarageResult.CannotAfford, "the same money can't be promised twice");

        run = Broken();
        Pledge(run, 0, 90);
        Check(Ask(run, 2, RunRequestKind.Repair, axle, target: 1) == GarageResult.Ok && run.repairs.Count == 0
              && run.garages[1].damage.brakeFade == 0f && Money(run, 0) == 220 && Money(run, 2) == 180, "if someone pays for part of it, the pledges may cover the rest");

        run = Broken();
        Pledge(run, 0, 50);
        run.TryStartMountain(DriveTimes);
        Check(run.repairs.Count == 0, "driving off calls the repair off");

        run = OnFirstStage(2);
        run.TryTotalCar(0);
        FinishMountain(run);
        run.garages[0].damage.axleBend = 1f;
        foreach (var p in run.state.players) p.wallet = new Wallet(1000);
        Ask(run, 1, RunRequestKind.PledgeRepair, 200, target: 0);
        Ask(run, 0, RunRequestKind.PledgeRepair, 1000, target: 0);
        Check(!run.garages[0].hasLoaner && InStep(run) && Money(run, 1) == 800, "a shared repair returns the loaner too");
    }

    static void LeftBehind()
    {
        Console.WriteLine("Run and garage: walking in without the car");
        var run = OnFirstStage();
        run.garages[0].damage.brakeFade = 0.5f;
        Check(run.TryArrive(0, leftCarBehind: true) && run.garages[0].hasLoaner && InStep(run) && !run.garages[0].damage.totalled && run.garages[0].damage.brakeFade == 0.5f,
            "leaving a working car behind gets a loaner, and the car isn't totalled");
        run.TryArrive(1);
        run.TryLeaveCamp();
        Check(run.TryArrive(0, leftCarBehind: true) && run.loanersIssued == 2 && InStep(run), "leaving a loaner behind gets another");
        run = OnFirstStage();
        run.TryTotalCar(0);
        run.TryArrive(0, leftCarBehind: true);
        Check(run.loanersIssued == 1 && InStep(run), "a wreck's driver still gets only one");

        var config = new GarageConfig();
        Check(GarageRules.HitTotals(config, 25f, 1f) && !GarageRules.HitTotals(config, 16f, 1f) && !GarageRules.HitTotals(config, 25f, 0.5f) && !GarageRules.HitTotals(config, float.NaN, 1f),
            "only a huge hit totals a car, and a roll cage saves it");
        Check(!GarageRules.WheelLossTotals(config, 1) && GarageRules.WheelLossTotals(config, 2), "a car can limp on three wheels, but not two");
    }

    static void Carriers()
    {
        Console.WriteLine("Run and garage: who has the cargo");
        var run = NewRun();
        run.TryStartMountain(DriveTimes);
        var items = run.state.board.Where(c => !c.Type.twoCar).Take(2).ToArray();
        Check(Ask(run, 0, RunRequestKind.TakeCargo, items[0].id) == GarageResult.Ok && items[0].carrierId == 0, "a player takes cargo from the board");
        Check(Ask(run, 1, RunRequestKind.TakeCargo, items[0].id) == GarageResult.InvalidRequest, "nobody else can take it as well");
        var log = new CargoItem { id = 900, typeId = "log", destinationStop = 1 };
        run.state.board.Add(log);
        run.TryDisconnect(1);
        Check(Ask(run, 0, RunRequestKind.TakeCargo, 900) == GarageResult.NeedsTwoCars && run.state.board.Contains(log), "nobody can take two-car cargo on their own");
        run.TryConnect(1);
        Check(Ask(run, 0, RunRequestKind.TakeCargo, 900) == GarageResult.Ok && run.state.FindCargo(900) == log, "but with two players it can be taken");
        run.TrySetCarriers(900, CargoItem.Nobody, CargoItem.Nobody);
        Ask(run, 1, RunRequestKind.TakeCargo, items[1].id);
        Check(run.TrySetCarrier(items[0].id, 1) && items[0].carrierId == 1, "cargo can go straight from one player to another");
        run.TryLeaveCamp();
        run.TryTotalCar(1);
        Check(items.All(c => c.carrierId == CargoItem.Nobody), "a wreck drops everything");
        Check(run.TrySetCarrier(items[0].id, 1) && !run.TrySetCarrier(items[1].id, 1) && items[1].carrierId == CargoItem.Nobody, "and its driver can only carry one item on");
        Check(!run.TrySetCarrier(12345, 0) && run.TrySetCarrier(items[0].id, 1), "unknown cargo is refused, and no change is fine");
        while (!run.state.AtFinalStop) { ArriveAll(run); run.TryLeaveCamp(); }
        var late = new CargoItem { id = 901, typeId = "crate", value = 200, destinationStop = 3 };
        run.state.cargo.Add(late);
        ArriveAll(run);
        Check(run.state.phase == RunPhase.QuotaCheck && run.TrySetCarrier(901, 0) && run.state.TryDeliver(0, 901), "cargo dropped at the base can still be picked up and handed in");
    }

    static void TwoCars()
    {
        Console.WriteLine("Run and garage: cargo between two cars");
        const int nobody = CargoItem.Nobody;
        var run = OnFirstStage(3);
        var log = new CargoItem { id = 900, typeId = "log", value = 401, destinationStop = 1 };
        run.state.cargo.Add(log);
        run.state.cargo.Add(new CargoItem { id = 901, typeId = "crate", destinationStop = 1 });
        bool On(int a, int b) => log.carrierId == a && log.partnerId == b;
        Check(run.TrySetCarriers(900, nobody, 1) && On(1, nobody), "one end is strapped on");
        Check(run.TrySetCarriers(900, 0, 1) && On(1, 0), "then the other, and the first stays the carrier");
        Check(run.TrySetCarriers(900, 1, 0) && run.TrySetCarriers(900, 0, 1) && On(1, 0), "whichever way round it is told");
        Check(run.TrySetCarriers(900, 0, 0) && On(0, nobody), "both ends on one car is one car");
        run.TrySetCarriers(900, 0, 1);
        run.TryDisconnect(1);
        Check(On(nobody, nobody), "it comes off both if one of them leaves");
        Check(run.TrySetCarriers(900, 0, nobody) && On(0, nobody), "and the other can drag it on");
        run.TryConnect(1);
        run.TryTotalCar(1);
        Check(!run.TrySetCarriers(900, 0, 1) && log.partnerId == nobody, "a wreck can't hold up its end");
        Check(!run.TrySetCarriers(901, 0, 2) && !run.TrySetCarriers(12345, 0, 2), "a crate or nothing at all can't be shared");
        run.TryArrive(0);
        run.TrySetCarriers(900, 0, nobody);
        Check(!run.state.TryDeliver(0, 900) && run.state.cargo.Contains(log) && run.state.ledger.deliveries.Count == 0, "one car alone can't hand it in");
        ArriveAll(run);
        run.TrySetCarriers(900, 0, 2);
        Check(run.state.TryDeliver(0, 900) && !run.state.TryDeliver(2, 900) && run.state.ledger.DeliveredBy(0) == 201 && run.state.ledger.DeliveredBy(2) == 200,
            "two can, once, and share the money");
    }

    static void Salvage()
    {
        Console.WriteLine("Run and garage: salvage");
        var run = OnFirstStage(3);
        var ann = run.garages[0]; var bob = run.garages[1];
        ann.fitted.Add(new ModInstance { id = 7, kind = ModKind.Winch });
        Check(!run.TryStrip(1, 0), "a working car can't be stripped");
        ann.damage.wheelDetached[0] = true;
        run.TryTotalCar(0);
        Check(run.NextOnWreck(1, 0, out var first) && first.modId == 7 && run.TryStrip(1, 0) && ann.fitted.Count == 0 && bob.shed.Single().scavenged, "a wreck gives up its mod first");
        Check(run.TryStrip(1, 0) && run.TryStrip(1, 0) && bob.spares[0] == 2 && ann.damage.wheelDetached.Count(w => w) == 3, "then its wheels, as many as they can carry");
        Check(run.TryStrip(1, 0) && run.TryStrip(1, 0) && bob.spares[1] == 2 && ann.damage.tornPanels == 3, "then its doors");
        string was = Save(run);
        Check(!run.TryStrip(1, 0) && !run.TryTakeSpare(1, SparePart.Wheel) && Save(run) == was, "and then their hands are full");
        Check(run.TryStrip(2, 0) && !run.NextOnWreck(2, 0, out _) && ann.damage.wheelDetached.All(w => w), "someone else can have the last wheel");
        Check(!run.CanFitSpare(1, out _), "a whole car needs no spares");
        bob.damage.wheelDetached[2] = true;
        bob.damage.tornPanels = bob.damage.loosePanels = 2;
        bob.damage.doorLoose = 0.2f;
        Check(run.TryFitSpare(1) && !bob.damage.wheelDetached[2] && bob.damage.wheelLoose[2] > 0f && bob.spares[0] == 1, "a spare wheel goes on, loose");
        Check(run.TryFitSpare(1) && bob.damage.tornPanels == 0 && bob.damage.loosePanels == 2 && bob.spares[1] == 1 && !run.TryFitSpare(1), "and then a door");
        Check(!run.TryFitSpare(0) && !run.TryFitSpare(9) && !run.TryTakeSpare(9, SparePart.Wheel), "nothing for a wreck or a stranger");

        ArriveAll(run);
        Check(!run.TryStrip(1, 0), "a wreck is out of reach once its driver has a loaner");
        Check(Ask(run, 1, RunRequestKind.GiveSpare, 0, target: 0) == GarageResult.Ok && ann.spares[0] == 1 && bob.spares[0] == 0, "spares can be handed over at a camp");
        was = Save(run);
        Check(Ask(run, 1, RunRequestKind.GiveSpare, 0, target: 0) != GarageResult.Ok && Ask(run, 1, RunRequestKind.GiveSpare, 9, target: 0) != GarageResult.Ok
              && Ask(run, 0, RunRequestKind.GiveSpare, 0, target: 0) != GarageResult.Ok && Save(run) == was, "but not one they don't have, or to themselves");
        run.TryLeaveCamp();
        run.TryTotalCar(0);
        var cat = run.garages[2];
        cat.spares[0] = 0;
        while (run.TryStrip(2, 0)) { }
        Check(ann.hasLoaner && cat.spares[0] == 2 && cat.spares[1] == 0, "a loaner gives up its wheels, but has no doors");

        run = OnFirstStage();
        run.garages[0].fitted.Add(new ModInstance { id = 8, kind = ModKind.CargoRack });
        run.rules.LoseMod(run.garages[0], ModKind.CargoRack);
        Check(run.TryScavengeMod(1, 8) && !run.TryScavengeMod(0, 8) && run.garage.lostMods.Count == 0, "a mod that broke off goes to whoever picks it up, once");
        run.garages[0].fitted.Add(new ModInstance { id = 9, kind = ModKind.Winch });
        run.rules.LoseMod(run.garages[0], 9);
        Check(run.rules.ForgetLostMod(9) && !run.rules.ForgetLostMod(9) && !run.TryScavengeMod(1, 9), "one that was cleared away is gone");
        run.garages[1].spares[0] = 1;
        run.TryArrive(1);
        run.garages[1].damage.wheelDetached[3] = true;
        Ask(run, 1, RunRequestKind.PledgeRepair, 1, 1 << (int)RepairPart.WheelRR, target: 1);
        int money = run.state.FindPlayer(1).wallet.balance;
        Check(run.repairs.Count == 1 && run.TryFitSpare(1) && run.state.FindPlayer(1).wallet.balance >= money - 1, "fitting a spare at a camp cheapens the repair");
    }

    static void News()
    {
        Console.WriteLine("Run and garage: news");
        var run = OnFirstStage();
        var watcher = new RunWatcher();
        TeamRun Copy() => RunCodec.Read(RunCodec.Write(run));
        run.TryArrive(1);
        watcher.Look(Copy());
        Check(!watcher.PhaseChanged && watcher.Arrived.Count == 0, "joining a run isn't news");
        run.TryTotalCar(0);
        watcher.Look(Copy());
        Check(watcher.Totalled.SequenceEqual(new[] { 0 }) && !watcher.PhaseChanged, "a totalled car is");
        run.state.cargo.Add(new CargoItem { id = 50, typeId = "crate", value = 200, destinationStop = 1, carrierId = 1 });
        run.state.TryDeliver(1, 50);
        run.TryArrive(0);
        watcher.Look(Copy());
        Check(watcher.PhaseChanged && watcher.Arrived.SequenceEqual(new[] { 0 }) && watcher.Totalled.Count == 0
              && watcher.Delivered.Count == 1 && watcher.Delivered[0].amount == 200, "so are an arrival, a delivery and a new phase");
        watcher.Look(Copy());
        Check(!watcher.PhaseChanged && watcher.Arrived.Count == 0 && watcher.Delivered.Count == 0, "but only once");
        FinishMountain(run);
        watcher.Look(Copy());
        Check(watcher.PhaseChanged && watcher.Delivered.Count == 0, "old deliveries aren't news back at the garage");
        run.TryStartMountain(DriveTimes);
        watcher.Look(Copy());
        run.state.TryTakeFromBoard(0, run.state.board[0].id);
        run.state.cargo[0].destinationStop = 0;
        run.state.TryDeliver(0, run.state.cargo[0].id);
        watcher.Look(Copy());
        Check(watcher.Delivered.Count == 1, "and the first one on a new mountain is");
        watcher.Look(null);
        watcher.Look(NewRun());
        Check(!watcher.PhaseChanged && watcher.Totalled.Count == 0, "a new run starts afresh");
    }

    static void Awards()
    {
        Console.WriteLine("Run and garage: awards");
        Award Find(TeamRun r, AwardKind kind) => RunAwards.For(r).Find(a => a.kind == kind);
        bool Won(TeamRun r, AwardKind kind, int amount, params int[] who) => Find(r, kind) is Award a && a.amount == amount && a.playerIds.SequenceEqual(who);
        void Deliver(TeamRun r, int player, int value)
        {
            r.state.cargo.Add(new CargoItem { id = 700, typeId = "crate", value = value, destinationStop = r.state.stop, carrierId = player });
            Check(r.state.TryDeliver(player, 700), "(delivered)");
        }

        Check(RunAwards.For(NewRun()).Count == 0, "nobody gets an award for nothing");
        var run = OnFirstStage(3);
        run.TryArrive(2);
        Deliver(run, 2, 300);
        run.TryTotalCar(0);
        run.TryArrive(0);
        run.TryArrive(1, leftCarBehind: true);
        Check(Won(run, AwardKind.LeadFoot, 1, 2), "the first to a stop has a lead foot");
        Check(Won(run, AwardKind.WorstDriver, 1, 0), "wrecking a car makes the worst driver");
        Check(Won(run, AwardKind.Hiker, 1, 0, 1), "walking in counts with or without a wreck, and a tie is shared");
        Check(Find(run, AwardKind.MostValuableDriver) == null, "deliveries count once the mountain is over");
        FinishMountain(run);
        Check(Won(run, AwardKind.MostValuableDriver, 300, 2), "and only once");

        foreach (var p in run.state.players) p.wallet = new Wallet(1000);
        run.garages[2].damage.brakeFade = 1f; // $80
        Ask(run, 2, RunRequestKind.PledgeRepair, 30, target: 2);
        Ask(run, 1, RunRequestKind.PledgeRepair, 50, target: 2);
        Check(Won(run, AwardKind.SoftTouch, 50, 1), "paying for someone else's repair is a soft touch, and for your own isn't");
        run.TryStartMountain(DriveTimes);
        run.TryLeaveCamp();
        run.TryArrive(1);
        Deliver(run, 1, 500);
        run.TryDisconnect(1);
        run.TryTotalCar(0);
        run.TryTotalCar(2);
        Check(run.state.phase == RunPhase.Fired && Won(run, AwardKind.MostValuableDriver, 500, 1), "a run that ends in wrecks still counts its last deliveries");
        Check(Save(RunCodec.Read(RunCodec.Write(run))) == Save(run), "clients get the tallies too");

        run = OnFirstStage(1);
        run.TryArrive(0);
        Check(Find(run, AwardKind.LeadFoot) == null, "nobody races themselves");
        while (run.state.phase != RunPhase.QuotaCheck) { run.TryLeaveCamp(); run.TryArrive(0); }
        Check(Ask(run, 0, RunRequestKind.ChipIn, 100) == GarageResult.Ok && Won(run, AwardKind.SoftTouch, 100, 0), "chipping in helps the crew");
    }

    static void Texts()
    {
        Console.WriteLine("Run and garage: words");
        T[] All<T>() => (T[])Enum.GetValues(typeof(T));
        // Those without a text throw.
        bool Said(System.Collections.Generic.IEnumerable<string> texts) => texts.All(t => t.Length > 0);
        Check(Said(All<RepairPart>().Select(RunText.Part)) && Said(All<LoanerBody>().Select(RunText.Loaner)) && Said(All<Wheelbase>().Select(RunText.About))
              && Said(All<ModKind>().Select(RunText.About)) && Said(All<AwardKind>().Select(RunText.Title))
              && Said(All<AwardKind>().Select(k => RunText.Reason(new Award { kind = k, amount = 3 }))), "every part, loaner, wheelbase, mod and award has its words");
        Check(All<RunRequestKind>().All(k => Said(All<GarageResult>().Where(r => r != GarageResult.Ok).Select(r => RunText.Refusal(k, r)))) && RunText.Refusal(RunRequestKind.Buy, GarageResult.Ok) == "",
            "every refusal says why");
        string vague = RunText.Refusal((RunRequestKind)200, GarageResult.InvalidRequest);
        Check(All<GarageResult>().Where(r => r != GarageResult.Ok && r != GarageResult.InvalidRequest).All(r => RunText.Refusal(RunRequestKind.Buy, r) != vague), "and none falls back on the vague one");
        Check(RunText.Clock(125f) == "2:05" && RunText.Clock(-3f) == "0:00" && RunText.Clock(59.2f) == "1:00" && RunText.Clock(float.PositiveInfinity).Length > 0, "clocks read as minutes and seconds");
        var clock = new RunState(RunMode.Season, 1, new[] { 0 });
        string before = RunText.StageClock(clock);
        clock.TryStartMountain(new[] { 100.0, 100, 100 });
        string atTop = RunText.StageClock(clock);
        clock.TryLeaveCamp();
        clock.Tick(10f);
        string early = RunText.StageClock(clock);
        clock.Tick(clock.StormSeconds);
        string late = RunText.StageClock(clock);
        clock.Tick(clock.StormSecondsToCamp);
        string swept = RunText.StageClock(clock);
        clock.TryArrive(0);
        Check(before == null && atTop == null && early.StartsWith("0:10 (par ") && early.Contains("Storm in ") && late.Contains("caught up") && late.Contains("reaches the camp in") && swept.EndsWith("has reached the camp"),
            "the stage's clock tells how far off the storm is");
        Check(clock.phase == RunPhase.AtCamp && clock.StormReachedCamp && RunText.StageClock(clock) == null, "and says nothing of it once the whole team is in camp, where the sky is clear");
        Check(Said(All<SparePart>().Select(RunText.Spare)) && RunText.Refusal(RunRequestKind.GiveSpare, GarageResult.NoRoomForSpare) != RunText.Refusal(RunRequestKind.Buy, GarageResult.NoRoomForSpare),
            "being out of room for spares says whose");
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
                switch (random.Next(15))
                {
                    case 0: run.TryStartMountain(DriveTimes); break;
                    case 1: run.TryLeaveCamp(); break;
                    case 2: case 3: run.TryArrive(id); break;
                    case 4: run.TryArrive(id, leftCarBehind: true); break;
                    case 5: run.TryTotalCar(id); break;
                    case 6: run.TryDisconnect(id); break;
                    case 7: run.TryConnect(id); break;
                    case 8:
                        if (run.state.phase == RunPhase.QuotaCheck) run.state.ledger.chippedIn = run.state.ledger.quota;
                        run.TrySettle();
                        break;
                    case 9: if (run.state.board.Count > 0) run.state.TryTakeFromBoard(id, run.state.board[0].id); break;
                    case 10: if (g != null) (run.DamageInWorld(id).axleBend, run.DamageInWorld(id).tornPanels) = (0.8f, 1); break;
                    case 11: if (g != null) { run.TryStrip(id, other); run.TryFitSpare(id); } break;
                    case 12: if (run.state.cargo.Count > 0) run.TrySetCarriers(run.state.cargo[0].id, id, other - 1); break;
                    case 13:
                        foreach (var item in run.state.cargo)
                        {
                            item.condition = (float)random.NextDouble();
                            if (item.IsCarriedBy(id) && random.Next(2) == 0) { run.state.TryDeliver(id, item.id); break; }
                            run.state.TryBolt(item.id);
                            if (random.Next(2) == 0) run.state.TryCatch(other, item.id);
                        }
                        break;
                    default:
                        var kind = (RunRequestKind)random.Next(13);
                        if (run.state.phase == RunPhase.Garage && random.Next(2) == 0) kind = RunRequestKind.Repair; // or loaners rarely go back
                        int a = kind == RunRequestKind.Repair ? 0 : random.Next(12);
                        if (kind == RunRequestKind.PledgeRepair) a = random.Next(200);
                        if (kind == RunRequestKind.TakeCargo && run.state.board.Count > 0) a = run.state.board[0].id;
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
        Check(roster.IsHere("ann") && !roster.IsHere("bob") && !roster.IsHere("dan"), "it can tell who still seems to be here");
        Check(roster.IdFor("bob") == 1 && roster.Sit(3, "bob") == 1 && roster.PlayerOf(3) == 1, "they get their id back under a new client id");
        Check(roster.Sit(4, "bob") == 3, "a second copy on the same machine is another player");
        roster.Leave(4);
        Check(roster.Sit(5, "bob") == 3, "and gets its own id back too");

        roster.Ban(1);
        Check(roster.Banned("bob") && roster.IdFor("bob") == PlayerRoster.Nobody, "a banned player is turned away even while their old seat looks taken");
        roster.Leave(3); roster.Leave(5);
        Check(roster.Banned("bob") && roster.Banned("bob/2") && !roster.Banned("ann") && !roster.Banned("dan"), "and afterwards, from any copy on that machine, and nobody else is");
    }
}
