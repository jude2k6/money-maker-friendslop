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
        (float along, float across) Ride(RideKind kind, float grade, float seconds, float along = 0f, float across = 0f, float paddle = 0f, float brake = 0f)
        {
            float cos = 1f / (float)Math.Sqrt(1 + grade * grade), pull = g * grade * cos;
            for (float t = 0; t < seconds; t += dt)
            {
                SledMath.Slide(SledSpec.Of(kind), ref along, ref across, pull, 0f, g * cos, paddle, brake, dt);
                along += pull * dt;
            }
            return (along, across);
        }
        foreach (RideKind kind in Enum.GetValues(typeof(RideKind)))
        {
            float top = Ride(kind, 0.25f, 120f).along, flat = Ride(kind, 0f, 60f, 15f).along;
            Check(top > 9f && top < 25f && flat == 0f && Math.Abs(Ride(kind, 0.02f, 5f).along) < 1e-5f,
                $"a {SledSpec.Of(kind).name} does {top:F0} m/s down a steep trail, and stops on the flat");
        }
        Check(Ride(RideKind.Sled, 0f, 3f, paddle: 1f).along > 1.5f, "paddling gets one going on the flat");
        Check(Ride(RideKind.Sled, 0.2f, 10f, 12f, brake: 1f).along < 1f, "and feet stop it on a slope");
        Check(Ride(RideKind.Sled, 0f, 0.5f, 10f, 3f).across < Ride(RideKind.TeaTray, 0f, 0.5f, 10f, 3f).across, "a tray drifts more than a sled");
        SledMath.Controls(30f, 1f, out float steer, out float paddle, out float brake);
        Check(steer > 0f && paddle == 1f && brake == 0f, "pushing half right turns right");
        SledMath.Controls(-175f, 1f, out steer, out paddle, out brake);
        Check(steer == 0f && paddle == 0f && brake == 1f, "pushing back is the brake");
        SledMath.Controls(float.NaN, float.NaN, out steer, out paddle, out brake);
        Check(steer == 0f && brake == 0f, "nonsense does nothing");
        Check(SledSpec.Of((RideKind)200) != null, "an unknown ride from the network is something");
    }
}
