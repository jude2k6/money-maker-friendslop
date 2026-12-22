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
        return failures;
    }
}
