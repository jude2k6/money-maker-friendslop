// Tests for branches catching cargo (Cargo/CargoSnag.cs), clearing parts away (Cars/Leftovers.cs) and riding things (OnFoot/SledMath.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.OnFoot;

static class SalvageTests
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
        Branches();
        Clearing();
        Sleds();
        return failures;
    }

    static void Branches()
    {
        Console.WriteLine("Branches");
        const float dt = 0.02f, reach = CargoSnag.BranchReach;
        // Drive past a trunk 2 m to the right with an item that sticks out 0.8 m.
        int passes = 0;
        float gap = 0f;
        for (float z = -10f; z < 10f; z += 15f * dt)
            if (CargoSnag.Passes(2f, -z, 0f, 15f, dt, 0.8f, out float g)) { passes++; gap = g; }
        Check(passes == 1 && Math.Abs(gap - 1.2f) < 1e-3f, "each tree is passed exactly once, by the right distance");
        Check(!CargoSnag.Passes(1f, 0f, 0f, 0f, dt, 0.8f, out _) && !CargoSnag.Passes(1f, 0f, float.NaN, 0f, dt, 0.8f, out _), "a parked car passes nothing");
        Check(CargoSnag.Bite(4f, 0f, reach) == 0f && CargoSnag.Bite(20f, reach, reach) == 0f && CargoSnag.Bite(float.NaN, 0f, reach) == 0f, "creeping past, or keeping clear, is safe");
        Check(CargoSnag.Bite(20f, 0.2f, reach) > CargoSnag.Bite(10f, 0.2f, reach) && CargoSnag.Bite(10f, 0.2f, reach) > CargoSnag.Bite(10f, 1f, reach), "faster and nearer is worse");
        Check(CargoSnag.Bite(8f, 0.8f, reach) < 6f && CargoSnag.Bite(15f, 0.3f, reach) > 6f, "a brush holds, and scraping a trunk at speed takes it off the roof");
        Check(CargoSnag.Tug(100f, 40f) / 1200f < 0.2f, "a crate never stops a car");
    }

    static void Clearing()
    {
        Console.WriteLine("Clearing parts away");
        var remove = new List<int>();
        Leftovers.Part Part(float distance, float alone, bool mod = false) => new Leftovers.Part { distance = distance, alone = alone, mod = mod };
        Leftovers.Find(new[] { Part(10, 9999), Part(200, 60), Part(200, 200), Part(200, 200, true), Part(200, 9999, true) }, remove);
        Check(remove.SequenceEqual(new[] { 2, 4 }), "old ones go, mods later, and never one with a player near");
        var many = Enumerable.Range(0, 40).Select(i => Part(200, i, mod: i == 39)).ToList();
        Leftovers.Find(many, remove);
        Check(remove.Count == 40 - Leftovers.Most && remove.Contains(38) && !remove.Contains(39) && !remove.Contains(0), "too many, and the oldest go first, but not the mod");
        Leftovers.Find(Enumerable.Range(0, 100).Select(i => Part(20, 9999)).ToList(), remove);
        Check(remove.Count == 0, "a heap at someone's feet all stays");
        many = Enumerable.Range(0, 50).Select(i => Part(i < 35 ? 5 : 500, 1)).ToList();
        Leftovers.Find(many, remove);
        Check(remove.Count == 15 && remove.All(i => i >= 35), "over the limit, only the far ones go");
    }

    static void Sleds()
    {
        Console.WriteLine("Riding what was lying around");
        const float dt = 0.02f, g = 9.81f;
        // The physics adds gravity after each step.
        (float along, float across) Ride(RideKind kind, float grade, float seconds, float along = 0f, float across = 0f, float paddle = 0f, float brake = 0f, bool sideways = false)
        {
            float cos = 1f / (float)Math.Sqrt(1 + grade * grade), pull = g * grade * cos;
            for (float t = 0; t < seconds; t += dt)
            {
                SledMath.Slide(SledSpec.Of(kind), ref along, ref across, sideways ? 0f : pull, sideways ? pull : 0f, g * cos, paddle, brake, dt);
                if (sideways) across += pull * dt;
                else along += pull * dt;
            }
            return (along, across);
        }
        foreach (RideKind kind in Enum.GetValues(typeof(RideKind)))
        {
            float top = Ride(kind, 0.25f, 120f).along, flat = Ride(kind, 0f, 60f, 15f).along;
            Check(top > 9f && top < 25f && flat == 0f && Math.Abs(Ride(kind, 0.02f, 5f).along) < 1e-5f,
                $"a {SledSpec.Of(kind).name} does {top:F0} m/s down a steep trail, and stops on the flat");
            Check(Ride(kind, 0.33f, 120f, sideways: true).across < Ride(kind, 0.33f, 120f).along, "and is no faster turned sideways, on the steepest there is");
        }
        Check(Ride(RideKind.Sled, 0f, 3f, paddle: 1f).along > 1.5f, "paddling gets one going on the flat");
        Check(Ride(RideKind.Sled, 0.2f, 10f, 12f, brake: 1f).along < 1f, "and feet stop it on a slope");
        Check(Ride(RideKind.TeaTray, 0.2f, 5f, 0f, 10f, brake: 1f, sideways: true).across < 0.1f, "even a tray going sideways");
        Check(Ride(RideKind.Sled, 0f, 0.5f, 10f, 3f).across < Ride(RideKind.TeaTray, 0f, 0.5f, 10f, 3f).across, "a tray drifts more than a sled");
        float upright = Ride(RideKind.Sled, 0.25f, 120f).along, tucked = Ride(RideKind.Sled, 0.25f, 120f, paddle: 1f).along;
        Check(tucked > upright * 1.04f && tucked < upright * 1.15f, $"tucked in it is a little faster: {tucked:F1} m/s, not {upright:F1}");
        // Off one of the mountain's ramps, 1.7 m up over 7. Unity gives 6.1 m/s for 10 to 12, and 7.1 for 17 at its end.
        float Down(float speed) { float up = speed * (float)Math.Sin(Math.Atan(1.7 / 7)); return (float)Math.Sqrt(up * up + 2 * g * 1.7f); }
        var all = (RideKind[])Enum.GetValues(typeof(RideKind));
        Check(all.All(k => SledMath.Lands(SledSpec.Of(k), Down(12f)) == RideKnock.Holds), $"everyone stays on after an ordinary jump, {Down(12f):F1} m/s straight down");
        Check(all.All(k => SledMath.Lands(SledSpec.Of(k), 7.1f) == RideKnock.Throws) && Down(20f) > 7.3f, $"and nobody after a hard one, {Down(20f):F1} at 20 m/s");
        Check(all.All(k => SledMath.Lands(SledSpec.Of(k), SledSpec.Of(k).landsAt * 0.98f) == RideKnock.Drops), "just short of that they drop what they hold");
        Check(SledMath.AtSeam(-0.01f, 900f) && SledMath.AtSeam(0.01f, 900f) && SledMath.AtSeam(899.99f, 900f) && !SledMath.AtSeam(0.5f, 900f) && !SledMath.AtSeam(899f, 900f), "only the very edge of a stage's ground counts as where two of them meet");
        Check(all.All(k => SledMath.Hits(SledSpec.Of(k), 6.9f) == (k == RideKind.ShoppingCart ? RideKnock.Throws : RideKnock.Drops) && SledMath.Hits(SledSpec.Of(k), 12f) == RideKnock.Throws), "a tree at 7 m/s throws only a trolley's rider, and at 12 everyone");
        // As Unity gave them for a head-on hit: what is left of 7 m/s, and of 12, over three steps.
        RideKnock Hit(RideKind k, float was, params float[] left) => left.Select(v => SledMath.Hits(SledSpec.Of(k), SledMath.Lost(0f, was, 0f, v))).Max();
        Check(Hit(RideKind.ShoppingCart, 6.9f, 3.3f) == RideKnock.Holds && Hit(RideKind.ShoppingCart, 6.9f, 3.3f, 0.7f, 0.2f) == RideKnock.Throws, "a trolley that takes three steps to stop at a tree has had all of the hit");
        Check(Hit(RideKind.TeaTray, 6.9f, 1.3f, -1.2f) == RideKnock.Drops && Hit(RideKind.Sled, 6.9f, 1.5f, 0f) == RideKnock.Drops && all.All(k => Hit(k, 11.8f, 6f, 0.5f) == RideKnock.Throws),
            "bouncing off counts for no more than stopping, and at 12 m/s everyone is thrown");
        Check(Math.Abs(SledMath.Lost(3f, 4f, 3f, 4f)) < 1e-5f && SledMath.Lost(3f, 4f, 6f, 8f) == 0f && Math.Abs(SledMath.Lost(3f, 4f, -4f, 3f) - 5f) < 1e-5f && SledMath.Lost(0f, 0f, 1f, 1f) == 0f,
            "what still goes the way it went isn't lost, going sideways is, and speeding up or standing loses nothing");
        Check(SledSpec.Of((RideKind)200) != null, "an unknown ride from the network is something");
    }
}
