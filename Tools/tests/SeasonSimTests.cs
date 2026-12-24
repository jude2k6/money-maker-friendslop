// Plays whole runs at random, through the calls the host makes, and checks the books after every one of them: money,
// cargo, mods, spares and loaners, that a copy for clients and a saved run play on alike, and that no run gets stuck.
//
// The tests play a fixed few hundred. For many more, or one again: Tools/run-simulation.sh (see there).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using Downhill.Cars;
using Downhill.Rules;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;

static class SeasonSimTests
{
    const int UsualGames = 250;

    public static int Run()
    {
        Console.WriteLine("Simulation: whole runs at random");
        // "first seed:how many" or "first seed:seconds s"
        string ask = Environment.GetEnvironmentVariable("DOWNHILL_SIM");
        if (ask != null && ask.StartsWith("balance")) { BalanceSim.Report(); return 0; }
        int first = 1, games = UsualGames, seconds = 0;
        if (!string.IsNullOrEmpty(ask))
        {
            var parts = ask.Split(':');
            first = int.Parse(parts[0]);
            if (parts[1].EndsWith("s")) (seconds, games) = (int.Parse(parts[1].TrimEnd('s')), int.MaxValue);
            else games = int.Parse(parts[1]);
        }

        var total = new Dictionary<string, long>();
        var watch = Stopwatch.StartNew();
        int played = 0, failed = 0;
        object gate = new object();
        // In blocks, so that a run by the clock stops soon after it.
        while (played < games && (seconds == 0 || watch.Elapsed.TotalSeconds < seconds) && failed < 3)
        {
            int block = Math.Min(200, games - played), from = first + played;
            System.Threading.Tasks.Parallel.For(0, block, i =>
            {
                var game = new Game(from + i);
                string problem = game.Play();
                lock (gate)
                {
                    foreach (var pair in game.Counts) total[pair.Key] = total.GetValueOrDefault(pair.Key) + pair.Value;
                    if (problem == null) return;
                    if (++failed <= 3) Console.WriteLine($"  FAIL  seed {from + i}, action {game.Actions}: {problem}\n        The last actions:\n{game.Trail()}\n        Play it again: Tools/run-simulation.sh {from + i} 1");
                }
            });
            played += block;
        }
        if (failed == 0) Console.WriteLine($"  pass  {played} runs, {total.GetValueOrDefault("actions")} actions, and the books are right after each of them");
        if (!string.IsNullOrEmpty(ask)) Console.WriteLine("        " + string.Join(", ", total.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key} {p.Value}")));

        // A simulation that never gets anywhere finds nothing.
        string[] wanted = { "delivered", "delivered by two", "with escort pay", "caught again", "sold", "bought", "shared repairs", "repairs", "loaners returned", "chipped in", "stripped", "spares fitted",
            "scavenged", "wrecks", "loaded", "loaded half-way", "newcomers", "won", "fired", "all wrecked", "without stragglers", "gave a mod", "gave a spare", "season", "endless" };
        var never = wanted.Where(w => total.GetValueOrDefault(w) == 0).ToList();
        bool lots = never.Count == 0 || played < UsualGames;
        Console.WriteLine((lots ? "  pass  " : "  FAIL  ") + (lots ? "and between them they did everything there is to do" : "never happened: " + string.Join(", ", never)));
        return failed + (lots ? 0 : 1);
    }

    sealed class Wrong : Exception { public Wrong(string what) : base(what) { } }

    // ---------- The host's end of it ----------

    /// <summary>A run and the cars it is about, as NetworkRun has them.</summary>
    sealed class Host
    {
        public TeamRun run;
        public readonly Dictionary<int, CarDamageState> cars = new Dictionary<int, CarDamageState>();

        /// <summary>A copy that went over the network, with the clocks, which go by themselves.</summary>
        public static TeamRun Copy(TeamRun run)
        {
            var copy = RunCodec.Read(RunCodec.Write(run), run.state.config);
            copy.state.stageSeconds = run.state.stageSeconds;
            for (int i = 0; i < run.state.cargo.Count; i++)
                (copy.state.cargo[i].roadSeconds, copy.state.cargo[i].escortSeconds) = (run.state.cargo[i].roadSeconds, run.state.cargo[i].escortSeconds);
            return copy;
        }

        /// <summary>Everyone gets a new car, as someone who rejoins does.</summary>
        public Host Twin()
        {
            var twin = new Host { run = Copy(run) };
            foreach (int id in cars.Keys) twin.Give(id);
            return twin;
        }

        public void Give(int id)
        {
            cars[id] = new CarDamageState();
            WriteCar(id);
        }

        public void WriteCar(int id) => CarDamageCopy.ToCar(run.DamageInWorld(id), cars[id]);
        public void ReadCars() { foreach (var pair in cars) CarDamageCopy.ToSummary(pair.Value, run.DamageInWorld(pair.Key)); }

        /// <summary>NetworkRun.Change.</summary>
        public bool Change(Func<bool> change)
        {
            ReadCars();
            if (!change()) return false;
            foreach (int id in cars.Keys) WriteCar(id);
            return true;
        }

        /// <summary>NetworkRun.MatchPlayers: whoever has gone takes their car along, whoever has come gets one, and either can give others a loaner.</summary>
        public void MatchCars()
        {
            foreach (var p in run.state.players)
                if (!p.connected) cars.Remove(p.id);
                else if (!cars.ContainsKey(p.id)) Give(p.id);
                else WriteCar(p.id);
        }

        public byte[] Bytes()
        {
            var bytes = RunCodec.Write(run).ToList();
            bytes.AddRange(BitConverter.GetBytes(run.state.stageSeconds));
            foreach (var c in run.state.cargo) { bytes.AddRange(BitConverter.GetBytes(c.roadSeconds)); bytes.AddRange(BitConverter.GetBytes(c.escortSeconds)); }
            return bytes.ToArray();
        }
    }

    sealed class Person { public string token, name; public ulong client; public bool here; }

    // ---------- One run ----------

    sealed class Game
    {
        readonly int seed;
        readonly Random random;
        readonly EconomyConfig economy;
        readonly GarageConfig prices = new GarageConfig();
        readonly List<Person> people = new List<Person>();
        readonly List<string> trail = new List<string>();
        readonly bool hostStays;
        /// <summary>One in this many actions, so that runs differ: someone comes or goes, and players see to their cars instead of driving on.</summary>
        readonly int comings, tinkering;
        PlayerRoster roster = new PlayerRoster();
        ulong nextClient;
        Host main, twin;
        RunWatcher watcher = new RunWatcher();
        HashSet<int> delivered = new HashSet<int>();
        /// <summary>The stop each item was on offer at.</summary>
        readonly Dictionary<int, int> offeredAt = new Dictionary<int, int>();
        /// <summary>The last file, and what had been delivered by then.</summary>
        byte[] file;
        HashSet<int> deliveredThen;

        public int Actions { get; private set; }
        public readonly Dictionary<string, long> Counts = new Dictionary<string, long>();

        public Game(int seed)
        {
            this.seed = seed;
            random = new Random(seed);
            economy = new EconomyConfig();
            hostStays = random.Next(4) > 0; // it does online. The rules shouldn't need it
            if (random.Next(3) == 0) economy.startingMoney = 5000; // so that they get far, and buy a lot
            comings = Pick(new[] { 8, 40, 150 });
            tinkering = Pick(new[] { 2, 5, 20 });
            if (random.Next(3) == 0) economy.firstQuota = 100;
        }

        RunState S => main.run.state;
        void Count(string what, long n = 1) => Counts[what] = Counts.GetValueOrDefault(what) + n;
        public string Trail() => string.Join("\n", trail.Skip(Math.Max(0, trail.Count - 25)).Select(t => "          " + t));

        public string Play()
        {
            try
            {
                int crew = random.Next(1, 5);
                for (int i = 0; i < 6; i++) people.Add(new Person { token = i == 5 ? "token0" : "token" + i, name = i % 3 == 0 ? "Ann" : "P" + i });
                var mode = random.Next(10) == 0 ? RunMode.Daily : random.Next(2) == 0 ? RunMode.Season : RunMode.Endless;
                for (int i = 0; i < crew; i++) Sit(people[i]);
                main = new Host { run = new TeamRun(mode, (ulong)seed, Enumerable.Range(0, crew), economy) };
                if (mode == RunMode.Daily) S.date = 20261224;
                else Count(mode == RunMode.Season ? "season" : "endless");
                if (mode == RunMode.Endless && random.Next(4) == 0)
                {
                    // Far beyond anything anyone will play to, with as much money as there is.
                    S.mountain = random.Next(90000);
                    foreach (var p in S.players) p.wallet = new Wallet(int.MaxValue - random.Next(3) * 500);
                }
                // Something to pick up and pass on from the start, new and worn.
                if (Chance(2)) for (int i = 0; i < 6; i++) main.run.rules.SpawnLostMod((ModKind)random.Next(11), (float)random.NextDouble());
                main.MatchCars();
                watcher.Look(main.run);
                CheckAll(main.run);

                int actions = random.Next(100, 1200);
                while (Actions < actions && !S.IsOver) Act();
                Count("actions", Actions);
                if (S.phase == RunPhase.Won) Count("won");
                if (S.phase == RunPhase.Fired) Count(S.firedReason == FiredReason.QuotaMissed ? "fired" : "all wrecked");
                // Nothing may move once it is over.
                if (S.IsOver) for (int i = 0; i < 20; i++) Act();
                return null;
            }
            catch (Wrong e) { return e.Message; }
            catch (Exception e) { return e.ToString(); }
        }

        int Sit(Person p)
        {
            p.client = nextClient++;
            p.here = true;
            return roster.Sit(p.client, p.token, p.token + people.IndexOf(p), p.name);
        }

        int IdOf(Person p) => roster.PlayerOf(p.client);

        // ---------- What can happen ----------

        /// <summary>One thing that is done to the run.</summary>
        sealed class Deed
        {
            public string text;
            /// <summary>What came of it. "no" means refused, which must change nothing.</summary>
            public Func<Host, string> act;
            /// <summary>What it should do to each wallet, given the run before and after. Repairs are worked out apart from this.</summary>
            public Func<TeamRun, TeamRun, Dictionary<int, long>> money;
            /// <summary>Refusing can still leave the item with nobody.</summary>
            public bool dropsIfRefused;
            /// <summary>Repairs whose own doing is free, such as fitting a spare. Applied to the run before.</summary>
            public Action<TeamRun> free;
            /// <summary>Checks of its own, if it was done.</summary>
            public Action<TeamRun, TeamRun> then;
            public int item = -1, mod = -1;
            public bool settles, sells, buys, forgets, strips, sparesChange, leaves, fills;
            public int actor = -1, chips;
        }

        static string Say(bool ok) => ok ? "yes" : "no";
        bool Chance(int oneIn) => random.Next(oneIn) == 0;
        T Pick<T>(IReadOnlyList<T> list) => list[random.Next(list.Count)];

        int SomeId()
        {
            if (Chance(40)) return Pick(new[] { -1, 99, int.MaxValue, int.MinValue });
            return Pick(S.players).id;
        }

        int SomeCargo()
        {
            var all = S.cargo.Concat(S.board).Select(c => c.id).ToList();
            return all.Count == 0 || Chance(30) ? Pick(new[] { 0, -1, 1, S.nextCargoId, int.MaxValue }) : Pick(all);
        }

        int SomeMod(int id)
        {
            if (Chance(15) || !main.run.garages.TryGetValue(id, out var g)) return random.Next(-1, main.run.garage.lastModId + 2);
            var mine = g.shed.Concat(g.fitted).ToList();
            var found = mine.Where(m => m.scavenged).ToList(); // all that can be done with these at a camp
            if (found.Count > 0 && Chance(2)) mine = found;
            return mine.Count == 0 ? random.Next(-1, main.run.garage.lastModId + 2) : Pick(mine).id;
        }

        int SomeNumber() => Pick(new[] { 0, 1, -1, 5, 40, 100, 1000, int.MaxValue, int.MinValue });

        void Act()
        {
            if (Chance(25) && RunSave.CanSave(main.run)) { SaveAndLoad(); return; }
            if (file != null && Chance(400)) { Quit(); return; }
            if (Chance(comings)) { ComeOrGo(); return; }
            if (Chance(12)) twin = null;
            var deed = Next();
            if (deed != null) Do(deed);
        }

        Deed Next()
        {
            int roll = random.Next(100);
            var phase = S.phase;
            if (Chance(tinkering)) return main.run.garage.lostMods.Count > 0 && Chance(2) ? Spares() : phase == RunPhase.Garage || phase == RunPhase.AtCamp ? Ask() : Chance(2) ? Hit() : Spares();
            if (roll < 8) return Hit();
            if (roll < 14) return Ask();
            if (roll < 18) return Junk();
            if (roll < 24) return Spares();
            if (phase == RunPhase.Garage) return roll < 85 ? Ask() : Start();
            if (phase == RunPhase.AtCamp) return roll < 60 ? TakeCargo() : roll < 80 ? Ask() : roll < 88 ? Carry() : Leave();
            if (phase == RunPhase.Driving)
            {
                if (roll < 45) return Clock();
                if (roll < 58) return Carry();
                if (roll < 66) return Deliver();
                if (roll < 70) return TakeCargo();
                if (roll < 73) return Style();
                if (roll < 80) return Animals();
                if (roll < 82) return Knock();
                if (roll < 84) return Wreck();
                if (roll < 85) return Finish();
                return Arrive();
            }
            return roll < 60 ? Deliver() : roll < 70 ? Carry() : roll < 85 ? ChipIn() : roll < 88 ? Animals() : Settle();
        }

        Deed Start()
        {
            var times = new double[] { random.Next(60, 400), random.Next(60, 400), random.Next(60, 400) };
            return new Deed { text = "go up the mountain", fills = true, act = h => Say(h.Change(() => h.run.TryStartMountain(times))) };
        }

        Deed Leave() => new Deed { text = "leave camp", leaves = true, act = h => Say(h.Change(h.run.TryLeaveCamp)), then = (before, after) =>
        {
            Must(after.state.cargo.All(c => c.carrierId != CargoItem.Nobody), "cargo nobody carries came along");
            Must(after.state.board.Count == 0 && after.state.players.All(p => !p.arrived), "the stage doesn't start afresh");
        } };

        Deed Clock()
        {
            float seconds = Pick(new[] { 0.02f, 1f, 20f, 60f });
            int apart = random.Next(int.MaxValue);
            float Between(int a, int b) => (a * 31 + b * 17 + apart) % 3 == 0 ? 500f : 20f;
            return new Deed { text = $"{seconds} s go by", act = h => { h.run.state.Tick(seconds); h.run.state.TickEscorts(seconds, Between); return "yes"; } };
        }

        Deed Arrive()
        {
            var way = S.players.Where(p => p.connected && !p.arrived).ToList();
            int id = way.Count == 0 || Chance(10) ? SomeId() : Pick(way).id;
            bool left = Chance(5), rode = Chance(5);
            return new Deed { text = $"{id} arrives{(left ? ", without their car" : "")}{(rode ? ", with someone" : "")}", fills = true, act = h => Say(h.Change(() => h.run.TryArrive(id, left, rode))) };
        }

        Deed Finish() => new Deed { text = "go on without the stragglers", act = h => Say(h.Change(h.run.TryFinishWithoutStragglers)), then = (b, a) => Count("without stragglers") };

        Deed Wreck()
        {
            int id = SomeId();
            return new Deed { text = $"{id} totals their car", act = h => Say(h.Change(() => h.run.TryTotalCar(id))), then = (b, a) => Count("wrecks") };
        }

        Deed TakeCargo()
        {
            int id = SomeId(), item = S.board.Count > 0 && !Chance(10) ? Pick(S.board).id : SomeCargo();
            return Request(id, RunRequestKind.TakeCargo, item);
        }

        Deed Carry()
        {
            int item = SomeCargo(), a = Chance(5) ? CargoItem.Nobody : SomeId(), b = Chance(2) ? CargoItem.Nobody : SomeId();
            bool two = S.FindCargo(item)?.Type.twoCar ?? Chance(2);
            if (two) return new Deed { text = $"item {item} is strapped to {a} and {b}", item = item, dropsIfRefused = true, act = h => Say(h.Change(() => h.run.TrySetCarriers(item, a, b))) };
            return new Deed { text = $"{a} has item {item}", item = item, dropsIfRefused = true, act = h => Say(h.Change(() => h.run.TrySetCarrier(item, a))) };
        }

        Deed Deliver()
        {
            var due = S.cargo.Where(c => c.carrierId != CargoItem.Nobody && c.destinationStop == S.stop).ToList();
            int item = due.Count > 0 && !Chance(8) ? Pick(due).id : SomeCargo(), id = Chance(8) ? SomeId() : S.FindCargo(item)?.carrierId ?? SomeId();
            return new Deed
            {
                text = $"{id} hands in item {item}", item = item, act = h => Say(h.Change(() => h.run.state.TryDeliver(id, item))),
                then = (before, after) =>
                {
                    var c = before.state.FindCargo(item);
                    if (c.destinationStop != before.state.stop) throw new Wrong("it was handed in at the wrong stop");
                    if (!delivered.Add(item)) throw new Wrong($"item {item} was handed in twice");
                    var rows = after.state.ledger.deliveries.Skip(before.state.ledger.deliveries.Count).ToList();
                    long pay = (long)Math.Round((decimal)c.value * (decimal)(double)c.condition * c.payPercent / 100m, MidpointRounding.AwayFromZero);
                    if (Math.Abs(rows.Sum(d => d.amount - d.escort) - pay) > 0) throw new Wrong($"it paid {rows.Sum(d => d.amount - d.escort)} instead of {pay}");
                    int escort = rows.Sum(d => d.escort);
                    if (escort != 0 && escort != (int)Math.Round(pay * 0.1m, MidpointRounding.AwayFromZero)) throw new Wrong($"escort pay of {escort} on {pay}");
                    if (escort > 0) Count("with escort pay");
                    if (rows.Any(d => d.cargoId != item) || rows.Count != (c.Type.twoCar ? 2 : 1) || rows[0].playerId != c.carrierId || c.Type.twoCar && rows[1].playerId != c.partnerId) throw new Wrong("the wrong people were credited");
                    if (c.Type.twoCar && (rows[0].amount < rows[1].amount || rows[0].amount - rows[1].amount > 2)) throw new Wrong("it wasn't split evenly");
                    Count(c.Type.twoCar ? "delivered by two" : "delivered");
                },
            };
        }

        Deed Animals()
        {
            int id = SomeId();
            var pigs = S.cargo.Where(c => c.Type.live).ToList();
            int item = pigs.Count == 0 ? SomeCargo() : Pick(pigs).id;
            bool loose = S.FindCargo(item)?.onTheRun ?? false;
            if (loose) return new Deed { text = $"{id} catches item {item}", item = item, act = h => Say(h.Change(() => h.run.state.TryCatch(id, item))), then = (b, a) => Count("caught again") };
            return new Deed { text = $"the crate of item {item} breaks", item = item, act = h => Say(h.Change(() => h.run.state.TryBolt(item))) };
        }

        Deed Knock()
        {
            int item = SomeCargo();
            float severity = Pick(new[] { 0.1f, 0.3f, 1f, 5f, float.NaN, -1f, float.PositiveInfinity });
            return new Deed { text = $"item {item} takes a knock of {severity}", item = item, act = h => { h.run.state.FindCargo(item)?.ApplyImpact(severity); return "yes"; } };
        }

        Deed Style()
        {
            int id = SomeId();
            var move = Pick(new[] { StyleMove.BigAir, StyleMove.NearMiss, StyleMove.Rescue });
            return new Deed
            {
                text = $"{id} is paid for {move}", act = h => Say(h.Change(() => h.run.state.TryAwardStyle(id, move))),
                money = (b, a) => new Dictionary<int, long> { [id] = move == StyleMove.BigAir ? 10 : move == StyleMove.NearMiss ? 5 : 25 },
            };
        }

        Deed ChipIn()
        {
            int missing = S.ledger.Shortfall(economy);
            return Request(SomeId(), RunRequestKind.ChipIn, Chance(6) ? SomeNumber() : Chance(3) ? missing : random.Next(1, Math.Max(2, missing)));
        }

        Deed Settle()
        {
            if (S.phase == RunPhase.QuotaCheck && S.ledger.Shortfall(economy) > 0 && !Chance(4)) return ChipIn();
            return new Deed
            {
                text = "check the quota", settles = true, act = h => Say(h.Change(h.run.TrySettle)),
                money = (before, after) => Payday(before.state, after.lastSettlement),
            };
        }

        /// <summary>The payout, worked out from the spec alone.</summary>
        Dictionary<int, long> Payday(RunState before, Settlement told)
        {
            var ledger = before.ledger;
            decimal earned = ledger.deliveries.Sum(d => (decimal)d.amount) + ledger.timeBonus;
            if (ledger.fullCrew) earned = Math.Floor(earned * 125 / 100);
            decimal total = earned + ledger.chippedIn;
            if (told.quotaMet != total >= ledger.quota || told.teamTotal != total || told.quota != ledger.quota) throw new Wrong($"${total} against a quota of ${ledger.quota} was settled as ${told.teamTotal}, met: {told.quotaMet}");
            var pay = new Dictionary<int, long>();
            if (total < ledger.quota) return pay;
            decimal left = total - ledger.quota, all = ledger.deliveries.Sum(d => (decimal)d.amount);
            foreach (var p in told.pay)
            {
                decimal mine = ledger.deliveries.Where(d => d.playerId == p.playerId).Sum(d => (decimal)d.amount);
                decimal share = all == 0 ? left / told.pay.Count : left * mine / all;
                if (Math.Abs(p.paid - share) >= 1) throw new Wrong($"{p.playerId} got ${p.paid} of ${left}, for a share of ${share:F2}");
                if (pay.ContainsKey(p.playerId)) throw new Wrong($"{p.playerId} was paid twice");
                pay[p.playerId] = p.paid;
            }
            if (pay.Values.Sum() != left) throw new Wrong($"${left} was left over, and ${pay.Values.Sum()} paid out");
            return pay;
        }

        /// <summary>Something the players ask for, mostly things that make sense where they are.</summary>
        Deed Ask()
        {
            int id = SomeId(), other = SomeId();
            bool broken = main.run.garages.TryGetValue(id, out var g) && g.hasLoaner;
            int kind = broken && Chance(2) ? 3 : random.Next(12);
            switch (kind)
            {
                case 0: return Request(id, RunRequestKind.Buy, Chance(20) ? SomeNumber() : random.Next(11));
                case 1: return Request(id, RunRequestKind.Sell, SomeMod(id));
                case 2: return Request(id, RunRequestKind.Fit, SomeMod(id), Chance(3) ? SomeMod(id) : 0);
                case 3: return Request(id, RunRequestKind.Repair, Chance(3) ? random.Next(1024) : Chance(20) ? SomeNumber() : 0, 0, Chance(3) ? other : id);
                case 4: case 5: case 6: return Request(id, RunRequestKind.PledgeRepair, Chance(6) ? SomeNumber() : random.Next(200), Chance(3) ? random.Next(1024) : 0, other);
                case 7: return Request(id, RunRequestKind.Remove, SomeMod(id));
                case 8: return Request(id, RunRequestKind.Give, SomeMod(id), 0, other);
                case 9: return Request(id, RunRequestKind.GiveSpare, random.Next(-1, 3), 0, other);
                case 10: return Request(id, RunRequestKind.TakeLoaner);
                default: return Request(id, RunRequestKind.ChangeWheelbase, random.Next(-1, 4));
            }
        }

        /// <summary>Whatever a client might send.</summary>
        Deed Junk()
        {
            if (Chance(6))
            {
                int item = SomeCargo(), id = SomeId();
                return Chance(2)
                    ? new Deed { text = $"{id} hands in item {item}, wherever it is", item = item, act = h => h.run.state.FindCargo(item)?.destinationStop == h.run.state.stop ? "yes" : Say(h.Change(() => h.run.state.TryDeliver(id, item))) }
                    : new Deed { text = $"the crate of item {item} breaks, whatever it is", item = item, act = h => Say(h.Change(() => h.run.state.TryBolt(item))) };
            }
            return Request(SomeId(), (RunRequestKind)random.Next(14), Chance(2) ? SomeNumber() : random.Next(12), Chance(2) ? SomeNumber() : 0, SomeId());
        }

        Deed Request(int id, RunRequestKind kind, int a = 0, int b = 0, int target = 0)
        {
            var deed = new Deed
            {
                text = $"{id} asks for {kind} a={a} b={b} target={target}", actor = id,
                act = h =>
                {
                    var said = GarageResult.InvalidRequest;
                    return h.Change(() => (said = h.run.Handle(id, new RunRequest { kind = kind, a = a, b = b, target = target })) == GarageResult.Ok) ? "yes" : "no: " + said;
                },
            };
            switch (kind)
            {
                case RunRequestKind.Buy:
                    deed.buys = true;
                    deed.money = (_, after) => new Dictionary<int, long> { [id] = -prices.Find((ModKind)a).price };
                    deed.then = (_, after) => Count("bought");
                    break;
                case RunRequestKind.Sell:
                    deed.sells = true;
                    deed.mod = a;
                    deed.money = (before, _) =>
                    {
                        var mod = before.garages[id].shed.Concat(before.garages[id].fitted).First(m => m.id == a);
                        int price = before.rules.SellPrice(mod);
                        Must(Math.Abs(price - prices.Find(mod.kind).price * 0.5 * mod.condition) <= 0.51, $"a {mod.kind} in a state of {mod.condition} sells for ${price}");
                        return new Dictionary<int, long> { [id] = price };
                    };
                    deed.then = (_, after) => { Must(Mods(after).All(m => m.id != a), "it was sold, and is still here"); Count("sold"); };
                    break;
                case RunRequestKind.ChipIn:
                    deed.chips = a;
                    deed.money = (_, after) => new Dictionary<int, long> { [id] = -a };
                    deed.then = (before, after) =>
                    {
                        Must(a > 0 && a <= before.state.ledger.quota - before.state.ledger.TeamTotal(economy), "more was chipped in than was missing");
                        if (after.state.ledger.chippedIn != before.state.ledger.chippedIn + a) throw new Wrong("what was chipped in went missing");
                        Count("chipped in");
                    };
                    break;
                case RunRequestKind.TakeCargo: deed.item = a; break;
                case RunRequestKind.Give: deed.then = (before, after) =>
                {
                    Must(after.garages[target].shed.Any(m => m.id == a) && before.garages[id].shed.Any(m => m.id == a && m.scavenged) && id != target, "the mod didn't change hands");
                    Count("gave a mod");
                }; break;
                case RunRequestKind.Fit: deed.then = (before, after) => Must(before.garages[id].shed.Any(m => m.id == a) && after.garages[id].fitted.Any(m => m.id == a) && (b == 0 || after.garages[id].shed.Any(m => m.id == b)), "the mod isn't on the car"); break;
                case RunRequestKind.Remove: deed.then = (before, after) => Must(before.garages[id].fitted.Any(m => m.id == a) && after.garages[id].shed.Any(m => m.id == a), "the mod isn't in the shed"); break;
                case RunRequestKind.TakeLoaner: deed.then = (before, after) => Must(!before.garages[id].hasLoaner && after.garages[id].hasLoaner && before.rules.QuoteRepair(before.garages[id], before.PlaceOf(id)).total > before.state.FindPlayer(id).wallet.balance, "a loaner for someone who could pay"); break;
                case RunRequestKind.PledgeRepair:
                    deed.then = (before, after) =>
                    {
                        int held = after.FindRepair(target)?.PledgedBy(id) ?? 0;
                        bool done = Bill(before.garages[target].damage, after.garages[target].damage, before.PlaceOf(target)) > 0;
                        Must(a == 0 ? held == 0 : a > 0 && (done || held > 0 && held <= a), $"a promise of ${a} became ${held}");
                    };
                    break;
                case RunRequestKind.GiveSpare: deed.sparesChange = true; deed.then = (before, after) =>
                {
                    Must(after.garages[id].spares[a] == before.garages[id].spares[a] - 1 && after.garages[target].spares[a] == before.garages[target].spares[a] + 1, "the spare didn't change hands");
                    Count("gave a spare");
                }; break;
            }
            return deed;
        }

        /// <summary>A crash, as CarDamage would do it to the car itself. The run only hears of it with the next change.</summary>
        Deed Hit()
        {
            var here = main.cars.Keys.ToList();
            if (here.Count == 0) return null;
            int id = Pick(here), what = random.Next(8), wheel = random.Next(4);
            float hard = (float)random.NextDouble();
            bool left = Chance(2);
            float Worse(float bend) => Math.Max(hard, Math.Abs(bend)) * (left ? -1f : 1f);
            var lose = Chance(3) ? main.run.garages[id].fitted.Select(m => (ModKind?)m.kind).FirstOrDefault() : null;
            return new Deed
            {
                text = $"{id} has a crash: {what}, {hard:F2}, wheel {wheel}{(lose != null ? $", and loses {lose}" : "")}",
                act = h =>
                {
                    h.ReadCars();
                    var car = h.cars[id];
                    if (what == 0) car.axleBend = Worse(car.axleBend);
                    else if (what == 1) car.steeringJam = Worse(car.steeringJam);
                    else if (what == 2) car.brakeFade = Math.Max(car.brakeFade, hard);
                    else if (what == 3) car.windshield = Math.Max(car.windshield, hard);
                    else if (what == 4) car.wheelDetached[wheel] = true;
                    else if (what == 5) car.wheelLoose[wheel] = Math.Max(car.wheelLoose[wheel], hard);
                    else if (what == 6) car.loosePanels |= (CarPanels)(1 << random6);
                    else { car.loosePanels |= CarPanels.LeftDoor; car.tornPanels |= CarPanels.LeftDoor; }
                    if (lose is ModKind kind) h.run.rules.LoseMod(h.run.garages[id], kind);
                    h.ReadCars();
                    return "hit";
                },
            };
        }

        int random6 => Actions % 6;

        Deed Spares()
        {
            int id = SomeId(), owner = SomeId(), what = random.Next(5);
            var part = (SparePart)random.Next(2);
            var lost = main.run.garage.lostMods;
            int mod = lost.Count > 0 && !Chance(8) ? Pick(lost).id : random.Next(20);
            if (what == 0) return new Deed { text = $"{id} picks up a {part}", sparesChange = true, act = h => Say(h.Change(() => h.run.TryTakeSpare(id, part))), then = (b, a) => Must(AllSpares(a) == AllSpares(b) + 1, "that isn't one more") };
            if (what == 1) return new Deed { text = $"{id} picks up mod {mod}", act = h => Say(h.Change(() => h.run.TryScavengeMod(id, mod))), then = (b, a) => Count("scavenged") };
            if (what == 2) return new Deed { text = $"{id} strips {owner}'s wreck", strips = true, sparesChange = true, act = h => Say(h.Change(() => h.run.TryStrip(id, owner))), then = (b, a) => { Must(AllSpares(a) - AllSpares(b) + a.garages[id].shed.Count - b.garages[id].shed.Count == 1 && PartsOn(b, owner) - PartsOn(a, owner) == 1, "what came off the wreck isn't what they got"); Count("stripped"); } };
            if (what == 3 && Chance(5)) return new Deed { text = $"mod {mod} is cleared away", forgets = true, mod = mod, act = h => Say(h.Change(() => h.run.rules.ForgetLostMod(mod))) };
            return new Deed
            {
                text = $"{id} fits a spare", sparesChange = true, act = h => Say(h.Change(() => h.run.TryFitSpare(id))),
                free = before => before.rules.FitSpare(before.garages[id], before.DamageInWorld(id)), then = (b, a) => { Must(AllSpares(a) == AllSpares(b) - 1, "a spare was fitted and is still there"); Count("spares fitted"); },
            };
        }

        static int AllSpares(TeamRun run) => run.garages.Values.Sum(g => g.spares.Sum());

        /// <summary>The mods, wheels and doors on the car a player has in the world.</summary>
        static int PartsOn(TeamRun run, int id)
        {
            var (g, d) = (run.garages[id], run.DamageInWorld(id));
            return (g.hasLoaner ? 0 : g.fitted.Count) + d.wheelDetached.Count(gone => !gone) + 2 - (d.tornPanels & 1) - (d.tornPanels >> 1 & 1);
        }

        // ---------- Coming and going ----------

        void ComeOrGo()
        {
            var person = Pick(people);
            if (person.here)
            {
                if (hostStays && person == people[0]) return;
                int id = IdOf(person);
                roster.Leave(person.client);
                person.here = false;
                Do(new Deed { text = $"{id} leaves", act = h => { h.ReadCars(); h.cars.Remove(id); string said = Say(h.run.TryDisconnect(id)); h.MatchCars(); return said; } });
                return;
            }
            if (people.Count(p => p.here) >= economy.maxPlayers) return;
            int now = roster.IdFor(person.token, person.token + people.IndexOf(person));
            if (!main.run.HasRoomFor(now, roster.IsHere(person.token))) return;
            int came = Sit(person);
            bool known = S.FindPlayer(came) != null, late = S.phase != RunPhase.Garage;
            long money = known ? S.FindPlayer(came).wallet.balance : late || S.players.Count >= economy.maxPlayers ? 0 : economy.startingMoney;
            Do(new Deed
            {
                text = $"{came} {(known ? "comes back" : "joins")}", act = h => { h.ReadCars(); string said = Say(h.run.TryConnect(came)); h.MatchCars(); return said; },
                then = (b, a) =>
                {
                    if (a.state.FindPlayer(came).wallet.balance != money) throw new Wrong($"they have ${a.state.FindPlayer(came).wallet.balance} instead of ${money}");
                    if (!known && late) Count("newcomers");
                },
                money = (b, a) => new Dictionary<int, long>(),
            });
        }

        /// <summary>Puts it in a file and reads that back. Then the host may go on with it at once, or quit and host again with others there.</summary>
        void SaveAndLoad()
        {
            Actions++;
            main.ReadCars();
            var seats = roster.Save(main.run.garages.ContainsKey);
            file = RunSave.Write(RunSave.Pack(main.run, seats), new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc));
            deliveredThen = new HashSet<int>(delivered);
            trail.Add($"{Actions}. it is saved");
            var saved = Load();
            if (!RunCodec.Write(saved.run).SequenceEqual(RunCodec.Write(main.run))) throw new Wrong("the saved run isn't the same: " + Difference(saved.run, main.run));
            Count("saved");
            if (!Chance(3)) return;
            // The one in memory goes the same way, and has to stay the same.
            twin = new Host { run = main.run };
            GoOn(saved, twin.run);
            Count("loaded");
        }

        SavedRun Load()
        {
            var result = RunSave.Read(file, out var saved, economy);
            if (result != RunSave.Result.Ok) throw new Wrong("the file was refused: " + result);
            return saved;
        }

        /// <summary>The host quits half-way down, and goes on with what was saved at the garage.</summary>
        void Quit()
        {
            Actions++;
            trail.Add($"{Actions}. the host quits, and goes on with the last save");
            delivered = new HashSet<int>(deliveredThen);
            twin = null;
            GoOn(Load(), null);
            Count("loaded half-way");
        }

        /// <summary>NetSession starts a new roster, and NetworkRun.ContinueRun does the rest.</summary>
        void GoOn(SavedRun saved, TeamRun alongside)
        {
            var tokens = Enumerable.Range(0, saved.seats.Count).Where(i => saved.seats[i].token.Length > 0).ToDictionary(i => saved.seats[i].token, i => i);
            roster = new PlayerRoster();
            foreach (var p in people) p.here = false;
            var order = people.OrderBy(_ => random.Next()).ToList();
            if (hostStays) order = order.Where(p => p != people[0]).Prepend(people[0]).ToList();
            foreach (var p in order.Take(random.Next(1, 5)).ToList())
                if (p != people[5] && !(p == people[0] && people[5].here)) Sit(p);
            roster.Restore(saved.seats);
            if (alongside != null) alongside.state.players.ToList().ForEach(p => alongside.TryDisconnect(p.id));
            foreach (var p in saved.run.state.players.ToList()) saved.run.TryDisconnect(p.id);
            main = new Host { run = saved.run };
            if (alongside != null) S.stageSeconds = alongside.state.stageSeconds; // the last stage's clock, which nothing reads at the garage
            foreach (var p in people.Where(p => p.here))
            {
                int id = IdOf(p);
                if (tokens.TryGetValue(p.token, out int was) && was != id) throw new Wrong($"{p.token} was player {was}, and is now {id}");
                trail.Add($"    {p.token} is {id}");
                bool came = main.run.TryConnect(id);
                if (alongside != null && alongside.TryConnect(id) != came) throw new Wrong("only one of the two let someone in");
            }
            main.MatchCars();
            if (twin != null)
            {
                foreach (int id in main.cars.Keys) twin.Give(id);
                if (!twin.Bytes().SequenceEqual(main.Bytes())) throw new Wrong("the run that was loaded went on differently from the one that wasn't: " + Difference(twin.run, main.run));
            }
            watcher = new RunWatcher();
            watcher.Look(main.run);
            CheckAll(main.run);
        }

        // ---------- Doing it, and checking ----------

        static readonly JsonSerializerOptions fields = new JsonSerializerOptions { IncludeFields = true, IgnoreReadOnlyProperties = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

        /// <summary>The first place where two runs aren't alike, to go in a message.</summary>
        static string Difference(TeamRun a, TeamRun b)
        {
            string All(TeamRun run) => JsonSerializer.Serialize(new object[] { run.state, run.garage, run.garages, run.lastSettlement, run.loanersIssued, run.repairs, run.tallies }, fields);
            string one = All(a), other = All(b);
            int at = 0;
            while (at < one.Length && at < other.Length && one[at] == other[at]) at++;
            string Near(string s) => s.Substring(Math.Max(0, at - 150), Math.Min(200, s.Length - Math.Max(0, at - 150)));
            return at == one.Length && at == other.Length ? "in something that isn't written out" : $"{Near(one)} instead of {Near(other)}";
        }

        void Do(Deed deed)
        {
            Actions++;
            main.ReadCars();
            var before = Host.Copy(main.run);
            byte[] was = main.Bytes();
            if (!before.state.players.All(p => p.wallet.balance == S.FindPlayer(p.id).wallet.balance)) throw new Wrong("a copy has other money");
            // What the cars say must be what was last written to them.
            foreach (int id in main.cars.Keys) main.WriteCar(id);
            main.ReadCars();
            if (!main.Bytes().SequenceEqual(was)) throw new Wrong("damage changes by being copied to a car and back");
            if (twin == null && Chance(20)) { twin = main.Twin(); trail.Add("    a copy is made"); }

            string said;
            trail.Add($"{Actions}. [{S.phase} {S.mountain}/{S.stop}] {deed.text}");
            said = deed.act(main);
            trail[trail.Count - 1] += " -> " + said;

            bool refused = said.StartsWith("no");
            byte[] now = main.Bytes();
            if (refused && !now.SequenceEqual(was))
            {
                var held = before.state.FindCargo(deed.item);
                if (!deed.dropsIfRefused || held == null) throw new Wrong("it was refused, but changed something");
                CheckOnlyDropped(before, was, held);
            }
            if (twin != null)
            {
                string twins = deed.act(twin);
                if (twins != said) throw new Wrong($"a copy answered {twins}");
                if (!twin.Bytes().SequenceEqual(now)) throw new Wrong("a copy went on differently: " + Difference(twin.run, main.run));
            }
            if (!refused)
            {
                deed.then?.Invoke(before, main.run);
                CheckMoney(deed, before);
            }
            CheckThings(deed, before, refused);
            CheckNews(before);
            foreach (var c in S.board) offeredAt[c.id] = S.stop;
            foreach (var c in S.cargo)
                if (offeredAt[c.id] == S.stop && c.roadSeconds > 0f) throw new Wrong($"item {c.id} was taken here, and has already been on the road for {c.roadSeconds} s");
            CheckAll(main.run);
            if (deed.settles && !refused) delivered.Clear(); // ids go on counting, so this only saves memory
            if (Chance(15)) CheckNotStuck();
        }

        /// <summary>A refused carrier: the item is with nobody or its first carrier, and nothing else is different.</summary>
        void CheckOnlyDropped(TeamRun before, byte[] was, CargoItem held)
        {
            var item = S.FindCargo(held.id);
            var (a, b) = (item.carrierId, item.partnerId);
            (item.carrierId, item.partnerId) = (held.carrierId, held.partnerId);
            bool same = main.Bytes().SequenceEqual(was);
            (item.carrierId, item.partnerId) = (a, b);
            if (!same) throw new Wrong("it was refused, but changed more than who has the item");
        }

        /// <summary>Every dollar that came or went has a reason.</summary>
        void CheckMoney(Deed deed, TeamRun before)
        {
            var expected = deed.money?.Invoke(before, main.run) ?? new Dictionary<int, long>();
            deed.free?.Invoke(before);

            // Repairs can come of anything that covers a pledge, so they are priced by what got better.
            long bills = 0;
            int repaired = 0;
            foreach (var p in before.state.players)
            {
                var (old, now) = (before.garages[p.id].damage, main.run.garages[p.id].damage);
                long bill = Bill(old, now, before.PlaceOf(p.id));
                if (bill > 0) repaired++;
                bills += bill;
                if (before.garages[p.id].hasLoaner && !main.run.garages[p.id].hasLoaner) Count("loaners returned");
            }
            long paid = 0;
            int payers = 0;
            foreach (var p in before.state.players)
            {
                long balance = S.FindPlayer(p.id).wallet.balance, change = balance - p.wallet.balance, due = expected.GetValueOrDefault(p.id);
                if (due > 0) due = Math.Min(due, int.MaxValue - (long)p.wallet.balance); // a wallet is full at some point
                long spent = due - change;
                if (spent == 0) continue;
                if (spent < 0) throw new Wrong($"{p.id} has ${-spent} too much");
                long promised = before.repairs.Sum(j => (long)j.PledgedBy(p.id));
                if (deed.actor != p.id && spent > promised) throw new Wrong($"{p.id} paid ${spent}, having promised ${promised}");
                paid += spent;
                payers++;
            }
            if (paid != bills) throw new Wrong($"repairs worth ${bills} cost ${paid}");
            if (repaired > 0) Count("repairs", repaired);
            if (payers > 1) Count("shared repairs");
        }

        /// <summary>What getting from the one state to the other costs, by GarageConfig's prices.</summary>
        long Bill(CarDamageSummary old, CarDamageSummary now, GaragePlace place)
        {
            long bill = 0;
            void Line(double price, double from, double to, int fitted, double each)
            {
                if (from - to < 1e-9 && fitted <= 0) return;
                double cost = price * (from - to) + fitted * each;
                bill += Math.Max(1, (long)Math.Ceiling((place == GaragePlace.Camp ? cost * 1.5 : cost) - 0.001));
            }
            Line(120, Math.Abs(old.axleBend), Math.Abs(now.axleBend), 0, 0);
            Line(100, Math.Abs(old.steeringJam), Math.Abs(now.steeringJam), 0, 0);
            Line(80, old.brakeFade, now.brakeFade, 0, 0);
            Line(50, old.windshieldSmashed, now.windshieldSmashed, 0, 0);
            Line(200, old.totalled ? 1 : 0, now.totalled ? 1 : 0, 0, 0);
            int Doors(CarDamageSummary d) => (d.tornPanels & 1) + (d.tornPanels >> 1 & 1);
            Line(40, old.doorLoose, now.doorLoose, Doors(old) - Doors(now), 30);
            for (int i = 0; i < 4; i++) Line(40, old.wheelDetached[i] ? 1 : old.wheelLoose[i], now.wheelDetached[i] ? 1 : now.wheelLoose[i], old.wheelDetached[i] && !now.wheelDetached[i] ? 1 : 0, 60);
            return bill;
        }

        static List<ModInstance> Mods(TeamRun run) => run.garages.Values.SelectMany(g => g.fitted.Concat(g.shed)).Concat(run.garage.lostMods).ToList();

        /// <summary>Nothing comes from nowhere, or goes there.</summary>
        void CheckThings(Deed deed, TeamRun before, bool refused)
        {
            var old = before.state;
            var gone = old.cargo.Concat(old.board).Select(c => c.id).Except(S.cargo.Concat(S.board).Select(c => c.id)).ToList();
            foreach (int id in gone)
            {
                bool handedIn = deed.item == id && S.ledger.deliveries.Any(d => d.cargoId == id);
                bool leftLying = deed.leaves && (old.board.Any(c => c.id == id) || old.FindCargo(id).carrierId == CargoItem.Nobody);
                if (refused || !handedIn && !leftLying && !deed.settles) throw new Wrong($"item {id} is gone");
            }
            var fresh = S.cargo.Concat(S.board).Select(c => c.id).Except(old.cargo.Concat(old.board).Select(c => c.id)).ToList();
            if (fresh.Count > 0 && (!deed.fills || refused || old.board.Count > 0 || fresh.Count != economy.boardSize || fresh.Min() < old.nextCargoId)) throw new Wrong("cargo came out of nowhere: " + string.Join(", ", fresh));

            var (modsWere, modsAre) = (Mods(before).Select(m => m.id).ToHashSet(), Mods(main.run).Select(m => m.id).ToHashSet());
            var lost = modsWere.Except(modsAre).ToList();
            bool cleared = deed.settles && lost.All(id => before.garage.lostMods.Any(m => m.id == id));
            if (lost.Count > 0 && !cleared && !((deed.sells || deed.forgets) && lost.Count == 1 && lost[0] == deed.mod)) throw new Wrong("mods are gone: " + string.Join(", ", lost));
            var bought = modsAre.Except(modsWere).ToList();
            if (bought.Count != (deed.buys && !refused ? 1 : 0)) throw new Wrong("mods came out of nowhere: " + string.Join(", ", bought));

            if (!deed.sparesChange)
                foreach (var g in before.garages)
                    if (!g.Value.spares.SequenceEqual(main.run.garages[g.Key].spares)) throw new Wrong($"{g.Key}'s spares changed");
        }

        /// <summary>Everyone hears of each delivery and each wreck once.</summary>
        void CheckNews(TeamRun before)
        {
            watcher.Look(main.run);
            int rows = S.ledger.deliveries.Count - (S.phase == RunPhase.AtCamp && S.stop == 0 ? 0 : before.state.ledger.deliveries.Count);
            if (watcher.Delivered.Count != Math.Max(0, rows)) throw new Wrong($"{watcher.Delivered.Count} deliveries were news, of {rows}");
            if (watcher.PhaseChanged != (S.phase != before.state.phase)) throw new Wrong("the wrong news about the phase");
        }

        static void Must(bool ok, string what) { if (!ok) throw new Wrong(what); }

        /// <summary>What must be so at every moment.</summary>
        void CheckAll(TeamRun run)
        {
            var s = run.state;
            Must(s.players.All(p => p.wallet.balance >= 0), "someone has less than nothing");
            Must(s.players.Select(p => p.id).Distinct().Count() == s.players.Count && s.players.All(p => run.garages.ContainsKey(p.id) && run.tallies.ContainsKey(p.id)) && run.garages.Count == s.players.Count, "players and garages don't match");
            Must(s.players.Count(p => p.connected) <= s.config.maxPlayers, "too many players");
            Must(s.stop >= 0 && s.stop <= 3 && s.stageSeconds >= 0f, "a stop there isn't");
            Must(s.ledger.quota >= 0 && s.ledger.chippedIn >= 0 && s.ledger.timeBonus >= 0 && s.ledger.timeBonus <= 300, "the books are off");
            Must(s.phase == RunPhase.Garage || s.IsOver || s.ledger.quota == Math.Min(int.MaxValue, economy.firstQuota + 300L * s.mountain), "the wrong quota");

            // Cargo
            var cargo = s.cargo.Concat(s.board).ToList();
            Must(cargo.Select(c => c.id).Distinct().Count() == cargo.Count && cargo.All(c => c.id > 0 && c.id < s.nextCargoId), "one piece of cargo in two places");
            Must(!cargo.Any(c => s.ledger.deliveries.Any(d => d.cargoId == c.id)), "something handed in is still here");
            Must(s.board.All(c => c.carrierId == CargoItem.Nobody && c.partnerId == CargoItem.Nobody && c.destinationStop > s.stop), "a board with something wrong on it");
            foreach (var c in s.cargo)
            {
                Must(c.condition >= 0f && c.condition <= 1f && c.Payout >= 0 && c.Payout <= c.value, $"item {c.id} is in a state of {c.condition}");
                Must(c.escortSeconds <= c.roadSeconds, "an escort for longer than the way took");
                Must(c.partnerId == CargoItem.Nobody || c.Type.twoCar && c.carrierId != CargoItem.Nobody && c.carrierId != c.partnerId, $"item {c.id} is held oddly");
                Must(!c.onTheRun || c.uncrated && c.carrierId == CargoItem.Nobody, $"item {c.id} runs about in someone's arms");
                Must(c.uncrated == (c.payPercent != 100) && (!c.uncrated || c.Type.live), $"item {c.id} pays {c.payPercent}%");
                foreach (int id in new[] { c.carrierId, c.partnerId }.Where(id => id != CargoItem.Nobody))
                {
                    var p = s.FindPlayer(id);
                    Must(p != null && p.connected || s.IsOver, $"item {c.id} is held by {id}, who isn't here");
                    Must(p.ride != Ride.OnFoot || !c.Type.twoCar && s.cargo.Count(o => o.IsCarriedBy(id)) == 1, $"{id} carries too much for someone on foot");
                }
            }
            Must(s.phase != RunPhase.Garage || cargo.Count == 0, "cargo at the garage");

            // Cars, mods and spares
            var mods = Mods(run);
            Must(mods.Select(m => m.id).Distinct().Count() == mods.Count && mods.All(m => m.id > 0 && m.id <= run.garage.lastModId && m.condition >= 0 && m.condition <= 1), "one mod in two places");
            Must(mods.Count(m => m.kind == ModKind.RocketBooster) <= 1, "two cursed mods");
            foreach (var p in s.players)
            {
                var g = run.garages[p.id];
                Must(g.fitted.Count <= 2 && g.shed.Count <= 4 && g.fitted.Select(m => m.kind).Distinct().Count() == g.fitted.Count, $"{p.id} has more mods than fit");
                Must(g.spares.Length == 2 && g.spares.All(n => n >= 0 && n <= 2), $"{p.id} has {string.Join(" and ", g.spares)} spares");
                Must(p.ride == Ride.OnFoot ? run.DamageInWorld(p.id).totalled || p.newcomer : g.hasLoaner == (p.ride == Ride.Loaner), $"the run and the garage disagree about {p.id}'s car");
                Must(p.ride == Ride.OnFoot || !run.DamageInWorld(p.id).totalled, $"{p.id} drives a wreck");
                Must(!p.connected || p.arrived || s.phase == RunPhase.Driving || s.phase == RunPhase.QuotaCheck || s.IsOver, $"{p.id} is still on the way");
                Must(!p.arrived || p.ride != Ride.OnFoot, $"{p.id} is in camp without a car");
            }

            // Promises
            foreach (var job in run.repairs)
            {
                Must(job.pledges.Count > 0 && job.pledges.All(p => p.amount > 0) && job.pledges.Select(p => p.playerId).Distinct().Count() == job.pledges.Count, "an odd pledge");
                Must(run.MissingFrom(job) > 0 && run.QuoteRepair(job).result == GarageResult.Ok, "a repair that is covered isn't done");
            }
            Must(run.repairs.Select(j => j.ownerId).Distinct().Count() == run.repairs.Count, "two jobs on one car");
            foreach (var p in s.players) Must(run.repairs.Sum(j => (long)j.PledgedBy(p.id)) <= p.wallet.balance, $"{p.id} has promised more than they have");
        }

        /// <summary>From here, a crew that just drives on gets to the next garage, or to the end.</summary>
        void CheckNotStuck()
        {
            var run = Host.Copy(main.run);
            var s = run.state;
            if (s.IsOver) return;
            if (!s.players.Any(p => p.connected) && !run.TryConnect(s.players[0].id)) throw new Wrong("stuck: nobody can come back");
            int mountain = s.mountain;
            for (int i = 0; i < 12; i++)
            {
                if (s.IsOver || s.phase == RunPhase.Garage && s.mountain > mountain) return;
                if (s.phase == RunPhase.Garage) run.TryStartMountain(new double[] { 100, 100, 100 });
                else if (s.phase == RunPhase.AtCamp) run.TryLeaveCamp();
                else if (s.phase == RunPhase.QuotaCheck) run.TrySettle();
                else foreach (var p in s.players.ToList()) run.TryArrive(p.id);
            }
            throw new Wrong($"stuck: {s.phase} at stop {s.stop}, with {string.Join(", ", s.players.Select(p => $"{p.id} {(p.connected ? "here" : "gone")} {(p.arrived ? "in" : "on the way")}"))}");
        }
    }
}
