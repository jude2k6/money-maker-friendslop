// How a sensible crew does against the quotas, by the real rules and a made-up mountain. Not a test, and nothing here has
// been measured: how often they hit things is a guess, written out in Crews and Drive below. Tools/run-simulation.sh balance
using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;

static class BalanceSim
{
    /// <summary>How well they drive. Every number is for one stage.</summary>
    sealed class Crew
    {
        public string name;
        /// <summary>The average severity of all the knocks an item takes. 1 is one hard crash.</summary>
        public double knocks;
        /// <summary>Chances that an item is lost, that a car is totalled, and that the whole crew is in before par.</summary>
        public double lost, wreck, par;
    }

    static readonly Crew[] Crews =
    {
        new Crew { name = "careful", knocks = 0.15, lost = 0.02, wreck = 0.02, par = 0.5 },
        new Crew { name = "average", knocks = 0.35, lost = 0.07, wreck = 0.06, par = 0.35 },
        new Crew { name = "clumsy", knocks = 0.7, lost = 0.15, wreck = 0.15, par = 0.2 },
    };

    const int Games = 4000, Listed = 12;

    public static void Report()
    {
        Console.WriteLine("Each player loads their car as full as it goes with what pays most, never buys mods, repairs everything they can afford at the\n"
            + "base, and chips in all they have if the quota is short. They fetch nothing that is lost, and all of them always reach every stop.");
        foreach (var crew in Crews)
        {
            Console.WriteLine($"\n{crew.name}: knocks {crew.knocks} an item, {crew.lost:P0} of items lost, {crew.wreck:P0} of cars totalled, {crew.par:P0} of stages under par, all for each stage");
            for (int players = 1; players <= 4; players++)
            {
                var random = new Random(players);
                int won = 0;
                long mountains = 0, money = 0;
                var (reached, met, earned) = (new int[Listed], new int[Listed], new double[Listed]);
                for (int game = 0; game < Games; game++)
                {
                    var run = new TeamRun(RunMode.Endless, (ulong)game, Enumerable.Range(0, players));
                    while (!run.state.IsOver && run.state.mountain < 60)
                    {
                        int m = run.state.mountain;
                        PlayMountain(run, crew, random);
                        bool ok = !run.state.IsOver;
                        if (ok) mountains++;
                        if (ok && m == 4) { won++; money += run.state.players.Sum(p => (long)p.wallet.balance) / players; }
                        if (m >= Listed) continue;
                        reached[m]++;
                        if (ok) met[m]++;
                        earned[m] += run.state.ledger.TeamTotal(run.state.config) - run.state.ledger.chippedIn;
                    }
                }
                Console.WriteLine($"  {players} player{(players > 1 ? "s" : "")}: all five mountains of a season {won / (double)Games:P0}, Endless {mountains / (double)Games:F1} mountains on average"
                    + (won > 0 ? $", ${money / won} each after five" : ""));
                Console.WriteLine("    " + string.Join("  ", Enumerable.Range(0, Listed).Where(i => reached[i] >= 40).Select(i => $"{i + 1}: {met[i] / (double)reached[i]:P0} (${earned[i] / reached[i]:F0} of ${new EconomyConfig().Quota(i)})")));
            }
        }
    }

    static void PlayMountain(TeamRun run, Crew crew, Random random)
    {
        var s = run.state;
        run.TryStartMountain(new double[] { 240, 240, 240 });
        while (s.phase == RunPhase.AtCamp)
        {
            Load(run);
            run.TryLeaveCamp();
            Drive(run, crew, random);
            if (s.IsOver) return;
        }
        foreach (var p in s.players)
        {
            int missing = s.ledger.Shortfall(s.config);
            if (missing > 0) run.Handle(p.id, new RunRequest { kind = RunRequestKind.ChipIn, a = Math.Min(missing, p.wallet.balance) });
        }
        run.TrySettle();
        if (s.phase != RunPhase.Garage) return;
        foreach (var p in s.players)
        {
            if (run.Handle(p.id, new RunRequest { kind = RunRequestKind.Repair, target = p.id }) == GarageResult.Ok) continue;
            for (int part = 0; part < 10; part++) run.Handle(p.id, new RunRequest { kind = RunRequestKind.Repair, target = p.id, a = 1 << part });
        }
    }

    /// <summary>In turns, everyone takes the dearest thing left that they have room for. Each pair of cars can have one big item between them.</summary>
    static void Load(TeamRun run)
    {
        var s = run.state;
        int Room(int id) => run.rules.Stats(run.garages[id], new CarBuildStats()).cargoCapacity - s.cargo.Count(c => !c.Type.twoCar && c.carrierId == id);
        foreach (var c in s.board.OrderByDescending(c => c.value).ToList())
        {
            var free = s.players.Where(p => !s.cargo.Any(o => o.Type.twoCar && o.IsCarriedBy(p.id))).ToList();
            if (c.Type.twoCar)
            {
                if (free.Count < 2) continue;
                s.TryTakeFromBoard(free[0].id, c.id);
                run.TrySetCarriers(c.id, free[0].id, free[1].id);
                continue;
            }
            var carrier = s.players.OrderByDescending(p => Room(p.id)).First();
            if (Room(carrier.id) > 0) s.TryTakeFromBoard(carrier.id, c.id);
        }
    }

    static void Drive(TeamRun run, Crew crew, Random random)
    {
        var s = run.state;
        foreach (var c in s.cargo.ToList())
        {
            c.ApplyImpact((float)(-Math.Log(1 - random.NextDouble()) * crew.knocks));
            if (run.state.TryBolt(c.id) || random.NextDouble() < crew.lost) run.TrySetCarrier(c.id, CargoItem.Nobody);
        }
        foreach (var p in s.players)
        {
            if (random.NextDouble() < crew.wreck)
            {
                // They get out, and carry the best of it on down.
                var best = s.cargo.Where(c => c.carrierId == p.id && !c.Type.twoCar).OrderByDescending(c => c.Payout).FirstOrDefault();
                run.TryTotalCar(p.id);
                if (s.IsOver) return;
                if (best != null) run.TrySetCarrier(best.id, p.id);
                continue;
            }
            var d = run.DamageInWorld(p.id);
            float Hurt(float was) => Math.Min(1f, was + (float)(random.NextDouble() * crew.knocks * 0.5));
            (d.axleBend, d.steeringJam, d.brakeFade, d.windshieldSmashed) = (Hurt(d.axleBend), Hurt(d.steeringJam), Hurt(d.brakeFade), Hurt(d.windshieldSmashed));
        }
        run.state.Tick(random.NextDouble() < crew.par ? 200f : 300f);
        foreach (var p in s.players) run.TryArrive(p.id);
        foreach (var c in s.cargo.ToList()) s.TryDeliver(c.carrierId, c.id);
    }
}
