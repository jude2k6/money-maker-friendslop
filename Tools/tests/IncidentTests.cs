// Tests for the incident report: that it is true, and stays small. No UnityEngine dependency, run with Tools/run-tests.sh.
using System;
using System.Linq;
using Downhill.Rules.Economy;
using Downhill.Rules.Run;

static class IncidentTests
{
    const int Nobody = CargoItem.Nobody;
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine($"  {(ok ? "pass" : "FAIL")}  {what}");
        if (!ok) failures++;
    }

    static CargoItem Item(int id, string type = "piano", int value = 900) => new CargoItem { id = id, typeId = type, value = value, carrierId = 0 };

    static void Deliver(MountainLedger ledger, CargoItem item, int escort = 0) => ledger.RecordDelivery(item, escort);

    static string Say(IncidentReport r, int at = 0) => RunText.Describe(r.incidents[at], Nobody);

    public static int Run()
    {
        failures = 0;
        Losses();
        Damage();
        Runaways();
        Wrecks();
        Limits();
        Words();
        return failures;
    }

    static void Losses()
    {
        Console.WriteLine("Incident report: losses");
        var log = new IncidentLog(0);
        log.Held(Item(1), 1);
        log.LetGo(1, new Blame(Cause.Goat), 10f);
        Check(Say(log.Finish(new MountainLedger())) == "Piano, $900. Last held by Player 2. Cause: goat.", "a piano lost to a goat");

        log = new IncidentLog(0);
        log.Held(Item(1), 1);
        log.LetGo(1, new Blame(Cause.Goat), 10f);
        log.Held(Item(1), 2);
        log.LetGo(1, null, 20f);
        var lost = log.Finish(new MountainLedger()).incidents[0];
        Check(lost.holder == 2 && lost.cause == Cause.LeftBehind, "picked up and put down again, it was left behind, and not the goat's doing");
        log.LetGo(1, new Blame(Cause.Cow), 21f);
        Check(log.Finish(new MountainLedger()).incidents[0].cause == Cause.LeftBehind, "what hits it afterwards took it off nobody");

        log = new IncidentLog(0);
        log.Held(Item(1), 1);
        log.LetGo(1, new Blame(Cause.Unknown), 10f);
        Check(Say(log.Finish(new MountainLedger())).EndsWith("Cause: unknown."), "without a record the cause is unknown");
        Check(new IncidentLog(0).Finish(new MountainLedger()).incidents.Count == 0, "nothing carried, nothing to report");
    }

    static void Damage()
    {
        Console.WriteLine("Incident report: damage");
        var ledger = new MountainLedger();
        var log = new IncidentLog(0);
        var piano = Item(1);
        log.Held(piano, 0);
        Deliver(ledger, piano, escort: 90);
        Check(log.Finish(ledger).incidents.Count == 0, "handed in whole, there is nothing to say, whatever the escort pay");

        ledger = new MountainLedger();
        piano.condition = 0.5f;
        log.Damaged(1, new Blame(Cause.Tree), 150f, 5f);
        log.Damaged(1, new Blame(Cause.DrivenCar, 3), 120f, 6f);
        log.Damaged(1, new Blame(Cause.DrivenCar, 3), 180f, 7f);
        Deliver(ledger, piano);
        var hurt = log.Finish(ledger).incidents.Single();
        Check(hurt.kind == IncidentKind.Damaged && hurt.dollars == 450 && hurt.cause == Cause.DrivenCar && hurt.by == 3, "damage goes to what did the most of it, and costs what the ledger says");

        log = new IncidentLog(0);
        log.Held(piano, 0);
        log.Damaged(1, new Blame(Cause.Tree), 100f, 5f);
        Check(log.Finish(ledger).incidents.Single().cause == Cause.Unknown, "if most of it was never seen, the tree isn't blamed for the lot");

        log = new IncidentLog(0);
        log.Held(piano, 0);
        log.LetGo(1, new Blame(Cause.Boulder), 5f);
        log.Damaged(1, new Blame(Cause.Ground), 450f, 6f);
        Check(log.Finish(ledger).incidents.Single().cause == Cause.Boulder, "breaking on the ground after being knocked off is down to what knocked it off");
        log = new IncidentLog(0);
        log.Held(piano, 0);
        log.LetGo(1, new Blame(Cause.Boulder), 5f);
        log.Damaged(1, new Blame(Cause.Ground), 450f, 5f + IncidentLog.Tumbling + 1f);
        Check(log.Finish(ledger).incidents.Single().cause == Cause.Ground, "but not for ever");

        ledger = new MountainLedger();
        var sofa = Item(2, "sofa");
        sofa.partnerId = 1;
        sofa.condition = 0.5f;
        log = new IncidentLog(0);
        log.Held(sofa, 0, 1);
        Deliver(ledger, sofa);
        var shared = log.Finish(ledger).incidents.Single();
        Check(shared.dollars == 450 && shared.holder == 0 && shared.partner == 1 && RunText.Describe(shared, 1).Contains("Last held by Player 1 and Player 2 (you)"), "two-car cargo is counted once, and names both");
    }

    static void Runaways()
    {
        Console.WriteLine("Incident report: runaways");
        var log = new IncidentLog(0);
        var pig = Item(1, "pig", 300);
        log.Held(pig, 0);
        log.Damaged(1, new Blame(Cause.Cow), 150f, 5f);
        log.Bolted(1, new Blame(Cause.Cow), 5f);
        Check(Say(log.Finish(new MountainLedger())) == "Crated pig, $300. Broke out and is still at large. Last held by Player 1. Cause: cow.", "a pig that was never caught");
        log.Held(pig, 1);
        pig.condition = 0.5f;
        pig.payPercent = 70;
        pig.carrierId = 1;
        var ledger = new MountainLedger();
        Deliver(ledger, pig);
        var caught = log.Finish(ledger).incidents.Single();
        Check(caught.kind == IncidentKind.CaughtAgain && caught.dollars == 195 && caught.cause == Cause.Cow && caught.holder == 1, "and one that was");
    }

    static void Wrecks()
    {
        Console.WriteLine("Incident report: wrecks");
        var log = new IncidentLog(0);
        log.Held(Item(1), 0);
        log.Wrecked(0, 2, new Blame(Cause.LoggingTruck), 5f);
        log.LetGo(1, null, 5.1f);
        var report = log.Finish(new MountainLedger());
        Check(report.incidents.Count == 2 && report.incidents[0].cause == Cause.LoggingTruck, "what a wreck spills is down to what wrecked it");
        Check(Say(report, 1) == "Player 1's car, totalled. Player 3 was driving. Cause: logging truck.", "a borrowed car names who was at the wheel");
        log = new IncidentLog(0);
        log.Wrecked(0, Nobody, new Blame(Cause.Unknown), 5f);
        Check(Say(log.Finish(new MountainLedger())) == "Player 1's car, totalled. Nobody was driving. Cause: unknown.", "a wreck with nobody in it blames nobody");
    }

    static void Limits()
    {
        Console.WriteLine("Incident report: limits");
        var log = new IncidentLog(4);
        for (int i = 0; i < 1000; i++)
        {
            log.Held(Item(i, "wedding_cake", 100 + i), i % 8);
            for (int c = 0; c < 20; c++) log.Damaged(i, new Blame(Cause.DrivenCar, c), 1f, i);
            log.Wrecked(i % 8, i % 8, new Blame(Cause.Fall), i);
        }
        var report = log.Finish(new MountainLedger());
        Check(report.incidents.Count == IncidentLog.ShownCargo + IncidentLog.ShownWrecks && report.more == IncidentLog.MostItems + IncidentLog.MostWrecks - report.incidents.Count, "only the worst are shown, and the rest counted");
        Check(report.incidents[0].dollars == 100 + IncidentLog.MostItems - 1, "the dearest first");
        var bytes = report.Write();
        var copy = IncidentReport.Read(bytes);
        Check(bytes.Length < 512 && copy.mountain == 4 && copy.more == report.more && copy.incidents.SequenceEqual(report.incidents), $"it arrives as it was sent, in {bytes.Length} bytes");
        Check(IncidentReport.Read(new byte[0]) == null && IncidentReport.Read(null) == null, "no bytes is no report");
    }

    static void Words()
    {
        Console.WriteLine("Incident report: words");
        var remarks = Enum.GetValues<Cause>().Select(c => new Incident { cause = c, typeId = "piano", kind = IncidentKind.Lost, by = 2 })
            .Select(i => (says: RunText.Describe(i, 0), remark: RunText.Remark(new IncidentReport { incidents = { i } }))).ToList();
        Check(remarks.All(r => r.says.Length > 0 && r.remark.Length > 0), "every cause has words and a remark");
        Check(RunText.Remark(new IncidentReport()).Length > 0, "and so does a clean run");
        Check(Enum.GetValues<StyleMove>().All(m => RunText.Stunt(1, m, 5, 1).Contains("$5") && RunText.Stunt(1, m, 5, 0).StartsWith("Player 2")), "every stunt has words");
        var pig = new CargoItem { typeId = "pig", uncrated = true };
        Check(CargoCatalogue.All.All(t => RunText.Name(new CargoItem { typeId = t.id }) == t.name) && CargoCatalogue.All.Where(t => t.live).All(t => RunText.Name(new CargoItem { typeId = t.id, uncrated = true }) != t.name)
            && RunText.Name(pig) == "Uncrated pig", "every animal has a name out of its crate");
    }
}
