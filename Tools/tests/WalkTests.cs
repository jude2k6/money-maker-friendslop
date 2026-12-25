// Tests for walking about (Assets/Scripts/OnFoot/WalkMath.cs) and rattling parts (Animation/Swing.cs).
using System;
using System.Linq;
using Downhill.Animation;
using Downhill.OnFoot;

static class WalkTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static bool Near(float a, float b) => Math.Abs(a - b) < 1e-4f;

    static bool Goes(float yaw, float right, float forward, float wantX, float wantZ)
    {
        WalkMath.Heading(yaw, right, forward, out float x, out float z);
        return Near(x, wantX) && Near(z, wantZ);
    }

    static float Settle(float yaw, float heading, float seconds)
    {
        for (float t = 0; t < seconds; t += 1 / 60f) yaw = WalkMath.Recentre(yaw, heading, 100f, 1 / 60f);
        return yaw;
    }

    static float Ahead(float gap)
    {
        float yaw = -gap;
        for (float t = 0; t < 5; t += 1 / 60f) yaw = WalkMath.Recentre(yaw, 0, 100f, 1 / 60f, fromAhead: true);
        return yaw - 360f * (float)Math.Round(yaw / 360f);
    }

    public static int Run()
    {
        Console.WriteLine("On foot");
        Check(Goes(0, 0, 1, 0, 1) && Goes(90, 0, 1, 1, 0) && Goes(180, 0, 1, 0, -1), "forward is where the camera faces");
        Check(Goes(0, 1, 0, 1, 0) && Goes(90, 1, 0, 0, -1), "right is to the camera's right");
        WalkMath.Heading(33, 1, 1, out float x, out float z);
        Check(Near(x * x + z * z, 1), "diagonals are no faster");
        Check(Goes(0, 0, .5f, 0, .5f), "a half-pushed stick walks slowly");
        x = float.NaN; z = 1; WalkMath.Limit(ref x, ref z);
        float bx = float.PositiveInfinity, bz = 0; WalkMath.Limit(ref bx, ref bz);
        Check(x == 0 && z == 0 && bx == 0 && bz == 0, "a broken direction from the network stands still");

        Check(Math.Abs(Settle(0, 60, 8) - 60) < 1, "the camera swings round behind the walker");
        Check(Math.Abs(Settle(350, 20, 8) - 380) < 1, "the short way round");
        Check(Math.Abs(Settle(0, 180, 1)) < .01f, "but not for someone walking straight at it");
        Check(Math.Abs(WalkMath.Recentre(0, 10, 100, 5) - 10) < 1e-3, "and never overshoots on a slow frame");
        Check(new[] { 180f, 179.9f, -170f, 150f, 20f }.All(from => Math.Abs(Ahead(from)) < 1), "on a ride it comes round from straight ahead too");
        // A ride that turns twice round one way, and then a little back over north.
        float followed = 350, turned = 0, heading = 350;
        for (int i = 0; i < 600; i++)
        {
            heading += i < 480 ? 1.5f : i < 500 ? -1f : 0f;
            turned += WalkMath.TurnWith(ref followed, (heading % 360f + 360f) % 360f, 140f, 1 / 60f);
        }
        Check(Math.Abs(turned - 700) < 0.5f, "and the view turns just as far as the ride does");
        followed = 0;
        Check(Math.Abs(WalkMath.TurnWith(ref followed, 90, 140f, 0.02f)) < 2.81f && WalkMath.TurnWith(ref followed, 350, 140f, 0.02f) < 0f, "no faster than it is let, and the short way");

        Check(!WalkMath.ShouldGetUp(.5f, 0) && WalkMath.ShouldGetUp(2, .1f) && !WalkMath.ShouldGetUp(3, 4) && WalkMath.ShouldGetUp(6, 9),
            "gets up once still, or after 5 seconds whatever happens");
        Check(!WalkMath.KnocksDown(4.5f, 0, 7) && WalkMath.KnocksDown(8, 0, 7), "a jump is safe and a long drop isn't");
        Check(WalkMath.KnocksDown(4.5f, 9, 7) && !WalkMath.KnocksDown(1, 9, 7), "a moving car knocks people down more easily, but not a nudge");

        Check(WalkMath.Stumbles(5.5f, 0, 7) && !WalkMath.Stumbles(4.5f, 0, 7) && WalkMath.Stumbles(3, 9, 7) && !WalkMath.Stumbles(2.5f, 9, 7), "a little less than that is a stumble");
        Check(WalkMath.IceGrip(true) < WalkMath.IceGrip(false) && WalkMath.IceGrip(false) < 1 && WalkMath.IceGrip(true) > 0, "ice is hard to start on, and harder to stop on");
        Check(WalkMath.IsStep(.3f, 5, 50) && !WalkMath.IsStep(.4f, 5, 50) && !WalkMath.IsStep(.3f, 70, 50) && !WalkMath.IsStep(0, 0, 50) && !WalkMath.IsStep(-.2f, 0, 50), "low flat ledges are steps, and walls, steep tops and drops aren't");

        Console.WriteLine("Jumping");
        const float dt = .02f;
        // Pressed at one time, on the ground outside another two. When do they jump?
        float Jumps(float press, float leaves, float lands)
        {
            var timer = new JumpTimer();
            float at = -1;
            for (int i = 0; i < 100; i++)
            {
                float t = i * dt;
                if (!timer.Tick(Math.Abs(t - press) < dt / 2, t < leaves - dt / 2 || t > lands - dt / 2, dt)) continue;
                if (at >= 0) return -2; // twice
                at = t;
            }
            return at;
        }
        Check(Near(Jumps(.5f, 9, 9), .5f), "on the ground a jump is at once, and only one");
        Check(Near(Jumps(.5f, .1f, .6f), .6f) && Jumps(.5f, .1f, .66f) < -.5f, "pressed just before landing it waits, but not for long");
        Check(Near(Jumps(.56f, .5f, 9), .56f) && Jumps(.64f, .5f, 9) < -.5f, "and just after walking off an edge it still works");
        var twice = new JumpTimer();
        Check(twice.Tick(true, true, dt) && !twice.Tick(true, false, dt), "but nobody jumps again in the air");

        Console.WriteLine("Telling the host");
        int Sent(float fps, bool changing)
        {
            int sent = 0;
            float last = -1;
            for (int i = 0; i < fps * 10; i++)
            {
                float t = i / fps;
                if (!WalkMath.ShouldSend(changing, t - last, .1f)) continue;
                sent++;
                last = t;
            }
            return sent / 10;
        }
        Check(Sent(60, true) >= 28 && Sent(60, true) <= 31 && Sent(240, true) <= 32 && Sent(20, true) >= 19, "about 30 messages a second at most while looking round");
        Check(Sent(60, false) >= 8 && Sent(60, false) <= 10 && WalkMath.SilentAfter > .1f * 3, "and enough while nothing changes that a few can be lost");

        Console.WriteLine("Rattling parts");
        Check(Rattle.Turn(0, 1, 0, 0, 0, 5, 1, 0, 0) > 0 && Rattle.Turn(0, -1, 0, 0, 0, 5, 1, 0, 0) < 0, "a tall part leans with the push, and a hanging one swings the other way");
        Check(Near(Rattle.Turn(0, 1, 0, 0, 7, 0, 1, 0, 0), 0) && Near(Rattle.Turn(0, 1, 0, 5, 0, 0, 1, 0, 0), 0), "a push along the part, or along its hinge, does nothing");
        Check(Near(Rattle.Turn(0, 2, 0, 0, 0, 5, 1, 0, 0), Rattle.Turn(0, .5f, 0, 0, 0, 5, 1, 0, 0)), "the size of the part doesn't matter");
        Check(Rattle.Turn(0, 0, 0, 0, 0, 5, 1, 0, 0) == 0, "a part centred on its hinge stays put");

        Console.WriteLine("Getting into cars");
        bool Can(bool wrecked, bool empty, bool owner, float speed) => BoardingRules.CanTakeSeat(wrecked, empty, owner, speed, 5f);
        Check(Can(false, true, true, 0) && Can(false, true, false, 0), "anyone can drive an empty car");
        Check(!Can(false, false, false, 0), "nobody can take a seat from someone else");
        Check(Can(false, false, true, 1) && !Can(false, false, true, 6), "except the owner, once the car is slow");
        Check(!Can(true, true, true, 0) && !Can(true, true, false, 0), "a wreck is no use to anyone");

        CarPlace Pick(string has, bool owner = false, float speed = 0, bool onRoof = false, bool far = false, bool wrecked = false) => BoardingRules.Choose(new BoardingOffer
        {
            wrecked = wrecked, isOwner = owner, speed = speed, tumbleSpeed = 5f, onRoof = onRoof, passengerSide = far,
            wheelFree = has.Contains('w'), passengerFree = has.Contains('p'), roofFree = has.Contains('r'),
        });
        Check(Pick("wpr") == CarPlace.Wheel && Pick("wpr", far: true) == CarPlace.Wheel, "an empty car needs a driver first");
        Check(Pick("pr") == CarPlace.Passenger && Pick("r") == CarPlace.Roof && Pick("") == CarPlace.None, "then the passenger's seat fills, then the roof, then it's full");
        Check(Pick("pr", owner: true) == CarPlace.Wheel && Pick("pr", owner: true, far: true) == CarPlace.Passenger && Pick("", owner: true) == CarPlace.Wheel,
            "an owner gets the wheel back, or rides along from the other door");
        Check(Pick("pr", speed: 6) == CarPlace.None && Pick("pr", owner: true, speed: 6, far: true) == CarPlace.None, "nobody gets into a passing car");
        Check(Pick("wpr", onRoof: true) == CarPlace.Roof && Pick("pr", speed: 20, onRoof: true) == CarPlace.Roof, "whoever stands on the roof can hold on, at any speed");
        Check(Pick("wpr", owner: true, onRoof: true) == CarPlace.Wheel && Pick("p", onRoof: true) == CarPlace.Passenger, "but not in the way of getting into their own empty car, or where someone already is");
        Check(Pick("wpr", wrecked: true, onRoof: true) == CarPlace.None, "and a wreck has no place at all");

        Console.WriteLine("Passengers");
        var grab = new WheelGrab();
        Check(!grab.TryGrab(0.1f) && !grab.TryGrab(float.NaN) && grab.Steer == 0f, "grabbing the wheel needs a direction");
        Check(grab.TryGrab(-1f) && Near(grab.Steer, -WheelGrab.Pull) && !grab.TryGrab(1f), "a tug steers that way, one at a time");
        grab.Tick(WheelGrab.Seconds + 0.01f);
        Check(grab.Steer == 0f && !grab.TryGrab(1f), "it is short, and the next has to wait");
        grab.LetGo();
        Check(!grab.TryGrab(1f), "getting out and in again doesn't help");
        grab.Tick(WheelGrab.Wait);
        Check(grab.TryGrab(0.5f) && Near(grab.Steer, WheelGrab.Pull), "how hard they lean doesn't change it");
        grab.LetGo();
        Check(!grab.Active, "letting go ends it");
        float most = 0f, pulled = 0f;
        grab = new WheelGrab();
        for (int i = 0; i < 3000; i++) { grab.TryGrab(1f); most = Math.Max(most, grab.Steer); pulled += grab.Active ? 0.02f : 0f; grab.Tick(0.02f); }
        Check(most <= WheelGrab.Pull && pulled < 60f * WheelGrab.Seconds / WheelGrab.Wait + 1f, "hammering the button gets no more than that");

        var grip = new RoofGrip();
        Check(!grip.Hit(RoofGrip.Shrugs) && !grip.Hit(float.NaN) && grip.Left == 1f, "small bumps don't loosen a grip on the roof");
        Check(grip.Hit(RoofGrip.Throws), "one hard hit does it");
        grip.Reset();
        Check(!grip.Hit(4.5f) && grip.Hit(4.5f), "and so do two lesser ones in a row");
        grip.Reset();
        grip.Hit(4.5f);
        grip.Tick(1f / RoofGrip.Recovers);
        Check(grip.Left == 1f && !grip.Hit(4.5f), "but not with time to recover in between");
        return failures;
    }
}
