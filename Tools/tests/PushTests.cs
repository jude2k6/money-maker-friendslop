// Tests for pushing cars by hand (Assets/Scripts/OnFoot/PushMath.cs), and for how
// it looks (Animation/PlayerPose.Effort.cs).
using System;
using System.Numerics;
using Downhill.Animation;
using Downhill.OnFoot;

static class PushTests
{
    static int failures;
    const float dt = .02f, g = 9.81f;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        Pushing();
        Looks();
        return failures;
    }

    /// <summary>How fast a car goes after being pushed for a while, and how far it got, forwards up a slope if that is positive.</summary>
    static (float speed, float went) Roll(float people, float slope, bool parked, float kg = 1200, float seconds = 20, float speed = 0)
    {
        float went = 0, gravity = -kg * g * slope;
        for (float t = 0; t < seconds; t += dt)
        {
            float force = PushMath.Force(people, speed);
            if (parked)
            {
                // The same as CarController does: the brake cancels the hill, and the car only rolls while it is pushed.
                force = PushMath.Parked(force, gravity);
                bool rolls = Math.Abs(force) > 1 && speed * force > -.05f * Math.Abs(force) && Math.Abs(speed) < PushMath.NoneFrom;
                force -= speed * kg * (rolls ? PushMath.Rolls : 9f);
            }
            else force += gravity - speed * kg * .05f;
            speed += force / kg * dt;
            went += speed * dt;
        }
        return (speed, went);
    }

    static void Pushing()
    {
        Console.WriteLine("Pushing cars");
        Check(PushMath.Effort(.2f) == 0 && PushMath.Effort(.5f) > 0 && PushMath.Effort(.5f) < 1 && PushMath.Effort(5) == 1, "bumping into a car isn't pushing it, and leaning on it soon is");
        Check(PushMath.Force(1, 0) == 900 && PushMath.Force(2, 0) == 1800 && PushMath.Force(4, 0) == 2700, "each pushes with 900 N, and a fourth adds nothing");
        Check(PushMath.Force(1, 1.6f) == 0 && PushMath.Force(3, 9) == 0 && PushMath.Force(-1, -1.6f) == 0 && PushMath.Force(-1, 1.6f) == -900, "the push is gone at a stroll, whichever way");
        Check(PushMath.Force(0, 0) == 0 && PushMath.Force(float.NaN, 0) == 0 && PushMath.Force(1, float.NaN) == 0, "two against each other cancel out, and nonsense does nothing");

        var (one, metres) = Roll(1, 0, true);
        var (three, _) = Roll(3, 0, true);
        Check(one > .8f && one < 1.6f && three > one && three < 1.6f, $"a parked car on the flat goes {one:0.0} m/s with one and {three:0.0} with three, {metres:0} m in 20 s");
        Check(Roll(1, 0, false).speed < 1.6f && Roll(3, 0, false).speed < 1.6f, "nor does one with a driver get any faster");
        Check(Roll(1, .05f, true).went > 3 && Math.Abs(Roll(1, .15f, true).went) < .01f && Roll(3, .15f, true).went > 3, "one gets it up a gentle slope, and a steeper one takes three. It never rolls back");
        var (down, _) = Roll(3, -.4f, true);
        Check(down < 1.6f, $"pushed down a steep hill a parked car goes no faster ({down:0.0} m/s)");
        Check(Roll(0, -.4f, true, seconds: 1, speed: 1.3f).went < .3f, "and it stops at once when they let go");
        Check(Roll(1, 0, true, 1900).speed < one, "a loaded car is slower");
        Check(PushMath.Force(3, 5f) == 0 && Roll(3, -.1f, false, seconds: 5, speed: 5).speed <= Roll(0, -.1f, false, seconds: 5, speed: 5).speed, "nobody can speed up a car that is already rolling");
    }

    static void Looks()
    {
        Console.WriteLine("Looking like pushing");
        var poser = new WalkerPoser();
        var motion = new WalkerMotion();
        float miss = 0, jump = 0;
        var before = new PlayerPose();
        for (int i = 0; i < 300; i++)
        {
            if (i % 20 == 0) poser.Play(PlayerMove.Push); // as PlayerWalker does
            motion.Tick(new MotionSample { dt = 1 / 60f, forward = 1.2f / 60f, balance = 1 });
            poser.Tick(1 / 60f, i / 60f, motion, new WalkerState());
            var p = poser.Shown;
            if (i > 60)
            {
                foreach (bool left in new[] { true, false })
                    miss = Math.Max(miss, Vector3.Distance(PlayerBody.End(p, true, left), new Vector3(left ? -PlayerPose.PushPalm.X : PlayerPose.PushPalm.X, PlayerPose.PushPalm.Y, PlayerPose.PushPalm.Z)));
                for (int j = (int)PlayerJoint.ChestTurn; j <= (int)PlayerJoint.HandR; j++) jump = Math.Max(jump, Math.Abs(p.values[j] - before.values[j]));
            }
            before.CopyFrom(p);
        }
        Check(miss < .06f, $"both hands stay on the car while walking behind it (within {miss * 100:0.0} cm)");
        Check(jump < 9, $"without a twitch when it starts again ({jump:0.0} degrees in a frame)");
        Check(PlayerBody.Chest(before).Out(new Vector3(0, .3f, 0)).Z > .1f, "leaning into it");
        for (int i = 0; i < 60; i++) { motion.Tick(new MotionSample { dt = 1 / 60f, balance = 1 }); poser.Tick(1 / 60f, 5 + i / 60f, motion, new WalkerState()); }
        Check(poser.Move == PlayerMove.None && PlayerBody.End(poser.Shown, true, false).Y < .8f, "and the arms come down when they stop");
    }
}
