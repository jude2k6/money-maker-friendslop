// Tests for climbing on to ledges (Assets/Scripts/OnFoot/MantleMath.cs), and for how that looks and what it counts as
// (Animation/PlayerPose.Effort.cs and WalkerMotion.cs).
using System;
using System.Numerics;
using Downhill.Animation;
using Downhill.OnFoot;

static class MantleTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    /// <summary>Someone climbs a ledge as one machine sees it: the pose, what WalkerMotion counts, and the feet.</summary>
    /// <param name="late">Seconds that the movement comes after the news of it, as it does for clients.</param>
    static (int jumps, int landings, float twitch, bool stands) Climb(float high, float late, float jumped = 0, float fps = 60)
    {
        var motion = new WalkerMotion();
        var poser = new WalkerPoser();
        var before = new PlayerPose();
        float dt = 1 / fps, height = 0, along = 0, time = 0, twitch = 0;
        void Frame(float toHeight, float toAlong, float ground)
        {
            time += dt;
            motion.Tick(new MotionSample { dt = dt, up = toHeight - height, forward = toAlong - along, gap = Math.Max(0, toHeight - ground), balance = 1, climbing = poser.Move == PlayerMove.Mantle });
            (height, along) = (toHeight, toAlong);
            poser.Tick(dt, time, motion, new WalkerState());
            for (int j = (int)PlayerJoint.ChestTurn; j < (int)PlayerJoint.HipsTurn; j++) twitch = Math.Max(twitch, Math.Abs(poser.Shown.values[j] - before.values[j]));
            before.CopyFrom(poser.Shown);
        }
        for (int i = 0; i < fps; i++) Frame(0, 0, 0);
        for (float t = dt; t < jumped; t += dt) Frame(4.2f * t - 4.905f * t * t, 0, 0);
        twitch = 0;
        poser.Play(PlayerMove.Mantle);
        float from = height;
        for (float t = 0; t < 2.5f; t += dt)
        {
            float through = Math.Max(0, t - late) / MantleMath.Seconds, over = .6f * MantleMath.Over(through);
            Frame(from + (high - from) * MantleMath.Up(through), over, over > .3f ? high : 0);
        }
        bool stands = Math.Abs(PlayerBody.End(poser.Shown, false, true).Y - PlayerBody.Ankle.Y) < .03f && !motion.Airborne;
        return (motion.Jumps, motion.Landings, twitch * fps / 60, stands);
    }

    public static int Run()
    {
        Console.WriteLine("Climbing ledges");
        bool Ledge(float ground, float feet, float angle = 0, bool air = false) => MantleMath.IsLedge(ground, feet, angle, 50, air);
        Check(Ledge(1.1f, 1.1f) && Ledge(.5f, .5f) && !Ledge(1.2f, 1.2f), "up to 1.1 m");
        Check(!Ledge(.3f, .3f), "what they can step on to isn't climbed");
        Check(!Ledge(1.9f, 1f, air: true) && Ledge(1.1f, .2f, air: true), "and jumping first doesn't get them any higher");
        Check(!Ledge(1, 1, 60), "nor on to anything too steep to stand on");
        Check(MantleMath.Up(0) == 0 && MantleMath.Over(0) == 0 && MantleMath.Up(1) == 1 && MantleMath.Over(1) == 1, "it starts where they are and ends on top");
        bool clear = true;
        for (float t = 0; t <= 1; t += .01f) clear &= MantleMath.Over(t) < .15f || MantleMath.Up(t) > .97f;
        Check(clear, "they are up before they go over the edge");

        foreach (var (high, late, jumped, what) in new[] { (1.1f, 0f, 0f, "a high ledge"), (.45f, 0f, 0f, "a low one"), (1.1f, .15f, 0f, "over the network"), (1f, .3f, 0f, "with a lot of lag") })
        {
            var (jumps, landings, twitch, stands) = Climb(high, late, jumped);
            Check(jumps == 0 && landings == 0, $"{what}: no jump and no landing");
            Check(stands && twitch < 25, $"  and they end up standing, without a twitch ({twitch:0} degrees in a frame)");
        }
        var caught = Climb(1f, 0f, .3f);
        Check(caught.jumps == 1 && caught.landings == 0 && caught.stands, "caught in the middle of a jump, the jump counts and there is no landing");
        var slow = Climb(1.1f, .1f, fps: 25);
        Check(slow.jumps == 0 && slow.landings == 0, "the same at 25 frames a second");

        var motion = new WalkerMotion();
        void Step(float up, float gap, bool climbing) => motion.Tick(new MotionSample { dt = 1 / 60f, up = up, gap = gap, balance = 1, climbing = climbing });
        for (int i = 0; i < 30; i++) Step(0, 0, false);
        for (int i = 0; i < 15; i++) Step(.05f, .05f * (i + 1), true);
        for (int i = 0; i < 200; i++) Step(0, 0, false);
        float height = 0, speed = 4.2f;
        for (int i = 0; i < 200; i++) { float was = height; height = Math.Max(0, height + speed / 60); speed -= 9.81f / 60; Step(height - was, height, false); }
        Check(motion.Jumps == 1 && motion.Landings == 1, "and an ordinary jump afterwards counts as ever");

        bool within = true;
        var pose = new PlayerPose();
        for (float t = 0; t <= 1; t += .02f)
        {
            pose.Stand(1);
            pose.Mantle(t);
            foreach (float v in pose.values) within &= !float.IsNaN(v);
            for (int j = 0; j < pose.values.Length; j++) within &= pose.values[j] >= PlayerBody.Limits[j].low - 1 && pose.values[j] <= PlayerBody.Limits[j].high + 1;
        }
        Check(within, "the pose stays within what the body can do");
        pose.Stand(1); pose.Mantle(.35f);
        Check(PlayerBody.End(pose, false, false).Y > .35f && PlayerBody.End(pose, true, false).Z > .2f, "a knee comes up, with the hands on the edge");
        return failures;
    }
}
