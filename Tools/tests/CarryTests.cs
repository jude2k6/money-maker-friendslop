// Tests for knocking cargo about (Assets/Scripts/Rules/Economy/CargoImpact.cs) and carrying it (OnFoot/CarryMath.cs).
using System;
using Downhill.OnFoot;
using Downhill.Rules.Economy;

static class CarryTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static bool Near(float a, float b) => Math.Abs(a - b) < 1e-4f;

    static float After(string type, float knock, bool stowed)
    {
        var item = new CargoItem { typeId = type };
        item.ApplyImpact(CargoImpact.Severity(knock, stowed));
        return item.condition;
    }

    public static int Run()
    {
        Console.WriteLine("Cargo knocks");
        Check(After("wedding_cake", 2.9f, false) == 1f && After("wedding_cake", 3.9f, true) == 1f, "small knocks don't hurt even a cake");
        Check(Near(CargoImpact.Severity(CargoImpact.HardCrash, false), 1f) && Near(CargoImpact.Severity(CargoImpact.HardCrash, true), 1f), "a hard crash is severity 1, loose or stowed");
        Check(CargoImpact.Severity(20f, true) > 1f, "and a worse one is more");
        Check(CargoImpact.Severity(6f, true) < CargoImpact.Severity(6f, false), "stowed cargo is a little safer than loose");
        Check(After("china", 4.4f, false) < .9f && After("china", 4.4f, false) > .7f, "dropping china from arm height chips it");
        Check(After("china", 14f, true) == 0f && Near(After("crate", 14f, true), .5f), "a hard crash destroys china and halves a crate");
        Check(After("log", 9f, false) > After("crate", 9f, false), "a log shrugs off more than a crate");
        Check(CargoImpact.Severity(float.NaN, false) == 0f && CargoImpact.Severity(-5f, true) == 0f, "nonsense from the physics does nothing");

        Console.WriteLine("Carrying");
        Check(CarryMath.SpeedShare(0) == 1 && CarryMath.SpeedShare(float.NaN) == 1, "empty arms don't slow anyone");
        bool slower = true;
        foreach (var a in CargoCatalogue.All)
            foreach (var b in CargoCatalogue.All)
                slower &= a.weightKg <= b.weightKg || CarryMath.SpeedShare(a.weightKg) <= CarryMath.SpeedShare(b.weightKg);
        Check(slower && CarryMath.SpeedShare(40) < .8f, "heavier cargo is slower");
        Check(CarryMath.SpeedShare(5000) == .25f, "but nobody is ever stuck");
        Handling();
        Check(CarryMath.Rank(.4f, 1) < CarryMath.Rank(.8f, 1), "facing two things, Use picks the nearer");
        Check(CarryMath.Rank(.6f, 1) < CarryMath.Rank(.4f, -1), "but a thing behind you loses to one in front");
        Check(CarryMath.Rank(1.2f, 1) > CarryMath.Rank(.2f, -1), "unless it is much nearer");
        Check(Near(CarryMath.HoldHeight(.82f), .57f) && CarryMath.HoldHeight(1.6f) == .25f && CarryMath.HoldHeight(.1f) == .8f, "arms go round the middle, and tall things stay off the ground");
        Check(CarryMath.SolidFrom(.57f, 1.4f, .8f) == .57f, "a held crate is solid all the way down");
        Check(Near(CarryMath.SolidFrom(.25f, 1.9f, 1f), .6f), "a big low item doesn't catch on the slope ahead");
        Check(Near(CarryMath.SolidFrom(.3f, .7f, 2f), .5f) && CarryMath.SolidFrom(.8f, .9f, 2f) == .8f, "and there is always something solid left");
        return failures;
    }

    const float JumpSpeed = 4.2f, KnockDown = 7f, Gravity = 9.81f; // as PlayerWalker has them

    static void Handling()
    {
        // kg, walking m/s, jump m, acceleration, turning, knocked down m/s, stumbles m/s
        var table = new[]
        {
            new[] { 0f, 4.8f, .90f, 30f, 720f, 7.0f, 5.25f }, new[] { 25f, 3.8f, .64f, 24f, 576f, 6.5f, 4.8f },
            new[] { 30f, 3.7f, .60f, 23f, 554f, 6.4f, 4.8f }, new[] { 40f, 3.4f, .54f, 21f, 514f, 6.2f, 4.6f },
            new[] { 80f, 2.7f, .39f, 17f, 400f, 5.5f, 4.1f }, new[] { 110f, 2.3f, .32f, 14f, 343f, 5.1f, 3.8f },
            new[] { 250f, 1.4f, .17f, 9f, 206f, 3.8f, 2.9f },
        };
        bool matches = true, falls = true;
        CarryHandling before = CarryMath.Handling(0);
        foreach (var row in table)
        {
            var h = CarryMath.Handling(row[0]);
            float height = JumpSpeed * h.jump * JumpSpeed * h.jump / (2 * Gravity);
            matches &= Math.Abs(4.8f * h.speed - row[1]) < .06f && Math.Abs(height - row[2]) < .006f && Math.Abs(30 * h.acceleration - row[3]) < .55f
                && Math.Abs(720 * h.turn - row[4]) < 1f && Math.Abs(KnockDown * h.balance - row[5]) < .06f && Math.Abs(KnockDown * h.balance * WalkMath.StumbleShare - row[6]) < .06f;
            falls &= h.speed <= before.speed && h.jump <= before.jump && h.acceleration <= before.acceleration && h.turn <= before.turn && h.balance <= before.balance;
            before = h;
        }
        Check(matches, "each load jumps, walks, turns and keeps its feet as planned");
        Check(falls, "and more weight is never better at any of it");
        var none = CarryMath.Handling(0);
        var odd = CarryMath.Handling(float.NaN);
        Check(none.speed == 1 && none.jump == 1 && none.acceleration == 1 && none.turn == 1 && none.balance == 1 && odd.jump == 1 && CarryMath.Handling(-5).jump == 1, "empty arms change nothing");
        var most = CarryMath.Handling(5000);
        Check(Near(30 * most.acceleration, 8) && Near(720 * most.turn, 180) && most.jump > 0, "and even the heaviest thing can be got moving and turned");

        bool steady = true;
        for (int kg = 0; kg <= 500; kg += 5)
        {
            var h = CarryMath.Handling(kg);
            float landing = JumpSpeed * h.jump + Gravity * .02f; // up to one physics tick late
            steady &= !WalkMath.Stumbles(landing, 0, KnockDown * h.balance) && !WalkMath.KnocksDown(landing, 0, KnockDown * h.balance);
        }
        Check(steady, "nobody stumbles from their own jump on flat ground, whatever they carry");
        Check(WalkMath.Stumbles(3.5f, 0, KnockDown * CarryMath.Handling(250).balance) && !WalkMath.Stumbles(3.5f, 0, KnockDown), "but a small drop with a piano does it");
    }
}
