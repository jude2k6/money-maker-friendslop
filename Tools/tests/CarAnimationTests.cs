// Tests for swinging panels, the springy aerial (Assets/Scripts/Animation/Swing.cs) and which panels a hit springs.
using System;
using Downhill.Animation;
using Downhill.Cars;

static class CarAnimationTests
{
    static int failures;
    const float G = 9.81f, Limit = 1.2f;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static Flap Run(Flap f, float seconds, float dt, float feltOut, float feltAlong, float airAlong = 0f, float wind = 0f)
    {
        for (float t = 0; t < seconds; t += dt) f.Step(dt, Limit, feltOut, feltAlong, 0f, airAlong, wind);
        return f;
    }

    public static int Run()
    {
        Console.WriteLine("Car animation");
        // Lid: out is up, so gravity pulls it at -G. The bonnet points forward, so air comes at it along -forward.
        var sprung = new Flap { speed = 7f };
        Check(Run(sprung, 0.1f, 0.01f, -G, 0f).angle > 0.3f, "a sprung bonnet flies up");
        Check(Run(sprung, 6f, 0.01f, -G, 0f).angle < 0.02f, "then falls shut when the car is still");
        Check(Run(sprung, 4f, 0.01f, -G, 0f, -25f, 0.3f).angle > 1f, "but at speed the wind pins it open");
        Check(Run(new Flap(), 4f, 0.01f, -G, 0f, -5f, 0.3f).angle < 0.05f, "and a slow drive doesn't lift it");
        // Door: out is sideways and it points backwards, so braking throws it open and wind pushes it shut.
        Check(Run(new Flap(), 0.6f, 0.01f, 8f, 0f).angle > 0.5f, "a door swings out in a corner");
        Check(Run(new Flap { angle = 0.6f }, 0.4f, 0.01f, 0f, -12f).angle > 0.9f, "braking throws an open door forward");
        Check(Run(new Flap { angle = 0.8f }, 4f, 0.01f, 0f, 0f, 15f, 0.04f).angle < 0.2f, "driving on pushes it shut");
        Check(Run(new Flap(), 4f, 0.01f, G, 0f).angle > 1.1f, "a loose bumper hangs down");
        var wild = Run(sprung, 2f, 0.3f, 150f, -150f, -40f, 0.3f);
        Check(wild.angle >= 0f && wild.angle <= Limit && !float.IsNaN(wild.speed), "slow frames and huge hits stay inside the limits");
        Check(Math.Abs(Run(sprung, 0.3f, 1 / 240f, -G, 0f).angle - Run(sprung, 0.3f, 1 / 30f, -G, 0f).angle) < 0.1f, "it looks the same at 30 and 240 fps");
        foreach (float fps in new[] { 30f, 60f, 240f })
        {
            // As KnockOver does it: upright, so gravity pulls towards the hinge.
            const float flat = 85f * (float)Math.PI / 180f;
            var sign = new Flap { speed = 1f }; int frames = 0;
            do sign.Step(1f / fps, flat, 0f, -G, 0f, 0f, 0f);
            while (!(flat - sign.angle < 0.005f && Math.Abs(sign.speed) < 0.1f) && ++frames < 10 * fps);
            Check(frames > 0.2f * fps && frames < 3f * fps, $"a nudged sign falls flat and settles at {fps} fps ({frames / fps:F1} s)");
        }
        var shut = new Flap { angle = 1f };
        for (int i = 0; i < 60; i++) shut.Shut(1 / 60f);
        Check(shut.angle == 0f, "a repair closes it");

        var w = new Wobble(); float most = 0f;
        for (int i = 0; i < 600; i++) { w.Step(1 / 60f, 0.5f, 3.2f, 0.12f); most = Math.Max(most, w.value); }
        Check(most > 0.6f && Math.Abs(w.value - 0.5f) < 0.01f, "the aerial overshoots, then settles");
        for (int i = 0; i < 200; i++) w.Step(0.5f, i % 2 * 2 - 1, 3.2f, 0.12f);
        Check(Math.Abs(w.value) < 5f, "and doesn't blow up on slow frames");

        Check(CarPanelHits.Sprung(0f, 1.95f, 0.15f) == CarPanels.FrontBumper, "a light front hit only drops the bumper");
        Check(CarPanelHits.Sprung(0.3f, 1.95f, 0.4f) == (CarPanels.FrontBumper | CarPanels.Bonnet), "a harder one pops the bonnet too");
        Check(CarPanelHits.Sprung(-0.9f, 0.1f, 0.4f) == CarPanels.LeftDoor && CarPanelHits.Sprung(0.9f, 0.1f, 0.4f) == CarPanels.RightDoor, "side hits spring the door on that side");
        Check(CarPanelHits.Sprung(0f, -1.95f, 0.4f) == (CarPanels.RearBumper | CarPanels.Boot), "a rear hit opens the boot");
        Check(CarPanelHits.Sprung(0f, 0f, 0.05f) == CarPanels.None && CarPanelHits.Sprung(0f, 0f, 0.4f) == CarPanels.None, "a scrape or a knock underneath opens nothing");
        return failures;
    }
}
