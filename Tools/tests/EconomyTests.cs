// Tests for cargo, the mountain ledger and the run state machine (Assets/Scripts/Rules/Economy).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Downhill.Rules;
using Downhill.Rules.Economy;

static class EconomyTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static bool Throws(Action action)
    {
        try { action(); return false; }
        catch (ArgumentException) { return true; }
    }

    static bool Near(float a, float b) => Math.Abs(a - b) < 0.0001f;

    static CargoItem Item(string type = "crate", int value = 200, float condition = 1f, int carrier = CargoItem.Nobody, int stop = 1, int id = 0) =>
        new CargoItem { id = id, typeId = type, value = value, condition = condition, carrierId = carrier, destinationStop = stop };

    static MountainLedger Ledger(int quota, params (int player, int amount)[] deliveries)
    {
        var ledger = new MountainLedger { quota = quota };
        foreach (var (player, amount) in deliveries) ledger.RecordDelivery(Item(value: amount, carrier: player));
        return ledger;
    }

    static readonly double[] DriveTimes = { 240, 200, 280 };

    static RunState NewRun(int players = 2, RunMode mode = RunMode.Season, EconomyConfig config = null) =>
        new RunState(mode, 42, Enumerable.Range(0, players), config);

    /// <summary>A run on its way to the given stop of the first mountain.</summary>
    static RunState DrivingTo(int stop, int players = 2, RunMode mode = RunMode.Season, EconomyConfig config = null)
    {
        var run = NewRun(players, mode, config);
        run.TryStartMountain(DriveTimes);
        run.TryLeaveCamp();
        while (run.stop < stop) { ArriveAll(run); run.TryLeaveCamp(); }
        return run;
    }

    static void ArriveAll(RunState run)
    {
        foreach (var p in run.players.ToArray()) run.TryArrive(p.id);
    }

    /// <summary>Puts loose cargo of a known kind on the mountain.</summary>
    static CargoItem AddLoose(RunState run, string type = "crate", int value = 200, int stop = 1)
    {
        var item = Item(type, value, stop: stop, id: run.nextCargoId++);
        run.cargo.Add(item);
        return item;
    }

    static string Save(RunState run) => JsonSerializer.Serialize(run, Json);
    static readonly JsonSerializerOptions Json = new JsonSerializerOptions
    {
        IncludeFields = true,
        IgnoreReadOnlyProperties = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public static int Run()
    {
        CargoRules();
        Boards();
        LedgerRules();
        Moving();
        CarsAndLoaners();
        CargoInARun();
        Escorts();
        LiveCargo();
        Disconnects();
        Storm();
        QuotaChecks();
        FullRuns();
        return failures;
    }

    static void CargoRules()
    {
        Console.WriteLine("Cargo");
        Check(Item(condition: 0.7f).Payout == 140, "a $200 crate at 70% pays $140");
        Check(Item(condition: 0f).Payout == 0, "destroyed cargo pays nothing");

        var crate = Item(); var cake = Item("wedding_cake");
        crate.ApplyImpact(0.4f); cake.ApplyImpact(0.4f);
        Check(Near(crate.condition, 0.8f) && Near(cake.condition, 0.4f), "damage is severity times fragility");
        cake.ApplyImpact(5f);
        Check(cake.condition == 0f, "condition stops at zero");
        crate.ApplyImpact(-1f); crate.ApplyImpact(float.NaN);
        Check(Near(crate.condition, 0.8f), "a negative or NaN impact does nothing");
        crate.ApplyImpact(float.PositiveInfinity);
        Check(crate.condition == 0f, "an infinite impact destroys it without making NaN");

        Check(CargoCatalogue.All.Select(t => t.id).Distinct().Count() == CargoCatalogue.All.Count, "cargo ids are unique");
        Check(CargoCatalogue.Get("sofa").twoCar && CargoCatalogue.Get("wedding_cake").longHaul, "the sofa needs two cars and the cake is long-haul");
        Check(Throws(() => CargoCatalogue.Get("nope")), "an unknown cargo type throws");
    }

    static void Boards()
    {
        Console.WriteLine("Cargo board");
        var config = new EconomyConfig();
        List<CargoItem> Board(ulong seed, int stop) => CargoBoard.Generate(new SeededRandom(seed), stop, 10, config);
        string Describe(List<CargoItem> b) => string.Join(",", b.Select(c => $"{c.id}:{c.typeId}:{c.destinationStop}:{c.value}"));

        Check(Describe(Board(5, 0)) == Describe(Board(5, 0)), "the same seed gives the same board");
        Check(Describe(Board(5, 0)) != Describe(Board(6, 0)), "another seed gives another board");
        Check(Board(5, 0).Select(c => c.id).SequenceEqual(Enumerable.Range(10, config.boardSize)), "ids count up from the first id");

        var all = Enumerable.Range(0, 300).SelectMany(s => Enumerable.Range(0, 3).SelectMany(stop => Board((ulong)s, stop).Select(c => (stop, c)))).ToList();
        Check(all.All(x => x.c.Type.longHaul ? x.c.destinationStop >= x.stop + 2 && x.c.destinationStop <= 3 : x.c.destinationStop == x.stop + 1),
            "long-haul skips at least one camp, everything else is for the next stop");
        Check(all.Where(x => x.stop == 2).All(x => !x.c.Type.longHaul), "the last camp has no long-haul");
        Check(all.Any(x => x.stop == 0 && x.c.Type.longHaul && x.c.destinationStop == 2) && all.Any(x => x.stop == 0 && x.c.Type.longHaul && x.c.destinationStop == 3),
            "long-haul from the top can go to camp 2 or the base");
        Check(all.Where(x => x.c.typeId == "wedding_cake" && x.stop == 0).All(x => x.c.value == (x.c.destinationStop == 2 ? 687 : 825)), "going further pays more");
        Check(Enumerable.Range(0, 300).All(s => { var t = Board((ulong)s, 2)[0].Type; return !t.twoCar && !t.longHaul; }), "one offer always suits a single car");
        Check(Throws(() => Board(1, 3)), "the base has no board");
    }

    static void LedgerRules()
    {
        Console.WriteLine("Mountain ledger");
        var config = new EconomyConfig { fullCrewPercent = 150 };
        var ledger = Ledger(500, (0, 300), (1, 100));
        ledger.timeBonus = 100;
        var s = ledger.Settle(new[] { 0, 1 }, config);
        Check(s.teamTotal == 500 && s.quotaMet && s.surplus == 0, "exactly the quota is enough, and leaves nothing to split");
        ledger.fullCrew = true;
        s = ledger.Settle(new[] { 0, 1 }, config);
        Check(s.teamTotal == 750 && s.surplus == 250, "the full crew multiplies the total, then the quota comes off");
        Check(s.pay[0].paid == 188 && s.pay[1].paid == 62, "the rest is split 3 to 1, and the tied odd dollar goes to the first player");
        ledger.quota = 751;
        s = ledger.Settle(new[] { 0, 1 }, config);
        Check(!s.quotaMet && s.surplus == 0 && s.pay.All(p => p.paid == 0), "a dollar short is a miss and pays nobody");

        var bonusOnly = new MountainLedger { quota = 100, timeBonus = 300 };
        Check(bonusOnly.Settle(new[] { 0, 1, 2 }, config).pay.Select(p => p.paid).SequenceEqual(new[] { 67, 67, 66 }), "with nothing delivered it splits evenly");
        s = Ledger(0, (0, 100)).Settle(new[] { 0, 1 }, config);
        Check(s.pay[0].paid == 100 && s.pay[1].paid == 0, "someone who delivered nothing gets nothing when others did");

        var sofa = Item("sofa", 451, carrier: 0); sofa.partnerId = 1;
        ledger = new MountainLedger(); ledger.RecordDelivery(sofa);
        Check(ledger.DeliveredBy(0) == 226 && ledger.DeliveredBy(1) == 225 && ledger.CargoTotal == 451, "a two-car item splits the credit and adds up");

        var random = new SeededRandom(3);
        bool exact = true, fair = true;
        for (int i = 0; i < 5000; i++)
        {
            var weights = Enumerable.Range(0, random.Range(1, 5)).Select(_ => random.Range(0, 2000)).ToArray();
            int amount = random.Range(0, 5000);
            var parts = MountainLedger.Split(amount, weights);
            long sum = weights.Sum();
            exact &= parts.Sum() == amount && parts.All(p => p >= 0);
            if (sum > 0) fair &= !parts.Where((p, k) => Math.Abs(p - (double)amount * weights[k] / sum) >= 1).Any();
        }
        Check(exact, "random splits always add up exactly");
        Check(fair, "nobody is a whole dollar off their true share");
        Check(MountainLedger.Split(int.MaxValue, new[] { int.MaxValue, int.MaxValue, int.MaxValue }).Sum(p => (long)p) == int.MaxValue, "huge splits don't overflow");
        Check(Ledger(0, (0, int.MaxValue), (1, int.MaxValue)).TeamTotal(config) == int.MaxValue, "a huge total doesn't overflow");
    }

    static void Moving()
    {
        Console.WriteLine("Moving down the mountain");
        Check(Throws(() => new RunState(RunMode.Season, 1, new int[0])), "a run needs a player");
        Check(Throws(() => new RunState(RunMode.Season, 1, new[] { 0, 0 })), "repeated players are refused");
        Check(Throws(() => NewRun(5)), "too many players are refused");

        var run = NewRun();
        Check(run.phase == RunPhase.Garage && run.players.All(p => p.wallet.balance == 300), "starts at the garage with starting money");
        Check(!run.TryLeaveCamp() && !run.TryArrive(0) && !run.TryTotalCar(0) && !run.TrySettle(out _), "driving calls are refused at the garage");
        Check(run.TryStartMountain(DriveTimes) && run.phase == RunPhase.AtCamp && run.stop == 0 && run.board.Count == 6, "the mountain starts at the top with a board");
        Check(!run.TryStartMountain(DriveTimes), "a mountain can't start twice");
        Check(run.TryLeaveCamp() && run.phase == RunPhase.Driving && run.stop == 1 && run.board.Count == 0, "leaving clears the board");
        Check(run.TryArrive(0) && run.phase == RunPhase.Driving && !run.TryLeaveCamp(), "the team can't leave while someone is out");
        Check(!run.TryArrive(0) && !run.TryArrive(99), "arriving twice, or as a stranger, is refused");
        Check(run.board.Count == 6, "the first player in can see the board");
        var ids = run.board.Select(c => c.id).ToArray();
        Check(run.TryArrive(1) && run.phase == RunPhase.AtCamp && run.board.Select(c => c.id).SequenceEqual(ids), "the last one in opens the way on, with the same board");
        Check(!run.TryFinishWithoutStragglers(), "a camp can't be closed on stragglers");

        run = DrivingTo(1);
        run.Tick(209f); ArriveAll(run);
        Check(run.ledger.timeBonus == 100, "a stage under par pays the time bonus");
        run.TryLeaveCamp(); run.TryArrive(0); run.Tick(240f); run.TryArrive(1);
        Check(run.ledger.timeBonus == 100, "exactly par isn't under par, and the last player in sets the time");
        Check(Throws(() => run.Tick(-1f)) && Throws(() => run.Tick(float.NaN)), "a bad tick throws");
    }

    static void CarsAndLoaners()
    {
        Console.WriteLine("Totalled cars and loaners");
        var run = DrivingTo(1);
        Check(run.TryTotalCar(0) && run.phase == RunPhase.Driving && run.FindPlayer(0).ride == Ride.OnFoot, "a wrecked driver walks and the run goes on");
        Check(!run.TryTotalCar(0), "a walker has no car to wreck");
        ArriveAll(run);
        Check(run.FindPlayer(0).ride == Ride.Loaner && run.FindPlayer(1).ride == Ride.OwnCar, "walking into camp gets a loaner");
        Check(!run.TryReturnLoaner(0), "a loaner can't be returned at a camp");
        Check(run.TryTakeLoaner(1) && !run.TryTakeLoaner(1), "a player can choose a loaner, once");
        run.TryLeaveCamp();
        Check(!run.TryTakeLoaner(0), "no loaners out on the mountain");
        run.TryTotalCar(0);
        Check(run.TryTotalCar(1) && run.phase == RunPhase.Fired && run.firedReason == FiredReason.AllCarsTotalled, "all cars wrecked ends the run, loaners included");
        Check(!run.TryArrive(0) && !run.TryConnect(5) && !run.TryStartMountain(DriveTimes) && !run.TryAwardStyle(0, StyleMove.BigAir), "nothing works once the run is over");

        run = DrivingTo(1);
        run.TryTotalCar(0); run.TryArrive(0);
        Check(!run.TryTotalCar(0), "a car parked at camp can't be wrecked");
        Check(run.TryTotalCar(1) && run.phase == RunPhase.Driving, "a teammate with a loaner at camp keeps the run alive");

        run = DrivingTo(3, config: new EconomyConfig { firstQuota = 0 });
        run.TryTotalCar(0); ArriveAll(run);
        Check(run.ledger.fullCrew, "walking to the base still counts for the full crew");
        run.TrySettle(out _);
        Check(run.TryReturnLoaner(0) && run.FindPlayer(0).ride == Ride.OwnCar && !run.TryReturnLoaner(0), "the loaner goes back at the garage, once");
        Check(NewRun(1) is RunState solo && solo.TryStartMountain(DriveTimes) && solo.TryLeaveCamp() && solo.TryTotalCar(0) && solo.IsOver, "a solo wreck ends the run");
    }

    static void CargoInARun()
    {
        Console.WriteLine("Cargo in a run");
        var run = NewRun(3);
        run.TryStartMountain(DriveTimes);
        var first = run.board[0];
        Check(run.TryTakeFromBoard(0, first.id) && !run.TryTakeFromBoard(1, first.id) && run.board.Count == 5, "only one player can take an offer");
        Check(!run.TryTakeFromBoard(99, run.board[0].id), "a stranger can't take cargo");
        Check(!run.TryDeliver(0, first.id), "cargo can't be handed in where it came from");
        int balance = run.FindPlayer(0).wallet.balance;
        run.TryLeaveCamp();
        Check(!run.TryDeliver(0, first.id), "nor before arriving");
        run.TryArrive(0);
        Check(!run.TryDeliver(1, first.id), "nor by someone who isn't carrying it");
        Check(run.TryDeliver(0, first.id) && run.ledger.DeliveredBy(0) == first.value, "it is credited to the carrier at its stop");
        Check(!run.TryDeliver(0, first.id), "it can't be delivered twice");
        Check(run.FindPlayer(0).wallet.balance == balance, "cargo pays the team, not the wallet");

        run = DrivingTo(1);
        var cake = AddLoose(run, "wedding_cake", 600, stop: 2);
        run.TryPickUp(0, cake.id); ArriveAll(run);
        Check(!run.TryDeliver(0, cake.id) && run.ledger.CargoTotal == 0, "long-haul pays nothing at a camp it passes");
        run.TryLeaveCamp(); ArriveAll(run);
        Check(run.TryDeliver(0, cake.id) && run.ledger.CargoTotal == 600, "and pays when it arrives");

        run = DrivingTo(1);
        var a = AddLoose(run); var b = AddLoose(run); var log = AddLoose(run, "log");
        run.TryPickUp(0, a.id); run.TryPickUp(0, b.id);
        Check(!run.TryPickUp(1, a.id), "carried cargo can't be snatched");
        run.TryTotalCar(0);
        Check(a.carrierId == CargoItem.Nobody && b.carrierId == CargoItem.Nobody, "a wreck drops its cargo");
        Check(!run.TryPickUp(0, log.id), "a two-car item can't be carried on foot");
        Check(run.TryPickUp(0, a.id) && !run.TryPickUp(0, b.id), "a walker carries one item");
        Check(run.TryPickUp(1, b.id), "a teammate can recover the rest");
        ArriveAll(run);
        Check(run.TryDeliver(0, a.id) && run.ledger.DeliveredBy(0) == 200, "hand-carried cargo pays the carrier in full");

        run = DrivingTo(1, 3);
        log = AddLoose(run, "log", 400); var crate = AddLoose(run);
        Check(!run.TryJoinTwoCarCargo(1, log.id), "there is nothing to join until someone carries it");
        run.TryPickUp(0, log.id); run.TryPickUp(0, crate.id);
        Check(!run.TryJoinTwoCarCargo(0, log.id) && !run.TryJoinTwoCarCargo(1, crate.id), "no joining yourself, or a one-car item");
        Check(run.TryJoinTwoCarCargo(1, log.id) && !run.TryJoinTwoCarCargo(2, log.id), "one partner only");
        run.TryTotalCar(1);
        Check(log.carrierId == CargoItem.Nobody && log.partnerId == CargoItem.Nobody && crate.carrierId == 0, "a partner's wreck drops the shared item only");
        run.TryPickUp(0, log.id); run.TryJoinTwoCarCargo(2, log.id);
        run.TryDrop(0, crate.id);
        ArriveAll(run);
        run.TryDeliver(0, log.id);
        Check(run.ledger.DeliveredBy(0) == 200 && run.ledger.DeliveredBy(2) == 200, "partners share the credit");
        run.TryLeaveCamp();
        Check(run.FindCargo(crate.id) == null, "cargo nobody carries is lost when the team moves on");

        balance = run.FindPlayer(0).wallet.balance;
        int total = run.ledger.TeamTotal(run.config);
        Check(run.TryAwardStyle(0, StyleMove.Rescue) && run.FindPlayer(0).wallet.balance == balance + 25 && run.ledger.TeamTotal(run.config) == total,
            "a style bonus goes to the wallet and not the quota");
    }

    /// <summary>A run on its first stage, with player 0 carrying this for the first camp.</summary>
    static (RunState run, CargoItem item) Carrying(string type, int players = 3)
    {
        var run = new RunState();
        for (int i = 0; i < players; i++) run.TryConnect(i);
        run.TryStartMountain(new[] { 60.0, 60.0, 60.0 });
        var item = new CargoItem { id = 500, typeId = type, value = 300, destinationStop = 1 };
        run.board.Add(item);
        run.TryTakeFromBoard(0, 500);
        run.TryLeaveCamp();
        return (run, item);
    }

    static void Escorts()
    {
        Console.WriteLine("Escort pay");
        int Paid(int players, Func<int, float> metresAt, Action<RunState, int> each = null)
        {
            var (run, item) = Carrying("piano", players);
            for (int t = 0; t < 100; t++)
            {
                each?.Invoke(run, t);
                run.TickEscorts(1f, (a, b) => metresAt(t));
            }
            run.TryArrive(0);
            run.TickEscorts(1000f, (a, b) => 1000f); // it is there, so this doesn't count
            run.TryDeliver(0, 500);
            Check(run.ledger.deliveries.Sum(d => d.amount - d.escort) == 300, "the cargo itself pays the same");
            return run.ledger.EscortTotal;
        }
        Check(Paid(2, t => 30f) == 30, "a teammate close by all the way is worth 10%");
        Check(Paid(2, t => t < 60 ? 30f : 500f) == 30 && Paid(2, t => t < 59 ? 30f : 500f) == 0, "it takes most of the way");
        Check(Paid(2, t => 61f) == 0 && Paid(2, t => float.NaN) == 0, "too far off is no escort");
        Check(Paid(1, t => 0f) == 0, "alone there is none");
        Check(Paid(2, t => 5f, (run, t) => { if (t == 10) run.TryArrive(1); }) == 0, "someone waiting in camp escorts nobody");
        Check(Paid(2, t => 5f, (run, t) => { if (t == 10) run.TryDisconnect(1); }) == 0, "nor does someone who has left");
        Check(Paid(2, t => 5f, (run, t) => { if (t == 10) run.TryDrop(0, 500); if (t == 80) run.TryPickUp(0, 500); }) == 0, "nor does lying in a ditch count as an escort");

        var (shared, sofa) = Carrying("sofa", 2);
        shared.TryJoinTwoCarCargo(1, 500);
        shared.TickEscorts(10f, (a, b) => 1f);
        Check(sofa.escortSeconds == 0f && shared.EscortOf(sofa, (a, b) => 1f) == CargoItem.Nobody, "the other half of the sofa isn't its escort");

        var ledger = new MountainLedger();
        ledger.RecordDelivery(new CargoItem { value = 301, carrierId = 0, partnerId = 1 }, 31);
        Check(ledger.CargoTotal == 332 && ledger.EscortTotal == 31 && ledger.Settle(new[] { 0, 1 }, new EconomyConfig()).escortPay == 31, "escort pay is split and counted with the cargo");
    }

    static void LiveCargo()
    {
        Console.WriteLine("Live cargo");
        var (run, pig) = Carrying("pig");
        pig.condition = 0.6f;
        Check(!run.TryBolt(500) && pig.carrierId == 0, "a battered crate holds");
        pig.condition = 0.1f;
        Check(run.TryBolt(500) && pig.onTheRun && pig.carrierId == CargoItem.Nobody && pig.condition == 0.5f, "a broken one doesn't, and the crate took the worst of it");
        Check(!run.TryBolt(500) && !run.TryPickUp(1, 500) && !run.TryDeliver(0, 500), "loose, it can't bolt again, be picked up or be handed in");
        Check(!run.TryCatch(9, 500) && pig.onTheRun && run.TryCatch(1, 500) && !pig.onTheRun && pig.carrierId == 1, "but a teammate can catch it");
        Check(!run.TryCatch(2, 500) && run.cargo.Count(c => c.id == 500) == 1, "only once, and there is still only one");
        pig.condition = 0.2f;
        Check(!run.TryBolt(500), "it has no crate left to break");
        pig.condition = 0.5f;
        run.TryArrive(1);
        Check(run.TryDeliver(1, 500) && !run.TryDeliver(1, 500) && run.ledger.CargoTotal == 105, "it pays once, and less than it would have");

        (run, pig) = Carrying("pig");
        pig.condition = 0.4f;
        run.TryBolt(500);
        run.TryTotalCar(1);
        run.cargo.Add(new CargoItem { id = 501, typeId = "crate", value = 100, destinationStop = 2, carrierId = 1 });
        Check(!run.TryCatch(1, 500) && pig.onTheRun, "arms that are full can't catch it");
        ArriveAll(run);
        Check(run.phase == RunPhase.AtCamp && run.TryLeaveCamp() && run.FindCargo(500) == null, "the team can leave without it, and it is gone");

        (run, pig) = Carrying("crate");
        pig.condition = 0.1f;
        Check(!run.TryBolt(500), "nothing else runs off");
    }

    static void Newcomers()
    {
        var run = DrivingTo(1, 3);
        Check(!run.TryConnect(-1) && run.TryConnect(7) && !run.TryConnect(8), "a new player can join on the mountain, up to the cap");
        var late = run.FindPlayer(7);
        Check(late.ride == Ride.OnFoot && !late.arrived && late.newcomer && late.wallet.balance == run.config.lateJoinerMoney, "on foot, with no money for turning up");
        Check(!run.TryTotalCar(7), "they have no car to total");
        var crate = AddLoose(run);
        Check(run.TryPickUp(7, crate.id), "they can carry something");
        run.TryArrive(0); run.TryArrive(1);
        Check(run.phase == RunPhase.Driving, "the crew who set off are still waited for");
        run.TryArrive(2);
        Check(run.phase == RunPhase.AtCamp && run.ledger.timeBonus == run.config.stageTimeBonus, "but nobody waits for a newcomer, or loses the time bonus");
        Check(late.arrived && !late.newcomer && late.ride == Ride.Loaner && crate.carrierId == CargoItem.Nobody, "who is brought to the camp for a loaner, without the cargo");
        run.TryLeaveCamp();
        run.TryArrive(0); run.TryArrive(1); run.TryArrive(2);
        Check(run.phase == RunPhase.Driving && run.TryArrive(7) && run.phase == RunPhase.AtCamp, "from the next stage they are crew like the rest");

        run = DrivingTo(3, 2);
        run.TryConnect(7);
        run.TryArrive(0); run.TryArrive(1);
        Check(run.phase == RunPhase.QuotaCheck && run.ledger.fullCrew, "joining the last stage doesn't cost the full crew bonus");
        int before = run.players.Sum(p => p.wallet.balance);
        for (int id = 20; id < 40; id++) { run.TryConnect(id); run.TryDisconnect(id); }
        Check(run.players.Sum(p => p.wallet.balance) == before + 20 * run.config.lateJoinerMoney && before == 2 * run.config.startingMoney, "coming back as someone new makes no money");

        run = DrivingTo(1);
        run.TryConnect(7);
        run.TryTotalCar(0);
        Check(run.TryTotalCar(1) && run.phase == RunPhase.Fired, "with every car wrecked the run is over, newcomer or not");
        run = DrivingTo(1);
        run.TryConnect(7);
        run.TryArrive(7);
        Check(!run.FindPlayer(7).newcomer && run.phase == RunPhase.Driving && run.FindPlayer(7).ride == Ride.Loaner, "a newcomer can get there first");
        run = DrivingTo(1);
        run.TryConnect(7);
        run.TryDisconnect(0); run.TryDisconnect(1);
        Check(run.phase == RunPhase.Driving && run.TryArrive(7) && run.phase == RunPhase.AtCamp, "left alone, they have to get down by themselves");

        run = DrivingTo(1);
        run.TryArrive(0); run.TryArrive(1);
        Check(run.TryConnect(7) && run.FindPlayer(7).arrived && run.FindPlayer(7).ride == Ride.Loaner && run.TryLeaveCamp(), "joining at a camp gets a loaner at once");
        run = NewRun(4);
        for (int id = 0; id < 4; id++) { run.TryDisconnect(id); run.TryConnect(10 + id); }
        Check(run.FindPlayer(13).wallet.balance == run.config.lateJoinerMoney && run.FindPlayer(13).ride == Ride.OwnCar, "at the garage, starting money is for one full crew and no more");
    }

    static void Disconnects()
    {
        Console.WriteLine("Disconnects");
        var run = DrivingTo(1, 3);
        var crate = AddLoose(run);
        run.TryPickUp(2, crate.id);
        run.TryArrive(0); run.TryArrive(1);
        Check(run.TryDisconnect(2) && run.phase == RunPhase.AtCamp, "the last straggler dropping out frees the camp");
        Check(crate.carrierId == CargoItem.Nobody, "their cargo is left for teammates");
        Check(!run.TryDisconnect(2) && !run.TryTakeFromBoard(2, run.board[0].id), "a dropped player can't act");
        Check(run.TryConnect(2) && run.FindPlayer(2).arrived && run.TryLeaveCamp(), "rejoining at a camp doesn't block it");
        run.TryDisconnect(1); run.TryArrive(0);
        Check(run.phase == RunPhase.Driving, "the team still waits for connected players");
        Check(run.TryConnect(1) && !run.FindPlayer(1).arrived, "rejoining mid-stage means driving the rest");
        run.TryArrive(1); run.TryArrive(2);
        Check(run.phase == RunPhase.AtCamp, "and the stage finishes once they are in");

        Newcomers();

        run = DrivingTo(1);
        run.TryTotalCar(0);
        Check(run.TryDisconnect(1) && run.phase == RunPhase.Driving, "losing the only driver with a car doesn't end the run");
        Check(run.TryArrive(0) && run.phase == RunPhase.AtCamp, "the walker can still get down and carry on");

        run = DrivingTo(1);
        run.TryDisconnect(0); run.TryDisconnect(1);
        Check(run.phase == RunPhase.Driving && run.TryConnect(0) && run.TryArrive(0) && run.phase == RunPhase.AtCamp, "an empty stage waits for someone to come back");

        run = NewRun(4);
        run.TryDisconnect(0);
        Check(run.TryConnect(4) && !run.TryConnect(0) && !run.TryConnect(-1), "a new player can take a free seat at the garage, up to the cap");

        run = DrivingTo(3, 2, config: new EconomyConfig { firstQuota = 100 });
        crate = AddLoose(run, value: 500, stop: 3);
        run.TryPickUp(0, crate.id); run.TryArrive(0); run.TryDeliver(0, crate.id); run.TryDisconnect(0);
        run.TryArrive(1);
        run.TrySettle(out var s);
        Check(s.pay.Single(p => p.playerId == 0).paid == s.surplus && run.FindPlayer(0).wallet.balance == 300 + s.surplus, "someone who delivered then dropped is still paid");
    }

    static void Storm()
    {
        Console.WriteLine("Storm");
        var run = NewRun();
        run.TryStartMountain(DriveTimes); run.Tick(9999f);
        Check(!run.StormReachedCamp && !run.StormCaughtDrivers, "no storm while waiting at the top");
        run.TryLeaveCamp();
        run.Tick(329f);
        Check(!run.StormCaughtDrivers && Near(run.StormSecondsToCamp, 91f), "the storm is still behind the drivers");
        run.Tick(1f);
        Check(run.StormCaughtDrivers && !run.StormReachedCamp, "it catches drivers before it reaches the camp");
        ArriveAll(run);
        Check(!run.StormCaughtDrivers && Near(run.StormSecondsToCamp, 90f), "a team at camp is ahead of it");
        run.Tick(90f);
        Check(run.StormReachedCamp && run.phase == RunPhase.AtCamp, "it reaches the camp, and only says so");
        run.TryLeaveCamp();
        Check(!run.StormCaughtDrivers && run.stageSeconds == 0f, "each stage starts with a fresh lead");
        ArriveAll(run); run.TryLeaveCamp(); ArriveAll(run); run.Tick(9999f);
        Check(!run.StormReachedCamp, "the base has no time limit");

        run = NewRun();
        Check(Throws(() => run.TryStartMountain(new double[] { 240, 200 })) && Throws(() => run.TryStartMountain(new double[] { 240, 0, 280 })) && run.phase == RunPhase.Garage,
            "a mountain needs a drive time for every stage");
        var second = DrivingTo(2); var third = DrivingTo(3);
        Check(Near(second.ParSeconds, 200f) && Near(second.StormSeconds, 275f) && Near(third.ParSeconds, 280f) && Near(third.StormSeconds, 385f), "par and storm times follow each stage's length");

        var c = new EconomyConfig();
        Check(c.CampSeconds(RunMode.Season, 0) == c.CampSeconds(RunMode.Season, 9), "Season camps don't get tighter");
        Check(c.CampSeconds(RunMode.Endless, 0) < c.CampSeconds(RunMode.Season, 0) && c.CampSeconds(RunMode.Endless, 3) < c.CampSeconds(RunMode.Endless, 0), "Endless camps are tighter and shrink");
        Check(c.CampSeconds(RunMode.Endless, 1000) == c.endlessMinCampSeconds, "down to a minimum");
    }

    static void QuotaChecks()
    {
        Console.WriteLine("Quota check");
        var run = DrivingTo(3);
        Check(!run.TryFinishWithoutStragglers(), "someone has to reach the base first");
        run.Tick(9999f);
        run.TryArrive(0);
        int bonus = run.ledger.timeBonus;
        Check(run.TryFinishWithoutStragglers() && run.phase == RunPhase.QuotaCheck && !run.ledger.fullCrew, "leaving stragglers loses the full crew multiplier");
        run.TryDisconnect(1); run.TryConnect(1);
        Check(!run.ledger.fullCrew && run.ledger.timeBonus == bonus, "and a straggler can't win it back by rejoining");

        run = DrivingTo(3, config: new EconomyConfig { stageTimeBonus = 0, firstQuota = 200, fullCrewPercent = 100 });
        ArriveAll(run);
        Check(!run.TryChipIn(0, 201) && !run.TryChipIn(0, 0) && !run.TryChipIn(0, -50) && !run.TryChipIn(9, 10), "chipping in too much, nothing or as a stranger is refused");
        run.FindPlayer(0).wallet.balance = 100;
        Check(!run.TryChipIn(0, 150) && run.FindPlayer(0).wallet.balance == 100, "nobody can chip in money they don't have");
        Check(run.TryChipIn(0, 100) && run.TryChipIn(1, 100) && !run.TryChipIn(1, 1), "two players can cover the gap, and no more");
        Check(run.TrySettle(out var s) && s.quotaMet && s.surplus == 0 && run.phase == RunPhase.Garage, "which saves the run");
        Check(run.FindPlayer(0).wallet.balance == 0 && run.FindPlayer(1).wallet.balance == 200, "and costs exactly that");
        Check(run.mountain == 1 && run.TryStartMountain(DriveTimes) && run.ledger.quota == 500 && run.ledger.chippedIn == 0, "the next mountain has a clean ledger and a higher quota");

        run = DrivingTo(3);
        ArriveAll(run);
        Check(run.TrySettle(out s) && !s.quotaMet && run.phase == RunPhase.Fired && run.firedReason == FiredReason.QuotaMissed, "missing the quota gets the crew fired");
        Check(run.players.All(p => p.wallet.balance == 300) && !run.TrySettle(out _), "with no pay, and only once");
        Check(new EconomyConfig().Quota(int.MaxValue) == int.MaxValue, "the quota can't overflow");
    }

    /// <summary>
    /// A scripted crew that takes everything off each board, wrecks a car now and then, and delivers
    /// what it can. Checks that money is conserved on every mountain.
    /// </summary>
    static bool PlayMountain(RunState run)
    {
        run.TryStartMountain(DriveTimes);
        for (int stage = 0; stage < 3; stage++)
        {
            int turn = 0;
            foreach (var item in run.board.ToArray())
            {
                int id = run.players[turn++ % run.players.Count].id;
                run.TryTakeFromBoard(id, item.id);
                if (item.Type.twoCar) run.TryJoinTwoCarCargo(run.players[turn % run.players.Count].id, item.id);
            }
            if (!run.TryLeaveCamp()) return false;
            foreach (var item in run.cargo) item.ApplyImpact(0.2f);
            if (stage == 1) run.TryTotalCar(run.players[run.mountain % run.players.Count].id);
            foreach (var item in run.cargo.ToArray())
                foreach (var p in run.players) run.TryPickUp(p.id, item.id);
            run.Tick(200f);
            ArriveAll(run);
            foreach (var item in run.cargo.ToArray()) run.TryDeliver(item.carrierId, item.id);
        }
        long before = run.players.Sum(p => (long)p.wallet.balance);
        if (!run.TrySettle(out var s)) return false;
        long paid = run.players.Sum(p => (long)p.wallet.balance) - before;
        return paid == s.surplus && (!s.quotaMet || s.teamTotal == s.quota + paid);
    }

    static void FullRuns()
    {
        Console.WriteLine("Full runs");
        bool conserved = true;
        var run = NewRun(4);
        int mountains = 0;
        while (!run.IsOver && mountains < 50) { conserved &= PlayMountain(run); mountains++; }
        Check(run.phase == RunPhase.Won && mountains == 5, "a good crew wins a five-mountain Season");
        Check(conserved, "every dollar over the quota reached a wallet");

        run = NewRun(4, RunMode.Endless);
        mountains = 0;
        while (!run.IsOver && mountains < 500) { conserved &= PlayMountain(run); mountains++; }
        Check(run.phase == RunPhase.Fired && run.firedReason == FiredReason.QuotaMissed && mountains > 5 && run.mountain == mountains - 1,
            $"Endless goes past a Season's length until the quota wins (mountain {mountains})");
        Check(conserved, "and the money still adds up");

        run = NewRun(3, RunMode.Endless);
        PlayMountain(run);
        run.TryStartMountain(DriveTimes); run.TryTakeFromBoard(0, run.board[0].id); run.TryLeaveCamp(); run.Tick(12.5f); run.TryTotalCar(1);
        var copy = JsonSerializer.Deserialize<RunState>(Save(run), Json);
        Check(Save(copy) == Save(run), "a run survives being saved mid-stage");
        foreach (var r in new[] { run, copy })
        {
            ArriveAll(r); r.TryLeaveCamp(); ArriveAll(r); r.TryLeaveCamp(); ArriveAll(r); r.TrySettle(out _);
        }
        Check(Save(copy) == Save(run) && copy.IsOver == run.IsOver, "and plays on the same way after loading");
    }
}
