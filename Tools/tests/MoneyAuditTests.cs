// What the audit of money, cargo and saves found, and the corners the simulation in SeasonSimTests.cs can't reach.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Downhill.Rules;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;

static class MoneyAuditTests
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
        EveryoneGone();
        WaitingAtCamp();
        BigNumbers();
        ForgedSaves();
        OddNames();
        BadDisk();
        return failures;
    }

    static TeamRun OnFirstStage(int players)
    {
        var run = new TeamRun(RunMode.Endless, 42, Enumerable.Range(0, players));
        run.TryStartMountain(DriveTimes);
        run.TryLeaveCamp();
        return run;
    }

    static void EveryoneGone()
    {
        Console.WriteLine("Audit: coming back to a stage that everyone else has left");
        var run = OnFirstStage(2);
        run.TryArrive(0);
        run.TryDisconnect(0);
        run.TryDisconnect(1);
        run.TryConnect(0);
        Check(run.state.phase == RunPhase.AtCamp && run.TryLeaveCamp(), "someone who was in already isn't stuck waiting for nobody");

        run = OnFirstStage(2);
        run.TryArrive(0);
        run.TryDisconnect(0);
        run.TryConnect(0);
        Check(run.state.phase == RunPhase.Driving, "with a teammate still on the way, they go on waiting");
    }

    static void WaitingAtCamp()
    {
        Console.WriteLine("Audit: cargo that waits at camp");
        // Taken by the first one in, and lying there, as a sofa does, while the other takes another 100 s.
        var run = OnFirstStage(3);
        var s = run.state;
        var left = new CargoItem { id = 900, typeId = "crate", value = 200, destinationStop = 2 };
        s.cargo.Add(left);
        s.TickEscorts(50f, (a, b) => 5f);
        run.TryArrive(0);
        var sofa = new CargoItem { id = 901, typeId = "sofa", value = 400, destinationStop = 2 };
        s.board.Add(sofa);
        run.Handle(0, new RunRequest { kind = RunRequestKind.TakeCargo, a = 901 });
        run.TrySetCarriers(901, CargoItem.Nobody, CargoItem.Nobody);
        s.TickEscorts(100f, (a, b) => 5f);
        Check(sofa.roadSeconds == 0f, "it isn't on the road yet");
        Check(left.roadSeconds == 150f, "though something left lying up the mountain is");
        run.TryArrive(1); run.TryArrive(2);
        run.TrySetCarriers(901, 0, 1);
        run.TryLeaveCamp();
        s.TickEscorts(100f, (a, b) => 5f);
        run.TryArrive(0); run.TryArrive(1);
        s.TryDeliver(0, 901);
        Check(s.ledger.EscortTotal == 40, "escorted all the way from there, it earns escort pay");
    }

    static void BigNumbers()
    {
        Console.WriteLine("Audit: numbers as large as they go");
        const int most = int.MaxValue;
        var config = new EconomyConfig();
        Check(config.Quota(most) == most && config.Quota(100000) == 30000800, "the quota stops at the largest number there is");
        var ledger = new MountainLedger { quota = 1, fullCrew = true, timeBonus = 300 };
        for (int i = 0; i < 4; i++) ledger.RecordDelivery(new CargoItem { id = i, typeId = "crate", value = most - 7, carrierId = i });
        var settled = ledger.Settle(new[] { 0, 1, 2, 3 }, config);
        Check(settled.teamTotal == most && settled.surplus == most - 1 && settled.pay.Sum(p => (long)p.paid) == most - 1 && settled.pay.Max(p => p.paid) - settled.pay.Min(p => p.paid) <= 1,
            "a fortune is split to the dollar");

        var random = new Random(3);
        bool exact = true, fair = true;
        for (int i = 0; i < 200000; i++)
        {
            int Any() => random.Next(4) switch { 0 => 0, 1 => random.Next(10), 2 => random.Next(5000), _ => most - random.Next(3) };
            var weights = Enumerable.Range(0, random.Next(1, 9)).Select(_ => Any()).ToArray();
            int amount = Any();
            var parts = MountainLedger.Split(amount, weights);
            exact &= parts.Sum(p => (long)p) == amount && parts.All(p => p >= 0);
            long sum = weights.Sum(w => (long)w);
            for (int w = 0; w < weights.Length; w++) fair &= sum == 0 || weights[w] > 0 && Math.Abs(parts[w] - (decimal)amount * weights[w] / sum) < 1 || parts[w] == 0;
        }
        Check(exact && fair, "200,000 splits of all sizes add up, and nobody is a dollar off or paid for nothing");
        var wallet = new Wallet(most - 5);
        wallet.Add(100);
        Check(wallet.balance == most && !wallet.TrySpend(-1) && wallet.TrySpend(most) && wallet.balance == 0, "a wallet fills up and doesn't roll over");
    }

    static byte[] FileOf(TeamRun run) => RunSave.Write(RunSave.Pack(run, run.state.players.Select(p => new SavedSeat { token = "token" + p.id, name = "P" + p.id, color = p.id }).ToList()), new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc));

    /// <summary>At the garage after a mountain, with some of everything.</summary>
    static TeamRun Lived()
    {
        var run = new TeamRun(RunMode.Endless, 7, new[] { 0, 1, 2 });
        foreach (var p in run.state.players) p.wallet = new Wallet(2000);
        RunRequest Ask(RunRequestKind kind, int a = 0, int target = 0) => new RunRequest { kind = kind, a = a, target = target };
        run.Handle(0, Ask(RunRequestKind.Buy, (int)ModKind.Winch));
        run.Handle(0, Ask(RunRequestKind.Fit, 1));
        run.Handle(1, Ask(RunRequestKind.Buy, (int)ModKind.RocketBooster));
        run.TryStartMountain(DriveTimes);
        run.TryLeaveCamp();
        run.TryTakeSpare(2, SparePart.Door);
        run.TryTotalCar(1);
        while (run.state.phase != RunPhase.QuotaCheck)
        {
            foreach (var p in run.state.players) run.TryArrive(p.id);
            run.TryLeaveCamp();
        }
        run.Handle(0, Ask(RunRequestKind.ChipIn, run.state.ledger.Shortfall(run.state.config)));
        run.TrySettle();
        run.garages[2].damage.brakeFade = 1f;
        run.Handle(0, Ask(RunRequestKind.PledgeRepair, 10, 2));
        return run;
    }

    /// <summary>Someone's own changes to the file, with the checksum put right. Whatever is let in must be playable.</summary>
    static void ForgedSaves()
    {
        Console.WriteLine("Audit: saves that somebody has changed");
        byte[] good = FileOf(Lived());
        if (RunSave.Read(good, out _) != RunSave.Result.Ok) { Check(false, "the unchanged one loads"); return; }
        var random = new Random(9);
        int let = 0, broke = 0;
        string first = "";
        for (int i = 0; i < 20000; i++)
        {
            byte[] bad = (byte[])good.Clone();
            for (int n = random.Next(1, 4); n > 0; n--) bad[random.Next(12, bad.Length - 32)] = (byte)(random.Next(3) == 0 ? 255 : random.Next(256));
            SHA256.HashData(bad.AsSpan(0, bad.Length - 32)).CopyTo(bad, bad.Length - 32);
            if (RunSave.Read(bad, out var saved) != RunSave.Result.Ok) continue;
            let++;
            try
            {
                saved.Describe();
                PlayOn(saved.run, random);
            }
            catch (Exception e)
            {
                if (broke++ == 0) first = $" ({i}: {e.GetType().Name}: {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault()})";
            }
        }
        Check(let > 1000 && broke == 0, $"of {let} that were let in, {broke} went wrong later{first}");
    }

    static void PlayOn(TeamRun run, Random random)
    {
        var s = run.state;
        foreach (var p in s.players.ToList()) run.TryDisconnect(p.id);
        foreach (var p in s.players.ToList()) run.TryConnect(p.id);
        for (int i = 0; i < 20; i++) Ask();
        run.TryStartMountain(DriveTimes);
        for (int i = 0; i < 12 && !s.IsOver && s.phase != RunPhase.Garage; i++)
        {
            Ask();
            if (s.board.Count > 0) s.TryTakeFromBoard(Pick(), s.board[0].id);
            s.TickEscorts(1f, (a, b) => 1f);
            if (random.Next(5) == 0) run.TryTotalCar(Pick());
            run.TryStrip(Pick(), Pick());
            run.TryFitSpare(Pick());
            run.TryLeaveCamp();
            foreach (var p in s.players.ToList()) run.TryArrive(p.id);
            foreach (var c in s.cargo.ToList()) s.TryDeliver(c.carrierId, c.id);
            run.TrySettle();
            RunCodec.Read(RunCodec.Write(run));
        }
        RunAwards.For(run);
        int Pick() => s.players[random.Next(s.players.Count)].id;
        void Ask() => run.Handle(Pick(), new RunRequest { kind = (RunRequestKind)random.Next(12), a = random.Next(-1, 12), b = random.Next(3), target = Pick() });
    }

    /// <summary>A save with a name in it that isn't clean is refused, so whatever anyone calls themselves has to come out clean.</summary>
    static void OddNames()
    {
        Console.WriteLine("Audit: saving with odd names in the crew");
        var random = new Random(4);
        string[] bits = { "<b>", "<", ">", " ", "a", "Ann", "\uD83D", "\uDE00", "\uD83D\uDE00", "\u0301", "\u200D", "\u3164", "\n", "é", "Player 1", "(2)", "\uFB01", "ß", "\uD835\uDC00", "0", "\0", "漢字", "\u202E" };
        string bad = null;
        for (int i = 0; i < 50000 && bad == null; i++)
        {
            var roster = new PlayerRoster();
            string name = string.Concat(Enumerable.Range(0, random.Next(1, 12)).Select(_ => bits[random.Next(bits.Length)]));
            for (ulong c = 0; c < 4; c++) roster.Sit(c, "t" + c, "", name);
            if (i % 100 > 0)
            {
                if (roster.Names.Any(n => PlayerNames.Clean(n) != n)) bad = name;
                continue;
            }
            var run = new TeamRun(RunMode.Season, 1, new[] { 0, 1, 2, 3 });
            if (RunSave.Read(RunSave.Write(RunSave.Pack(run, roster.Save(run.garages.ContainsKey)), DateTime.UtcNow), out _) != RunSave.Result.Ok) bad = name;
        }
        Check(bad == null, "nobody's name keeps a season from being saved" + (bad == null ? "" : ": " + string.Join(" ", bad.Select(c => ((int)c).ToString("X4")))));
    }

    static void BadDisk()
    {
        Console.WriteLine("Audit: a disk that is full or can't be written");
        // Root may write anywhere, and mustn't be let near /dev/full.
        if (OperatingSystem.IsWindows() || Environment.UserName == "root" || !File.Exists("/dev/full")) { Console.WriteLine("  skip  not on this machine"); return; }
        string folder = Path.Combine(Path.GetTempPath(), "downhill-audit-" + Guid.NewGuid().ToString("N"));
        const UnixFileMode all = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        try
        {
            Directory.CreateDirectory(folder);
            var file = new RunSaveFile(Path.Combine(folder, "season.save"));
            byte[] With(int money)
            {
                var run = Lived();
                run.state.players[0].wallet = new Wallet(money);
                return FileOf(run);
            }
            int Money() => file.Look().saved?.run.state.players[0].wallet.balance ?? -1;
            file.Write(With(11));
            file.Write(With(12));

            File.CreateSymbolicLink(file.Path + ".tmp", "/dev/full"); // every write to it says that the disk is full
            string said = file.Write(With(13));
            Check(!string.IsNullOrEmpty(said) && Money() == 12 && file.Look().problem == "", "with a full disk it says so, and the last save is still good");
            File.Delete(file.Path + ".tmp");
            Check(file.Write(With(14)) == null && Money() == 14, "and with room again it saves");

            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            Check(!string.IsNullOrEmpty(file.Write(With(15))) && Money() == 14, "in a folder that can't be written it says so, and the last save is still good");
            Check(!string.IsNullOrEmpty(file.Delete()) && Money() == 14, "nor can it be deleted, which it says too");
            File.SetUnixFileMode(folder, all);

            File.SetUnixFileMode(file.Path, UnixFileMode.None);
            Check(file.Look().problem.Contains("opened") && file.Look().saved != null, "a save that can't be opened gives the backup");
            Check(file.Write(With(16)) == null && Money() == 16 && File.Exists(file.AsidePath), "and is moved aside, not lost, by the next one");
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                File.SetUnixFileMode(folder, all);
                Directory.Delete(folder, true);
            }
        }
    }
}
