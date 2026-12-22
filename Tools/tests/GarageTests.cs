// Tests for the garage rules (Assets/Scripts/Rules/Garage): builds, the parts shed, repairs and loaners.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Downhill.Rules;
using Downhill.Rules.Garage;

static class GarageTests
{
    static int failures;

    static GarageConfig config;
    static RunGarage run;
    static GarageRules rules;
    static PlayerGarage ann, bob;
    static Wallet wallet;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static void Fresh(int money = 1000)
    {
        config = new GarageConfig();
        run = new RunGarage();
        rules = new GarageRules(config, run);
        ann = new PlayerGarage();
        bob = new PlayerGarage();
        wallet = new Wallet(money);
    }

    static string Snapshot() => JsonSerializer.Serialize(new object[] { run, ann, bob, wallet }, new JsonSerializerOptions { IncludeFields = true });

    /// <summary>The request gives this refusal and changes nothing at all.</summary>
    static void Refused(GarageResult expected, Func<GarageResult> request, string what)
    {
        string before = Snapshot();
        var got = request();
        Check(got == expected && Snapshot() == before, what + (got == expected ? "" : $" (got {got})"));
    }

    static int Buy(ModKind kind)
    {
        var result = rules.Buy(ann, new Wallet(100000), kind, GaragePlace.Base);
        if (result != GarageResult.Ok) throw new Exception("test setup: " + result);
        return run.lastModId;
    }

    static int BuyAndFit(ModKind kind)
    {
        int id = Buy(kind);
        var result = rules.Fit(ann, id, GaragePlace.Base);
        if (result != GarageResult.Ok) throw new Exception("test setup: " + result);
        return id;
    }

    static int Find(ModKind kind, float condition = 1f)
    {
        rules.SpawnLostMod(kind, condition);
        var result = rules.Scavenge(ann, run.lastModId);
        if (result != GarageResult.Ok) throw new Exception("test setup: " + result);
        return run.lastModId;
    }

    static RepairShare[] Pay(Wallet w, int amount) => new[] { new RepairShare(w, amount) };

    static CarDamageSummary Battered() => new CarDamageSummary
    {
        axleBend = -0.8f, steeringJam = 0.6f, brakeFade = 0.3f, windshieldSmashed = 1f, doorLoose = 0.5f,
        wheelLoose = new[] { 0.7f, 0f, 0f, 0.2f }, wheelDetached = new[] { false, true, false, false },
    };

    public static int Run()
    {
        Builds();
        PackedBuilds();
        Misfires();
        BuyingAndSelling();
        FittingAndSwapping();
        OnTheMountain();
        CursedMods();
        Repairs();
        SharedRepairs();
        Loaners();
        return failures;
    }

    static void Builds()
    {
        Console.WriteLine("Builds");
        Fresh();
        var stock = new CarBuildStats();
        Check(JsonSerializer.Serialize(rules.Stats(ann, stock), Fields) == JsonSerializer.Serialize(stock, Fields), "medium with no mods is the stock car");
        Check(config.mods.Length == 11 && config.mods.Select(m => m.kind).Distinct().Count() == Enum.GetValues(typeof(ModKind)).Length,
            "every one of the 11 mods is in the catalogue once");

        foreach (var spec in config.mods)
        {
            var s = stock.Copy();
            spec.apply(s);
            Compare(stock, s, out bool better, out bool worse);
            Check(better && worse, spec.name + " has an upside and a downside");
        }
        foreach (var w in new[] { Wheelbase.Short, Wheelbase.Long })
        {
            ann.wheelbase = w;
            Compare(stock, rules.Stats(ann, stock), out bool better, out bool worse);
            Check(better && worse, w + " wheelbase has an upside and a downside");
        }

        // Every legal build, so no pair of mods stacks into nonsense the physics can't take.
        bool sane = true, orderFree = true;
        foreach (Wheelbase w in Enum.GetValues(typeof(Wheelbase)))
            foreach (var a in config.mods)
                foreach (var b in config.mods.Where(m => m != a))
                {
                    var one = StatsOf(w, a.kind, b.kind);
                    sane &= one.Balance().mass > 500f && one.restLength > 0.2f && one.cargoCapacity >= 1 && one.springDamping > 0f
                            && AxlesHold(one);
                    orderFree &= JsonSerializer.Serialize(one, Fields) == JsonSerializer.Serialize(StatsOf(w, b.kind, a.kind), Fields);
                }
        Check(sane, "every build can hold its own weight on its springs");
        Check(orderFree, "which slot a mod is in doesn't matter");
        Check(StatsOf(Wheelbase.Medium, ModKind.RearBallast).Balance().z < -0.15f && StatsOf(Wheelbase.Medium, ModKind.FrontBallast).Balance().z > 0.15f,
            "ballast moves the balance to its own end");
        Check(Math.Abs(StatsOf(Wheelbase.Medium, ModKind.RearBallast, ModKind.FrontBallast).Balance().z) < 0.05f, "ballast at both ends nearly evens out");
        Check(stock.weights.Count == 0 && stock.mass == 1200f, "working out a build leaves the stock numbers alone");
        Check(StatsOf(Wheelbase.Medium, ModKind.RocketBooster, ModKind.CargoRack).quirks == (CarQuirks.RocketMisfires | CarQuirks.CargoSnags), "quirks from both mods are kept");

        Fresh(10);
        config.wheelbasePrice = 11;
        Refused(GarageResult.CannotAfford, () => rules.ChangeWheelbase(ann, wallet, Wheelbase.Long, GaragePlace.Base), "an unaffordable wheelbase");
        config.wheelbasePrice = 10;
        Refused(GarageResult.NotAllowedHere, () => rules.ChangeWheelbase(ann, wallet, Wheelbase.Long, GaragePlace.Camp), "no wheelbase change at a camp");
        Refused(GarageResult.InvalidRequest, () => rules.ChangeWheelbase(ann, wallet, Wheelbase.Medium, GaragePlace.Base), "changing to the same wheelbase isn't charged");
        Refused(GarageResult.InvalidRequest, () => rules.ChangeWheelbase(ann, wallet, (Wheelbase)9, GaragePlace.Base), "a made-up wheelbase");
        Check(rules.ChangeWheelbase(ann, wallet, Wheelbase.Long, GaragePlace.Base) == GarageResult.Ok && ann.wheelbase == Wheelbase.Long && wallet.balance == 0, "wheelbase changes at the base");
    }

    static void PackedBuilds()
    {
        Console.WriteLine("Packed builds");
        Fresh();
        Check(default(CarBuild).Wheelbase == Wheelbase.Medium && default(CarBuild).ModCount == 0, "nothing set is the stock car");
        var stock = new CarBuildStats();
        bool survives = true, same = true;
        foreach (Wheelbase w in Enum.GetValues(typeof(Wheelbase)))
            foreach (ModKind a in Enum.GetValues(typeof(ModKind)))
                foreach (ModKind b in Enum.GetValues(typeof(ModKind)))
                {
                    if (a == b) continue;
                    var p = new PlayerGarage { wheelbase = w, fitted = { new ModInstance { kind = a }, new ModInstance { kind = b } } };
                    var build = new CarBuild(CarBuild.Of(p).packed).Checked(config);
                    survives &= build.Wheelbase == w && build.ModCount == 2 && build.Has(a) && build.Has(b);
                    same &= JsonSerializer.Serialize(config.Stats(build, stock), Fields) == JsonSerializer.Serialize(rules.Stats(p, stock), Fields);
                }
        Check(survives, "every wheelbase and pair of mods survives being packed");
        Check(same, "and drives the same as the player's own garage says");
        var winch = default(CarBuild).With(ModKind.Winch);
        Check(winch.With(ModKind.Winch).ModCount == 1 && winch.Without(ModKind.Winch).Equals(default) && winch.Without(ModKind.LiftKit).Equals(winch), "fitting twice or taking off what isn't there does nothing");
        Check(new CarBuild(uint.MaxValue).Checked(config).ModCount == config.modSlots && new CarBuild(uint.MaxValue).Checked(config).Wheelbase == Wheelbase.Medium, "a garbage number becomes a legal build");
        Check(new CarBuild(1u << 31).Checked(config).Equals(default), "mods that don't exist are dropped");
        Check(Math.Abs(StatsOf(Wheelbase.Medium, ModKind.BigTires).wheelRadius - 0.42f) < 1e-4f, "big tires roll at the size they look");
    }

    static void Misfires()
    {
        Console.WriteLine("Rocket misfires");
        var timer = new MisfireTimer(new SeededRandom(7));
        const float dt = 0.02f;
        for (int i = 0; i < 100000; i++) if (timer.Step(dt, false) || timer.CutOut) { Check(false, "coasting is safe"); break; }

        int bangs = 0;
        float cut = 0f, longestCut = 0f, run = 0f, shortestRun = 100f, longestRun = 0f;
        for (int i = 0; i < 100000; i++)
        {
            if (timer.Step(dt, true)) bangs++;
            if (timer.CutOut)
            {
                if (run > 0f) { shortestRun = Math.Min(shortestRun, run); longestRun = Math.Max(longestRun, run); run = 0f; }
                cut += dt;
            }
            else { longestCut = Math.Max(longestCut, cut); cut = 0f; run += dt; }
        }
        Check(bangs > 100 && shortestRun >= timer.minGap - 0.1f && longestRun <= timer.maxGap + 0.1f, "it keeps going wrong, at the spacing it should");
        Check(longestCut > 0.5f && longestCut <= timer.maxCutOut + 0.1f, "each cut-out is short");

        while (!timer.CutOut) timer.Step(dt, true);
        bool bang = false;
        while (timer.CutOut) bang |= timer.Step(dt, false);
        Check(!bang, "letting go of the throttle while it's out avoids the bang");
    }

    static readonly JsonSerializerOptions Fields = new JsonSerializerOptions { IncludeFields = true };

    static CarBuildStats StatsOf(Wheelbase w, params ModKind[] kinds)
    {
        var p = new PlayerGarage { wheelbase = w, fitted = kinds.Select(k => new ModInstance { kind = k }).ToList() };
        return rules.Stats(p, new CarBuildStats());
    }

    /// <summary>Neither axle's springs bottom out at rest, wherever the mods put the weight.</summary>
    static bool AxlesHold(CarBuildStats s)
    {
        var b = s.Balance();
        float front = b.FrontShare(s.wheelbase / 2, -s.wheelbase / 2);
        return b.mass * Math.Max(front, 1 - front) * 9.81f / 2f / s.springStiffness < s.restLength && front > 0.2f && front < 0.8f;
    }

    /// <summary>Compares only stats with a clear good direction.</summary>
    static void Compare(CarBuildStats from, CarBuildStats to, out bool better, out bool worse)
    {
        var gains = new List<float>
        {
            to.maxSpeed - from.maxSpeed, to.motorForce - from.motorForce, to.lateralGrip - from.lateralGrip,
            to.frictionCoefficient - from.frictionCoefficient, to.looseSurfaceGrip - from.looseSurfaceGrip,
            to.maxSteerAngle - from.maxSteerAngle, to.steerSpeed - from.steerSpeed, to.rolloverResistance - from.rolloverResistance,
            to.restLength - from.restLength, to.springDamping - from.springDamping, to.axleResistance - from.axleResistance,
            to.towStrength - from.towStrength, to.cargoCapacity - from.cargoCapacity,
            from.damageMultiplier - to.damageMultiplier, from.Balance().mass - to.Balance().mass, from.Balance().z - to.Balance().z, from.Balance().y - to.Balance().y,
            to.quirks.HasFlag(CarQuirks.SelfRecovery) ? 1 : 0,
            to.quirks.HasFlag(CarQuirks.RocketMisfires) || to.quirks.HasFlag(CarQuirks.CargoSnags) ? -1 : 0,
        };
        better = gains.Any(g => g > 1e-4f);
        worse = gains.Any(g => g < -1e-4f);
    }

    static void BuyingAndSelling()
    {
        Console.WriteLine("Buying and selling");
        Fresh();
        int price = config.Find(ModKind.RollCage).price;
        wallet = new Wallet(price - 1);
        Refused(GarageResult.CannotAfford, () => rules.Buy(ann, wallet, ModKind.RollCage, GaragePlace.Base), "a dollar short buys nothing");
        wallet = new Wallet(price);
        Refused(GarageResult.NotAllowedHere, () => rules.Buy(ann, wallet, ModKind.RollCage, GaragePlace.Camp), "no buying at a camp");
        Refused(GarageResult.NoSuchMod, () => rules.Buy(ann, wallet, (ModKind)99, GaragePlace.Base), "a made-up mod");
        Check(rules.Buy(ann, wallet, ModKind.RollCage, GaragePlace.Base) == GarageResult.Ok && wallet.balance == 0 && ann.shed.Count == 1, "exact money buys a mod into the shed");
        int id = ann.shed[0].id;
        Refused(GarageResult.NotAllowedHere, () => rules.Sell(ann, wallet, id, GaragePlace.Camp), "no selling at a camp");
        Refused(GarageResult.NoSuchMod, () => rules.Sell(bob, wallet, id, GaragePlace.Base), "can't sell a teammate's mod");
        Check(rules.Sell(ann, wallet, id, GaragePlace.Base) == GarageResult.Ok && wallet.balance == price / 2, "selling a new mod returns half");
        Refused(GarageResult.NoSuchMod, () => rules.Sell(ann, wallet, id, GaragePlace.Base), "can't sell the same mod twice");

        id = BuyAndFit(ModKind.RollCage);
        rules.WearMod(ann, id, 0.75f);
        wallet = new Wallet(0);
        Check(rules.Sell(ann, wallet, id, GaragePlace.Base) == GarageResult.Ok && wallet.balance == price / 8 + (price % 8 >= 4 ? 1 : 0) && ann.fitted.Count == 0,
            "a mod at 25% condition sells off the car for a quarter of that");

        Check(config.mods.All(m => new[] { 1f, 5f, float.PositiveInfinity, float.NaN }.All(c => rules.SellPrice(new ModInstance { kind = m.kind, condition = c }) < m.price)),
            "no mod resells for what it cost, whatever its condition says");

        Fresh();
        for (int i = 0; i < config.shedCapacity; i++) Buy(ModKind.Winch);
        Refused(GarageResult.ShedFull, () => rules.Buy(ann, wallet, ModKind.LiftKit, GaragePlace.Base), "a full shed refuses a purchase and takes no money");
    }

    static void FittingAndSwapping()
    {
        Console.WriteLine("Fitting and swapping");
        Fresh();
        int cage = BuyAndFit(ModKind.RollCage);
        int cage2 = Buy(ModKind.RollCage);
        Refused(GarageResult.DuplicateMod, () => rules.Fit(ann, cage2, GaragePlace.Base), "no second roll cage on one car");
        int lift = BuyAndFit(ModKind.LiftKit);
        int winch = Buy(ModKind.Winch);
        Refused(GarageResult.NoFreeSlot, () => rules.Fit(ann, winch, GaragePlace.Base), "no third mod");
        Refused(GarageResult.DuplicateMod, () => rules.Fit(ann, cage2, GaragePlace.Base, lift), "a swap can't leave two roll cages");
        Refused(GarageResult.NoSuchMod, () => rules.Fit(ann, winch, GaragePlace.Base, 999), "swapping out a mod that isn't fitted");
        Refused(GarageResult.NoSuchMod, () => rules.Fit(ann, winch, GaragePlace.Base, cage2), "swapping out a mod that's in the shed");
        Refused(GarageResult.NotAllowedHere, () => rules.Fit(ann, winch, GaragePlace.Mountain, lift), "no wrenching mid-stage");
        Check(rules.Fit(ann, cage2, GaragePlace.Base, cage) == GarageResult.Ok && ann.fitted.Exists(m => m.id == cage2), "a roll cage can replace the other roll cage");

        while (ann.shed.Count < config.shedCapacity) Buy(ModKind.BigTires);
        Refused(GarageResult.ShedFull, () => rules.Remove(ann, lift, GaragePlace.Base), "a full shed refuses a removed mod, which stays on the car");
        Check(rules.Fit(ann, winch, GaragePlace.Base, lift) == GarageResult.Ok && ann.shed.Count == config.shedCapacity
              && ann.shed.Exists(m => m.id == lift) && ann.fitted.Exists(m => m.id == winch) && ann.fitted.Count == 2, "a swap works with a full shed");

        Fresh();
        int bought = Buy(ModKind.BigTires);
        int found = Find(ModKind.Winch);
        Refused(GarageResult.NotScavenged, () => rules.Fit(ann, bought, GaragePlace.Camp), "a bought mod can't be fitted at a camp");
        Check(rules.Fit(ann, found, GaragePlace.Camp) == GarageResult.Ok && rules.Remove(ann, found, GaragePlace.Camp) == GarageResult.Ok, "a scavenged one can go on and off");
        rules.Fit(ann, bought, GaragePlace.Base);
        Refused(GarageResult.NotScavenged, () => rules.Remove(ann, bought, GaragePlace.Camp), "a bought mod can't just be taken off at a camp");
        Check(rules.Fit(ann, found, GaragePlace.Camp, bought) == GarageResult.Ok && ann.shed.Single().id == bought, "a scavenged mod can replace a bought one at a camp");
    }

    static void OnTheMountain()
    {
        Console.WriteLine("Losing, scavenging and giving");
        Fresh();
        int cage = BuyAndFit(ModKind.RollCage);
        rules.WearMod(ann, cage, -5f);
        rules.WearMod(ann, cage, float.NaN);
        Check(ann.fitted[0].condition == 1f, "negative or broken wear can't improve a mod");
        rules.WearMod(ann, cage, 0.4f);
        Check(rules.LoseMod(ann, cage) == GarageResult.Ok && ann.fitted.Count == 0 && run.lostMods.Count == 1, "a lost mod is on the mountain");
        for (int i = 0; i < config.shedCapacity; i++) bob.shed.Add(new ModInstance { id = 1000 + i });
        Refused(GarageResult.ShedFull, () => rules.Scavenge(bob, cage), "a full shed leaves it lying there");
        bob.shed.Clear();
        Check(rules.Scavenge(bob, cage) == GarageResult.Ok && bob.shed.Single().id == cage && bob.shed[0].scavenged
              && Math.Abs(bob.shed[0].condition - 0.6f) < 1e-5f, "a teammate can keep it, wear included");
        Refused(GarageResult.NoSuchMod, () => rules.Scavenge(ann, cage), "only one player gets it");

        Refused(GarageResult.NotAllowedHere, () => rules.Give(bob, ann, cage, GaragePlace.Mountain), "no gifts mid-stage");
        Refused(GarageResult.InvalidRequest, () => rules.Give(bob, bob, cage, GaragePlace.Camp), "no gifts to yourself");
        for (int i = 0; i < config.shedCapacity; i++) Buy(ModKind.BigTires);
        Refused(GarageResult.ShedFull, () => rules.Give(bob, ann, cage, GaragePlace.Camp), "no gifts into a full shed");
        Refused(GarageResult.NotScavenged, () => rules.Give(ann, bob, ann.shed[0].id, GaragePlace.Base), "a bought mod can't be given away");
        ann.shed.Clear();
        Check(rules.Give(bob, ann, cage, GaragePlace.Camp) == GarageResult.Ok && bob.shed.Count == 0 && ann.shed.Single().id == cage, "handing it back at a camp");

        rules.Fit(ann, cage, GaragePlace.Camp);
        Refused(GarageResult.NotAllowedHere, () => rules.StripWreck(bob, ann, cage, GaragePlace.Mountain), "a running car can't be stripped");
        ann.damage.totalled = true;
        Refused(GarageResult.NotAllowedHere, () => rules.StripWreck(bob, ann, cage, GaragePlace.Base), "nor a wreck once it's at the base");
        Check(rules.StripWreck(bob, ann, cage, GaragePlace.Mountain) == GarageResult.Ok && ann.fitted.Count == 0 && bob.shed.Count == 1, "a totalled car on the mountain can");

        rules.SpawnLostMod(ModKind.LiftKit, 0.5f);
        int left = run.lastModId;
        rules.LeaveMountain();
        Refused(GarageResult.NoSuchMod, () => rules.Scavenge(ann, left), "what's left on the mountain is gone");
    }

    static void CursedMods()
    {
        Console.WriteLine("Cursed mods");
        Fresh(5000);
        wallet = new Wallet(1);
        rules.Buy(ann, wallet, ModKind.RocketBooster, GaragePlace.Base);
        Check(!run.cursedModAppeared, "failing to buy the rocket doesn't use up the run's cursed mod");
        int rocket = Buy(ModKind.RocketBooster);
        wallet = new Wallet(5000);
        Refused(GarageResult.CursedModAlreadyAppeared, () => rules.Buy(bob, wallet, ModKind.RocketBooster, GaragePlace.Base), "a teammate can't buy a second one");
        Refused(GarageResult.CursedModAlreadyAppeared, () => rules.SpawnLostMod(ModKind.RocketBooster, 1f), "nor can one turn up on the mountain");
        rules.Sell(ann, wallet, rocket, GaragePlace.Base);
        Refused(GarageResult.CursedModAlreadyAppeared, () => rules.Buy(ann, wallet, ModKind.RocketBooster, GaragePlace.Base), "selling it doesn't bring another");
        Fresh();
        Check(rules.SpawnLostMod(ModKind.RocketBooster, 1f) == GarageResult.Ok && run.cursedModAppeared, "a new run gets its own");
    }

    static void Repairs()
    {
        Console.WriteLine("Repairs");
        Fresh();
        Check(rules.QuoteRepair(ann, GaragePlace.Base).result == GarageResult.NothingToRepair, "nothing to fix on a sound car");
        Refused(GarageResult.NothingToRepair, () => rules.Repair(ann, GaragePlace.Base, Pay(wallet, 0)), "so nothing to pay");

        ann.damage = Battered();
        var full = rules.QuoteRepair(ann, GaragePlace.Base);
        int Line(RepairQuote q, RepairPart p) => q.lines.Where(l => l.part == p).Select(l => l.price).SingleOrDefault();
        Check(full.lines.Count == 8 && Line(full, RepairPart.Axle) == 96 && Line(full, RepairPart.Steering) == 60 && Line(full, RepairPart.Brakes) == 24
              && Line(full, RepairPart.Windshield) == 50 && Line(full, RepairPart.Door) == 20
              && Line(full, RepairPart.WheelFL) == 28 && Line(full, RepairPart.WheelFR) == 100 && Line(full, RepairPart.WheelRR) == 8
              && full.total == 386, "one line per damaged part, priced by how bad it is");

        Refused(GarageResult.NotAllowedHere, () => rules.Repair(ann, GaragePlace.Mountain, Pay(wallet, 386)), "no repairs mid-stage");
        wallet = new Wallet(385);
        Refused(GarageResult.CannotAfford, () => rules.Repair(ann, GaragePlace.Base, Pay(wallet, 386)), "a dollar short fixes nothing");

        var justAxle = new[] { RepairPart.Axle, RepairPart.Axle, RepairPart.WheelRL };
        Check(rules.QuoteRepair(ann, GaragePlace.Base, justAxle).total == 96, "asking twice, or for a sound part, costs nothing extra");
        Check(rules.Repair(ann, GaragePlace.Base, Pay(wallet, 96), justAxle) == GarageResult.Ok && ann.damage.axleBend == 0f && ann.damage.steeringJam == 0.6f, "one part can be fixed on its own");
        wallet = new Wallet(290);
        Check(rules.Repair(ann, GaragePlace.Base, Pay(wallet, 290)) == GarageResult.Ok && wallet.balance == 0
              && Enum.GetValues(typeof(RepairPart)).Cast<RepairPart>().All(p => ann.damage.Severity(p) == 0f), "a full repair at the base fixes everything");

        // Camp.
        ann.damage = Battered();
        wallet = new Wallet(5000);
        var camp = rules.QuoteRepair(ann, GaragePlace.Camp);
        Check(Line(camp, RepairPart.Axle) == 72 && Line(camp, RepairPart.Brakes) == 0, "a camp charges the markup, and only for damage past what it leaves");
        Check(rules.Repair(ann, GaragePlace.Camp, Pay(wallet, camp.total)) == GarageResult.Ok, "camp patch-up goes through");
        Check(ann.damage.axleBend == -0.4f && ann.damage.steeringJam == 0.4f && ann.damage.brakeFade == 0.3f, "it is partial, and a bend keeps its side");
        Check(!ann.damage.wheelDetached[1] && ann.damage.wheelLoose[1] == 0.4f, "a missing wheel goes back on loose");
        Refused(GarageResult.NothingToRepair, () => rules.Repair(ann, GaragePlace.Camp, Pay(wallet, 0)), "going back to the camp can't finish the job");
        Check(camp.total + rules.QuoteRepair(ann, GaragePlace.Base).total > full.total, "camp then base costs more than waiting for the base");

        bool neverCheaper = true;
        for (int i = 1; i <= 100; i++)
        {
            ann.damage = new CarDamageSummary { axleBend = i / 100f, doorLoose = i / 100f };
            int atBase = rules.QuoteRepair(ann, GaragePlace.Base).total;
            var q = rules.QuoteRepair(ann, GaragePlace.Camp);
            if (q.result != GarageResult.Ok) continue;
            rules.Repair(ann, GaragePlace.Camp, Pay(wallet, q.total));
            neverCheaper &= q.total + rules.QuoteRepair(ann, GaragePlace.Base).total >= atBase;
        }
        Check(neverCheaper, "that holds at every level of damage");

        ann.damage = new CarDamageSummary { axleBend = float.NaN, brakeFade = 40f, doorLoose = -3f };
        Check(rules.QuoteRepair(ann, GaragePlace.Base).total == config.brakesPrice, "out-of-range damage is priced as if in range");
    }

    static void SharedRepairs()
    {
        Console.WriteLine("Chipping in");
        Fresh(50);
        ann.damage.axleBend = 1f; // 120
        var other = new Wallet(70);
        var poor = new Wallet(10);
        GarageResult Split(params RepairShare[] shares) => rules.Repair(ann, GaragePlace.Base, shares);
        RepairShare Share(Wallet w, int amount) => new RepairShare(w, amount);

        Refused(GarageResult.SharesDontMatchPrice, () => Split(Share(wallet, 50), Share(other, 69)), "a dollar under");
        Refused(GarageResult.SharesDontMatchPrice, () => Split(Share(wallet, 50), Share(other, 70), Share(poor, 1)), "a dollar over");
        Refused(GarageResult.SharesDontMatchPrice, () => Split(), "nobody paying");
        Refused(GarageResult.CannotAfford, () => Split(Share(wallet, 50), Share(other, 50), Share(poor, 20)), "one empty wallet stops the whole thing");
        Check(other.balance == 70 && poor.balance == 10, "and the teammates who could pay weren't charged");
        Refused(GarageResult.CannotAfford, () => Split(Share(wallet, 50), Share(wallet, 50), Share(other, 20)), "listing a wallet twice doesn't stretch it");
        Refused(GarageResult.InvalidRequest, () => Split(Share(other, 130), Share(wallet, -10)), "a negative share can't pull money out");
        Refused(GarageResult.InvalidRequest, () => Split(Share(null, 120)), "a share from nobody");
        Refused(GarageResult.SharesDontMatchPrice, () => Split(Share(wallet, int.MaxValue), Share(other, int.MaxValue), Share(poor, 122)), "shares can't overflow into the right total");
        Check(Split(Share(wallet, 30), Share(other, 70), Share(wallet, 20)) == GarageResult.Ok && wallet.balance == 0 && other.balance == 0 && ann.damage.axleBend == 0f,
            "two wallets pay exactly the total");
    }

    static void Loaners()
    {
        Console.WriteLine("Loaners");
        var random = new SeededRandom(3);
        Fresh();
        Refused(GarageResult.NotEligibleForLoaner, () => rules.IssueLoaner(ann, wallet, false, GaragePlace.Camp, random), "no loaner for a sound car");
        ann.damage.axleBend = 1f;
        Refused(GarageResult.NotEligibleForLoaner, () => rules.IssueLoaner(ann, wallet, false, GaragePlace.Camp, random), "nor for someone who can pay");
        Check(rules.IssueLoaner(bob, wallet, true, GaragePlace.Camp, random) == GarageResult.Ok, "arriving on foot gets one, rich or not");
        wallet = new Wallet(5);
        Check(rules.IssueLoaner(ann, wallet, false, GaragePlace.Camp, random) == GarageResult.Ok && wallet.balance == 5, "so does being broke, for free");

        Fresh(5000);
        ann.wheelbase = Wheelbase.Long;
        int cage = BuyAndFit(ModKind.RollCage);
        int spare = Find(ModKind.Winch);
        var build = JsonSerializer.Serialize(rules.Stats(ann, new CarBuildStats()), Fields);
        ann.damage = Battered();
        ann.damage.totalled = true;
        Refused(GarageResult.OwnCarNotHere, () => rules.Repair(ann, GaragePlace.Camp, Pay(wallet, 0)), "a wreck can't be repaired at a camp");
        Refused(GarageResult.NotAllowedHere, () => rules.IssueLoaner(ann, wallet, true, GaragePlace.Mountain, random), "no loaners mid-stage");
        Check(rules.IssueLoaner(ann, wallet, true, GaragePlace.Camp, random) == GarageResult.Ok, "loaner issued");
        Check(ann.wheelbase == Wheelbase.Long && ann.fitted.Single().id == cage && JsonSerializer.Serialize(rules.Stats(ann, new CarBuildStats()), Fields) != build,
            "the player drives the loaner and their own build is untouched");
        Refused(GarageResult.OwnCarNotHere, () => rules.Fit(ann, spare, GaragePlace.Camp), "a loaner has no mod slots");
        Refused(GarageResult.NoSuchMod, () => rules.LoseMod(ann, cage), "crashing the loaner can't cost the stored car its mods");
        Refused(GarageResult.NotAllowedHere, () => rules.StripWreck(bob, ann, cage, GaragePlace.Mountain), "nor can a teammate strip it any more");

        ann.loanerDamage.brakeFade = 1f;
        Check(rules.IssueLoaner(ann, wallet, true, GaragePlace.Camp, random) == GarageResult.Ok && ann.loanerDamage.brakeFade == 0f && ann.damage.totalled, "wrecking the loaner gets a new one");

        int total = rules.QuoteRepair(ann, GaragePlace.Base).total;
        Check(total == 386 + config.totalledPrice, "the bill is for their own car, wreck included");
        rules.Repair(ann, GaragePlace.Base, Pay(wallet, config.totalledPrice), new[] { RepairPart.Totalled });
        Check(ann.hasLoaner && !ann.damage.totalled, "paying part of it doesn't return the loaner");
        Check(rules.Repair(ann, GaragePlace.Base, Pay(wallet, 386)) == GarageResult.Ok && !ann.hasLoaner
              && JsonSerializer.Serialize(rules.Stats(ann, new CarBuildStats()), Fields) == build, "paying the rest gives them their build back");

        rules.IssueLoaner(ann, wallet, true, GaragePlace.Camp, random); // left an undamaged car behind
        Check(rules.Repair(ann, GaragePlace.Base, new RepairShare[0]) == GarageResult.Ok && !ann.hasLoaner, "with nothing to repair, the loaner still goes back at the base");
    }
}
