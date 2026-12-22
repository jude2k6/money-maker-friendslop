// Tests for the shared game-rule types (Assets/Scripts/Rules/Core).
using System;
using System.Linq;
using Downhill.Rules;

static class CoreTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        Console.WriteLine("Wallet and seeded random");
        var w = new Wallet(100);
        Check(!w.TrySpend(101) && w.balance == 100, "overspending is refused and takes nothing");
        Check(w.TrySpend(100) && w.balance == 0, "spending the lot works");
        Check(!w.TrySpend(-5) && w.balance == 0, "a negative cost can't mint money");
        w.Add(int.MaxValue); w.Add(10);
        Check(w.balance == int.MaxValue, "a huge payout doesn't overflow");

        // Published SplitMix64 reference value for seed 0.
        Check(new SeededRandom(0).NextULong() == 0xE220A8397B1DCDAFUL, "matches the SplitMix64 reference");
        var r = new SeededRandom(7);
        var ints = Enumerable.Range(0, 5000).Select(_ => r.Range(-2, 3)).ToArray();
        Check(ints.Min() == -2 && ints.Max() == 2, "integer range covers min up to but not including max");
        var floats = Enumerable.Range(0, 5000).Select(_ => r.Value()).ToArray();
        Check(floats.Min() >= 0f && floats.Max() < 1f, "value stays in 0..1");
        Check(SeededRandom.Stream(7, 1).NextULong() != SeededRandom.Stream(7, 2).NextULong(), "streams differ");

        Console.WriteLine("Weight balance");
        bool Near(float a, float b) => Math.Abs(a - b) < 0.001f * Math.Max(1f, Math.Abs(b));
        var car = new LoadBalance { mass = 1200, y = 0.15f, inertiaX = 1600, inertiaY = 1850, inertiaZ = 400 };
        LoadBalance With(params Weight[] weights) => LoadBalance.Combine(car, weights);
        var empty = With();
        Check(Near(empty.mass, 1200) && Near(empty.y, 0.15f) && Near(empty.inertiaX, 1600) && Near(empty.FrontShare(1.3f, -1.3f), 0.5f), "an empty car is unchanged and level");
        var rear = With(new Weight(300, 0, 0.15f, -1.5f));
        Check(Near(rear.mass, 1500) && Near(rear.z, -0.3f), "300 kg at the back moves the balance 0.3 m back");
        // Two bodies about their shared centre: m1 m2 / (m1 + m2) d² = 240 x 2.25 = 540.
        Check(Near(rear.inertiaX, 2140) && Near(rear.inertiaY, 2390) && Near(rear.inertiaZ, 400), "and makes it slower to pitch and turn, but not to roll");
        Check(rear.FrontShare(1.3f, -1.3f) < 0.4f, "and takes weight off the front wheels");
        Check(With(new Weight(200, -0.8f, 0.5f, 0)).RightShare(0.95f) < 0.5f && With(new Weight(200, 0, 1.8f, 0)).y > 0.35f, "side and roof loads shift it sideways and up");
        Check(Near(With(new Weight(300, 0, 0.15f, -1.5f), new Weight(300, 0, 0.15f, 1.5f)).z, 0), "matching loads front and back balance");
        Check(Near(With(new Weight(300, 1, 1, 1), new Weight(-300, 1, 1, 1)).inertiaY, 1850), "taking a weight off undoes it exactly");
        var gutted = With(new Weight(-5000, 0, 0, 0));
        Check(gutted.mass > 0 && gutted.inertiaX > 0, "removing too much can't make mass negative");
        Check(Near(With(new Weight(float.NaN, 0, 0, 0)).mass, 1200), "a broken weight is ignored");
        return failures;
    }
}
