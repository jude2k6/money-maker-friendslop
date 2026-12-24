// Tests for the career totals (Assets/Scripts/Rules/Run/Career.cs and CareerFile.cs).
using System;
using System.IO;
using System.Linq;
using Downhill.Rules.Economy;
using Downhill.Rules.Run;

static class CareerTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static readonly double[] DriveTimes = { 240, 200, 280 };

    public static int Run()
    {
        failures = 0;
        Watch();
        Book();
        Files();
        return failures;
    }

    static TeamRun Start(RunMode mode = RunMode.Season, ulong seed = 7) => new TeamRun(mode, seed, new[] { 0, 1 });

    /// <summary>Plays the mountain out with player 0 delivering something, up to the quota check.</summary>
    static void Drive(TeamRun run, Action onTheRoad = null)
    {
        run.TryStartMountain(DriveTimes);
        for (int stop = 1; stop <= 3; stop++)
        {
            var item = run.state.board.FirstOrDefault(c => c.destinationStop == stop && !c.Type.twoCar);
            if (item != null) run.state.TryTakeFromBoard(0, item.id);
            run.TryLeaveCamp();
            if (stop == 1) onTheRoad?.Invoke();
            run.TryArrive(0);
            if (item != null) run.state.TryDeliver(0, item.id);
            run.TryArrive(1);
        }
    }

    /// <summary>Enough money to meet the quota.</summary>
    static void Settle(TeamRun run)
    {
        run.state.ledger.timeBonus += 100000;
        run.TrySettle();
    }

    static void Watch()
    {
        Console.WriteLine("What counts for a career");
        var run = Start();
        var watch = new CareerWatch();
        Check(watch.Look(run, 0) == null, "nothing before the first mountain");
        Drive(run, () => { watch.Look(run, 0); watch.Stunt(30); });
        Check(watch.Look(run, 0) == null, "nor before the payout");
        Settle(run);
        var got = watch.Look(run, 0);
        Check(got != null && got.finished && got.mountain == 0 && got.seed == 7, "the payday ends the mountain");
        Check(got.pay == run.lastSettlement.pay.Find(p => p.playerId == 0).paid && got.pay > 0, "with their own share");
        Check(got.items > 0 && got.cargoValue == run.state.ledger.DeliveredBy(0) && got.stuntPay == 30 && got.stunts == 1, "what they delivered, and their stunts");
        Check(watch.Look(run, 0) == null, "told once");

        var late = new CareerWatch();
        run.TryConnect(2);
        Check(late.Look(run, 2) == null, "someone who joins after the payday gets nothing for it");
        Check(new CareerWatch().Look(run, 0) is { stunts: 0, finished: true } again && again.pay == got.pay, "someone back at the garage after losing the connection still gets theirs");
        Check(new CareerWatch().Look(run, -1) == null && new CareerWatch().Look(null, 0) == null, "nothing without a run or a seat");

        // Gone before the payout: nothing while away.
        run = Start();
        watch = new CareerWatch();
        Drive(run);
        run.TryDisconnect(1);
        Settle(run);
        Check(watch.Look(run, 1) == null, "nothing for someone who isn't there");

        run = Start();
        run.TryStartMountain(DriveTimes);
        watch = new CareerWatch();
        run.TryLeaveCamp();
        watch.Look(run, 0);
        run.TryTotalCar(0);
        Check(watch.Look(run, 0) == null, "a wreck alone ends nothing");
        run.TryTotalCar(1);
        got = watch.Look(run, 0);
        Check(run.state.IsOver && got is { finished: false, wrecks: 1, pay: 0 }, "every car wrecked ends it, with the wreck counted");

        run = Start(RunMode.Daily);
        Drive(run);
        run.state.ledger.quota = int.MaxValue;
        run.TrySettle();
        Check(new CareerWatch().Look(run, 0) is { finished: false, pay: 0 }, "a missed quota counts what was delivered, but isn't a mountain finished");

        var report = new IncidentReport();
        report.incidents.Add(new Incident { kind = IncidentKind.Damaged, dollars = 40, holder = 0 });
        report.incidents.Add(new Incident { kind = IncidentKind.Lost, dollars = 90, holder = 1, partner = 0 });
        report.incidents.Add(new Incident { kind = IncidentKind.Lost, dollars = 200, holder = 1, partner = CargoItem.Nobody });
        Check(CareerWatch.WorstCrash(report, 0) == 90 && CareerWatch.WorstCrash(report, 3) == 0 && CareerWatch.WorstCrash(null, 0) == 0, "the worst crash is the dearest of their own");
    }

    static CareerMountain Mountain(int mountain = 0, bool finished = true, ulong seed = 7) =>
        new CareerMountain { seed = seed, mountain = mountain, finished = finished, mode = RunMode.Endless, pay = finished ? 100 : 0, stuntPay = 20, items = 2, cargoValue = 300, wrecks = 1, stunts = 1 };

    static void Book()
    {
        Console.WriteLine("Career totals");
        var book = new CareerBook();
        Check(book.Add(Mountain()) && book.totals is { mountains: 1, dollars: 120, bestPayday: 100, items: 2, cargoValue: 300, wrecks: 1, endless: 1 }, "a mountain adds up");
        Check(!book.Add(Mountain()) && !book.Add(Mountain(finished: false)) && book.totals.mountains == 1 && book.totals.dollars == 120, "played again from a save, it adds nothing");
        Check(book.Add(Mountain(1)) && book.Add(Mountain(seed: 8)) && book.totals is { mountains: 3, endless: 2 }, "another mountain, or another run, does");
        Check(book.Add(Mountain(5, false)) && !book.Add(Mountain(5, false)) && book.Add(Mountain(5)) && book.totals.mountains == 4, "a failed one can still be finished, once");
        for (int i = 0; i < CareerBook.Remembered + 5; i++) book.Add(Mountain(i, seed: 100));
        Check(book.counted.Count == CareerBook.Remembered, "the list of mountains doesn't grow for ever");
    }

    static void Files()
    {
        Console.WriteLine("The career file");
        string folder = Path.Combine(Path.GetTempPath(), "career-" + Guid.NewGuid().ToString("N"));
        try
        {
            var file = new CareerFile(Path.Combine(folder, "career.txt"));
            var found = file.Load();
            Check(found.writable && found.problem == "" && found.book.totals.mountains == 0, "none yet is fine");
            Check(file.Update(b => b.Add(Mountain(seed: ulong.MaxValue))) == null && file.Load().book.totals.dollars == 120, "saved and read back");
            file.Update(b => b.Add(Mountain(1)));
            Check(!File.Exists(file.Path + ".tmp") && File.Exists(file.BackupPath), "with the one before as a backup");
            Check(file.Update(b => b.Add(Mountain(1))) == null && file.Load().book.totals.mountains == 2, "a replay is still known after reloading");

            string good = File.ReadAllText(file.Path);
            Check(!good.Contains("token") && !good.Contains("name"), "nothing about anyone is in it");
            foreach (var (bad, what) in new[] { ("", "empty"), ("garbage\0\u0001", "rubbish"), (good.Substring(0, good.Length / 2), "cut off"),
                (good.Replace("dollars=", "dollars=-"), "a number below zero"), (good.Replace("counted=", "counted=x"), "a bad mountain"), (new string('a', CareerFile.MostBytes + 1), "huge") })
            {
                File.WriteAllText(file.Path, bad);
                found = file.Load();
                Check(found.writable && found.problem.Contains("damaged") && found.book.totals.mountains == 1, $"a damaged file ({what}) falls back to the copy");
            }
            file.Update(b => b.Add(Mountain(2)));
            Check(File.Exists(file.AsidePath) && file.Load().problem == "" && file.Load().book.totals.mountains == 2, "and is moved aside when there is something to save");

            File.WriteAllText(file.Path, "downhill-career 2\nsomething new\n");
            string newer = File.ReadAllText(file.Path);
            found = file.Load();
            Check(!found.writable && found.problem.Contains("newer"), "one from a newer version is read as nothing");
            Check(file.Update(b => b.Add(Mountain(3))) != null && File.ReadAllText(file.Path) == newer, "and never written over");

            File.WriteAllText(file.Path, "downhill-career 1\r\nmountains=4\r\nlater=9\r\nend\r\n");
            Check(file.Load().book.totals is { mountains: 4, dollars: 0 }, "one with less in it, as from an older version, loads");
            file.Update(b => b.Add(Mountain(4)));
            Check(File.ReadAllText(file.Path).Contains("later=9") && file.Load().book.totals.mountains == 5, "and what isn't known is kept");

            var blocked = new CareerFile(folder); // a folder where the file should be
            Check(!blocked.Load().writable && blocked.Update(b => true) != null, "one that can't be opened does no harm");
        }
        finally { Directory.Delete(folder, true); }
    }
}
