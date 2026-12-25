// Tests for the brake and reversing lamps (Assets/Scripts/Cars/LampRules.cs).
using System;
using Downhill.Cars;

static class LampTests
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
        Console.WriteLine("Brake and reversing lamps");
        Check(LampRules.Of(0f, false, 0f) == Lamps.None, "a parked car, with nothing pressed, is dark");
        Check(LampRules.Of(0f, false, 10f) == Lamps.None && LampRules.Of(1f, false, 10f) == Lamps.None, "coasting and accelerating light neither");
        Check(LampRules.Of(-1f, false, 10f) == Lamps.Brake, "the brake pedal at speed brakes");
        Check(LampRules.Of(-1f, false, 0f) == Lamps.Reverse, "standing still it reverses");
        Check(LampRules.Of(-1f, false, -5f) == Lamps.Reverse, "and goes on reversing");
        Check(LampRules.Of(1f, false, -5f) == Lamps.Brake, "forwards while rolling back brakes");
        Check(LampRules.Of(0f, true, 0f) == Lamps.Brake && LampRules.Of(0f, true, 20f) == Lamps.Brake, "the handbrake lights the brake lamps, moving or not");
        Check(LampRules.Of(-1f, true, 0f) == (Lamps.Brake | Lamps.Reverse), "both can be lit");
        Check(LampRules.Of(-1f, false, 0f, true) == Lamps.Brake, "held down after braking to a stop, it still brakes");
        Check(LampRules.Of(-0.02f, false, 10f) == Lamps.None && LampRules.Of(-0.02f, false, 0f) == Lamps.None, "a resting trigger lights nothing");
        Check(LampRules.Of(0f, false, -5f) == Lamps.None, "rolling backwards with nothing pressed isn't reversing");
        Check((byte)Lamps.Headlights == 1 && (byte)Lamps.Brake == 2 && (byte)Lamps.Reverse == 4 && (byte)Lamps.Held == 8 && (byte)Lamps.Handbrake == 16, "the bits that are sent are fixed");
        return failures;
    }
}
