// Tests for what the networking leans on: who counts as here, what leaving does to a run, and requests no menu would send.
using System;
using System.Linq;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;
using Downhill.Rules.Economy;

static class NetworkAuditTests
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
        Seats();
        LeavingEndsAStage();
        BadRequests();
        SendingInput();
        return failures;
    }

    static void Seats()
    {
        Console.WriteLine("Networking: how many are here");
        var roster = new PlayerRoster();
        Check(roster.Here == 0, "nobody at first");
        for (ulong c = 0; c < 3; c++) roster.Sit(c, "p" + c);
        roster.Sit(3, "p3");
        Check(roster.Here == PlayerRoster.Colors, "someone let in takes the last place at once, so a second one in the same frame finds it full");
        roster.Leave(3);
        roster.Leave(3);
        roster.Leave(99);
        Check(roster.Here == 3, "leaving gives it back, once, and someone who was refused had none");
        roster.LeaveUnless(c => c != 1);
        Check(roster.Here == 2 && roster.PlayerOf(1) == PlayerRoster.Nobody && roster.Sit(1, "p1") == 1, "a connection that went unnoticed gives its seat back, and they still get their own id");
        roster.Sit(2, "p2");
        Check(roster.Here == 3, "a connection never has two");
        roster.Restore(roster.Save(id => id != 1));
        Check(roster.Here == 3, "going on with a saved run keeps everyone's");
    }

    static void LeavingEndsAStage()
    {
        Console.WriteLine("Networking: leaving ends a stage");
        var run = new TeamRun(RunMode.Endless, 42, new[] { 0, 1 });
        run.TryStartMountain(new[] { 90.0, 90.0, 90.0 });
        run.TryLeaveCamp();
        run.TryConnect(5);
        run.TryArrive(0);
        uint before = run.BuildInWorld(5).packed;
        var damage = run.DamageInWorld(5);
        Check(run.TryDisconnect(1) && run.state.phase == RunPhase.AtCamp, "the last one on the road drops out, and the rest are in");
        Check(run.garages[5].hasLoaner && run.BuildInWorld(5).packed != before && run.DamageInWorld(5) != damage, "so a newcomer has another car now, which has to be put in the world");
    }

    static void SendingInput()
    {
        Console.WriteLine("Networking: how often the controls are sent");
        int InASecond(int fps, bool changing)
        {
            int sent = 0;
            double last = -1;
            for (int i = 0; i < fps; i++)
            {
                double now = i / (double)fps;
                if (!InputWatch.ShouldSend(changing, (float)(now - last))) continue;
                sent++;
                last = now;
            }
            return sent;
        }
        Check(InASecond(30, true) == 30 && InASecond(60, true) == 60, "a moving stick is sent every frame at 30 and 60 fps");
        Check(InASecond(144, true) <= 72 && InASecond(500, true) <= 67, "and not much more often at a high frame rate");
        Check(InASecond(500, false) >= 19 && InASecond(500, false) <= 21, "one held still, 20 times a second");
        Check(InputWatch.ShouldSend(true, 0.05f) && !InputWatch.ShouldSend(false, 0.03f), "a key pressed after a pause goes at once");
    }

    static void BadRequests()
    {
        Console.WriteLine("Networking: requests no menu would send");
        var random = new Random(7);
        int[] odd = { int.MinValue, -1, 0, 1, 2, 3, 5, 7, 100, 255, int.MaxValue };
        string broke = null;
        bool rich = false;
        for (int i = 0; i < 300 && broke == null; i++)
        {
            var run = new TeamRun(RunMode.Endless, (ulong)i, new[] { 0, 1, 2 });
            if (i % 3 > 0) run.TryStartMountain(new[] { 90.0, 90.0, 90.0 });
            if (i % 3 > 1) { run.TryLeaveCamp(); run.TryArrive(0); run.TryArrive(1); }
            run.TryDisconnect(2);
            int money = run.state.players.Sum(p => p.wallet.balance);
            for (int n = 0; n < 60 && broke == null; n++)
            {
                int Any() => odd[random.Next(odd.Length)];
                int who = random.Next(-1, 5);
                var ask = new RunRequest { kind = (RunRequestKind)random.Next(256), target = Any(), a = Any(), b = Any() };
                if (n % 2 == 0) ask.kind = (RunRequestKind)random.Next(12);
                try
                {
                    var result = run.Handle(who, ask);
                    if (result == GarageResult.Ok && (who < 0 || who > 1)) broke = $"player {who} isn't here, but {ask.kind} was allowed";
                }
                catch (Exception e) { broke = $"{ask.kind} target {ask.target} a {ask.a} b {ask.b}: {e.GetType().Name}"; }
                rich |= run.state.players.Sum(p => p.wallet.balance) > money || run.state.players.Any(p => p.wallet.balance < 0);
            }
        }
        Check(broke == null, "none of them breaks the host, and those who aren't here get nothing" + (broke == null ? "" : ": " + broke));
        Check(!rich, "nobody gets money out of them, or owes any");
    }
}
