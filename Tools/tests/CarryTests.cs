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
        Check(CarryMath.Rank(.4f, 1) < CarryMath.Rank(.8f, 1), "facing two things, Use picks the nearer");
        Check(CarryMath.Rank(.6f, 1) < CarryMath.Rank(.4f, -1), "but a thing behind you loses to one in front");
        Check(CarryMath.Rank(1.2f, 1) > CarryMath.Rank(.2f, -1), "unless it is much nearer");
        Check(Near(CarryMath.HoldHeight(.82f), .57f) && CarryMath.HoldHeight(1.6f) == .25f && CarryMath.HoldHeight(.1f) == .8f, "arms go round the middle, and tall things stay off the ground");
        Check(CarryMath.SolidFrom(.57f, 1.4f, .8f) == .57f, "a held crate is solid all the way down");
        Check(Near(CarryMath.SolidFrom(.25f, 1.9f, 1f), .6f), "a big low item doesn't catch on the slope ahead");
        Check(Near(CarryMath.SolidFrom(.3f, .7f, 2f), .5f) && CarryMath.SolidFrom(.8f, .9f, 2f) == .8f, "and there is always something solid left");
        return failures;
    }
}
