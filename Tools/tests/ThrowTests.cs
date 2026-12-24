// Tests for throwing, dropping and turning what someone carries (Assets/Scripts/OnFoot/ThrowMath.cs).
using System;
using System.Linq;
using Downhill.Cargo;
using Downhill.OnFoot;
using Downhill.Rules.Economy;
using Downhill.Rules.Mountain;
using Downhill.World;

static class ThrowTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static bool Near(float a, float b, float within = 1e-3f) => Math.Abs(a - b) < within;

    public static int Run()
    {
        Console.WriteLine("How far a throw goes");
        Check(Near(ThrowMath.TopSpeed(25), 4.5f) && Near(ThrowMath.TopSpeed(40), 3.46f, .01f) && Near(ThrowMath.TopSpeed(250), .82f, .01f), "a full throw is 4.5 m/s for china, 3.5 for a crate and 0.8 for a piano");
        Check(ThrowMath.Speed(40, .05f) == 0f && ThrowMath.Speed(40, float.NaN) == 0f, "a tap only lets go of it");
        Check(ThrowMath.Speed(40, ThrowMath.Tap) > .9f && ThrowMath.Speed(40, .5f) > ThrowMath.Speed(40, .3f), "longer is further");
        Check(Near(ThrowMath.Speed(40, ThrowMath.FullCharge), ThrowMath.TopSpeed(40)) && Near(ThrowMath.Speed(40, 60f), ThrowMath.TopSpeed(40)), "up to a full charge");
        Check(ThrowMath.Share(.1f) == 0f && Near(ThrowMath.Share(.8f), 1f) && ThrowMath.Share(9f) == 1f, "and the bar is full just then");

        Console.WriteLine("What the host believes");
        Check(Near(ThrowMath.Charge(80, 1.2f), .8f) && Near(ThrowMath.Charge(40, 1.2f), .4f), "as long as they say, if it saw that much");
        Check(Near(ThrowMath.Charge(255, .1f), .1f + ThrowMath.Slack), "but not much longer than it saw");
        Check(ThrowMath.Charge(255, 60f) == ThrowMath.FullCharge && ThrowMath.IsTap(ThrowMath.Charge(255, float.NaN)), "nor more than there is");
        Check(ThrowMath.PackCharge(.8f) == 80 && ThrowMath.PackCharge(99f) == 80 && ThrowMath.PackCharge(-1f) == 0, "it fits in a byte");
        Check(ThrowMath.Elevation(0) == 20f && ThrowMath.Elevation(sbyte.MaxValue) == 65f && ThrowMath.Elevation(sbyte.MinValue) == -30f, "looking level lobs it, and nobody throws straight up or down");
        Check(ThrowMath.PackAim(200f) == 90 && ThrowMath.PackAim(-12.4f) == -12, "whatever they say about where they look");

        Console.WriteLine("Holding the button");
        object crate = "crate", china = "china";
        var c = new ThrowCharge();
        c.Tick(1f, crate, true);
        Check(!c.Active, "nothing charges by itself");
        c.Begin(crate);
        c.Tick(.1f, crate, true);
        Check(c.Active && !c.Winding, "a short press isn't seen as a throw");
        c.Tick(.1f, crate, true);
        Check(c.Winding && Near(c.Seconds, .2f), "a longer one is");
        c.Tick(.1f, crate, false);
        c.Tick(.1f, crate, true);
        Check(!c.Active && !c.Winding, "being stopped ends it for good");
        c.Begin(crate);
        c.Tick(.1f, null, true);
        Check(!c.Active, "so does losing the item");
        c.Begin(crate);
        c.Tick(.1f, china, true);
        Check(!c.Active, "or having another one instead");
        c.Begin(china);
        Check(c.Active && c.Seconds == 0f, "and a new press starts from nothing");
        c.Begin(null);
        Check(!c.Active, "with empty arms there is nothing to charge");

        Hits();

        Console.WriteLine("Turned cargo");
        Check(!ThrowMath.Sideways(0) && ThrowMath.Sideways(1) && !ThrowMath.Sideways(2) && ThrowMath.Sideways(3), "every other quarter is sideways");
        Check(CargoPlaces.TakesDepth(.84f, false) && !CargoPlaces.TakesDepth(1.5f, false) && CargoPlaces.TakesDepth(1.5f, true), "something long lies across the roof, but may hang off the back");
        return failures;
    }

    const float Walker = 75f, KnockDown = 7f, Sprint = 7f; // as PlayerWalker has them
    const float Laid = 3.5f; // as Animal has it

    /// <summary>The usual rules for being hit decide. These are what comes out of them.</summary>
    static void Hits()
    {
        Console.WriteLine("Hitting someone with it");
        bool standing = true, running = true, stumbles = false, loaded = false, animals = true, cars = true;
        foreach (var type in CargoCatalogue.All.Where(t => !t.twoCar))
        {
            float kg = type.weightKg, thrown = ThrowMath.TopSpeed(kg), fast = thrown + Sprint * CarryMath.Handling(kg).speed;
            float bump = ThrowMath.Shove(kg, thrown, Walker), knock = ThrowMath.Shove(kg, fast, Walker);
            foreach (var held in CargoCatalogue.All.Where(t => !t.twoCar).Select(t => t.weightKg).Prepend(0f))
            {
                float limit = KnockDown * CarryMath.Handling(held).balance;
                standing &= !WalkMath.KnocksDown(bump, thrown, limit) && !WalkMath.Stumbles(bump, thrown, limit);
                if (held == 0f) running &= !WalkMath.KnocksDown(knock, fast, limit);
                if (held == 0f) stumbles |= WalkMath.Stumbles(knock, fast, limit);
                if (held == 250f) loaded |= WalkMath.KnocksDown(knock, fast, limit);
            }
            foreach (var kind in new[] { AnimalKind.Goat, AnimalKind.Cow, AnimalKind.Pig })
                animals &= ThrowMath.Shove(kg, fast, AnimalSpec.Of(kind).weight) < Laid;
            cars &= ThrowMath.Shove(kg, fast, 1200f) < 1f;
        }
        Check(standing, "thrown from standing it only bumps people, whatever they carry");
        Check(running && stumbles, "thrown at a sprint it can make someone stumble, but not fall");
        Check(loaded, "unless they were carrying a piano");
        Check(animals, "and no goat, cow or pig that stands still is dazed by one");
        Check(cars, "no car notices");
        Check(CargoImpact.Severity(ThrowMath.TopSpeed(25), false) < .2f, "and nothing breaks from a throw at a wall alone");
    }
}
