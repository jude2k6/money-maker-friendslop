// Tests for walking about (Assets/Scripts/OnFoot/WalkMath.cs) and rattling parts (Animation/Swing.cs).
using System;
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

        Check(!WalkMath.ShouldGetUp(.5f, 0) && WalkMath.ShouldGetUp(2, .1f) && !WalkMath.ShouldGetUp(3, 4) && WalkMath.ShouldGetUp(6, 9),
            "gets up once still, or after 5 seconds whatever happens");
        Check(!WalkMath.KnocksDown(4.5f, 0, 7) && WalkMath.KnocksDown(8, 0, 7), "a jump is safe and a long drop isn't");
        Check(WalkMath.KnocksDown(4.5f, 9, 7) && !WalkMath.KnocksDown(1, 9, 7), "a moving car knocks people down more easily, but not a nudge");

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
        return failures;
    }
}
