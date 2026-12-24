// Tests for giving a teammate a hand (Assets/Scripts/OnFoot/HelpMath.cs), on real generated mountains, and for how it looks.
using System;
using Downhill.Animation;
using Downhill.OnFoot;
using Downhill.Rules.Mountain;

static class HelpTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    const float MaxSlope = 50;

    /// <summary>The ground as HelpingHand samples it, and whether any of it is off limits.</summary>
    static bool Allowed(MountainLayout m, double x, double z, double toX, double toZ, out float up, bool anyRock = false)
    {
        double across = Math.Sqrt((toX - x) * (toX - x) + (toZ - z) * (toZ - z));
        int count = Math.Min(12, (int)Math.Ceiling(across / .2) + 1);
        var heights = new float[12];
        bool rock = false;
        for (int i = 0; i < count; i++)
        {
            double t = i / (count - 1.0), px = x + (toX - x) * t, pz = z + (toZ - z) * t;
            heights[i] = (float)m.HeightAt(px, pz);
            rock |= m.SurfaceAt(px, pz) == Surface.Cliff;
        }
        up = heights[count - 1] - heights[0];
        return (anyRock || !rock) && HelpMath.InReach(up, (float)across) && HelpMath.NeedsHand(heights, count, (float)across / (count - 1), MaxSlope);
    }

    /// <summary>Someone is pulled up as one machine sees it, this many seconds after the news of it.</summary>
    static (int jumps, int landings, float twitch) Pull(float high, float late)
    {
        var motion = new WalkerMotion();
        var poser = new WalkerPoser();
        var before = new PlayerPose();
        const float dt = 1 / 60f;
        float height = 0, along = 0, time = 0, twitch = 0, takes = HelpMath.PullSeconds(0);
        for (int i = 0; i < 60 * 5; i++)
        {
            time += dt;
            if (i == 60) poser.Play(PlayerMove.Helped);
            if (i == 60 + (int)((HelpMath.TakesHold + takes) * 60)) poser.Play(PlayerMove.None);
            float through = Math.Max(0, Math.Min(1, (time - 1 - HelpMath.TakesHold - late) / takes)), over = MantleMath.Over(through), to = high * MantleMath.Up(through);
            motion.Tick(new MotionSample { dt = dt, up = to - height, forward = over - along, gap = Math.Max(0, to - (over > .5f ? high : 0)), balance = 1, climbing = poser.Climbing });
            (height, along) = (to, over);
            poser.Tick(dt, time, motion, new WalkerState());
            if (i > 0) for (int j = (int)PlayerJoint.ChestTurn; j < (int)PlayerJoint.HipsTurn; j++) twitch = Math.Max(twitch, Math.Abs(poser.Shown.values[j] - before.values[j]));
            before.CopyFrom(poser.Shown);
        }
        return (motion.Jumps, motion.Landings, twitch);
    }

    static bool Within(Action<PlayerPose, float> act)
    {
        var pose = new PlayerPose();
        for (float t = 0; t <= 1; t += .02f)
        {
            pose.Stand(1);
            act(pose, t);
            for (int j = 0; j < pose.values.Length; j++)
                if (!(pose.values[j] >= PlayerBody.Limits[j].low - 1 && pose.values[j] <= PlayerBody.Limits[j].high + 1)) return false;
        }
        return true;
    }

    public static int Run()
    {
        Console.WriteLine("Giving a hand");
        failures = 0;
        Check(HelpMath.InReach(2, 1) && HelpMath.InReach(.5f, 1) && !HelpMath.InReach(2.1f, 1) && !HelpMath.InReach(.4f, 1) && !HelpMath.InReach(-1, 1) && !HelpMath.InReach(1, 2), "from half a metre to 2 m up, and never down");
        Check(HelpMath.TakesHold + HelpMath.PullSeconds(HelpMath.TooHeavy) < HelpMath.MostSeconds - .1f && HelpMath.PullSeconds(20) > HelpMath.PullSeconds(0), "with a load it takes longer, but the heaviest is up before the time is over");
        Check(HelpMath.TooHeavy == MantleMath.TooHeavy, "a hand gets nobody up with more than they can climb with");

        Check(!HelpMath.PullsAway(0, 0, 1, 0) && !HelpMath.PullsAway(1, 0, 1, 0) && !HelpMath.PullsAway(.7f, .7f, 1, 0), "standing still or walking towards them is agreeing");
        Check(HelpMath.PullsAway(-1, 0, 1, 0) && HelpMath.PullsAway(0, 1, 1, 0) && HelpMath.PullsAway(0, -.5f, 1, 0) && HelpMath.PullsAway(1, 0, 0, 0), "any other way isn't");

        Check(HelpMath.Holds(1, 1, 1, 0, false) && !HelpMath.Holds(2, 1, 1, 0, false), "it is over after 2 seconds");
        Check(!HelpMath.Holds(1, 1, 2.3f, 0, false) && !HelpMath.Holds(1, 2.5f, 1, 0, false) && !HelpMath.Holds(1, 1, 1, .6f, false) && !HelpMath.Holds(1, 0, 2, 0, true), "or when they get too far apart, or the helper walks off");

        Check(HelpMath.GetsUpSooner(.8f, 1, .3f) && !WalkMath.ShouldGetUp(.8f, 1), "someone lying down gets up sooner");
        Check(!HelpMath.GetsUpSooner(.8f, 1, .1f) && !HelpMath.GetsUpSooner(.5f, 0, 1) && !HelpMath.GetsUpSooner(3, 4, 1), "not at once, nor while they still tumble");

        float[] Slope(float degrees) { var h = new float[8]; for (int i = 0; i < 8; i++) h[i] = i * .2f * (float)Math.Tan(degrees * Math.PI / 180); return h; }
        Check(!HelpMath.NeedsHand(Slope(35), 8, .2f, MaxSlope) && !HelpMath.NeedsHand(Slope(48), 8, .2f, MaxSlope) && HelpMath.NeedsHand(Slope(56), 8, .2f, MaxSlope), "no hand where they can walk up, but one where it is too steep");
        Check(HelpMath.NeedsHand(new[] { 0f, 0, 0, 1.5f, 1.5f }, 5, .2f, MaxSlope) && !HelpMath.NeedsHand(new[] { 0f, 0, .3f, .3f, .3f }, 5, .2f, MaxSlope), "and at a ledge, but not at a step");

        int tried = 0, steep = 0, outOf = 0, edges = 0, steepEnough = 0;
        foreach (var (seed, number) in new[] { (12345UL, 1), (7UL, 8), (99UL, 4) })
        {
            var m = MountainGenerator.Build(seed, number);
            foreach (var stage in m.Stages)
                foreach (var r in stage.Ravines)
                {
                    double dx = r.B.X - r.A.X, dz = r.B.Z - r.A.Z, length = Math.Sqrt(dx * dx + dz * dz);
                    (dx, dz) = (dx / length, dz / length);
                    foreach (double t in new[] { .1, .3, .5, .7, .9 })
                    foreach (int side in new[] { -1, 1 })
                    for (double from = 0; from < r.HalfWidth; from += .25)
                    foreach (double across in new[] { .6, 1.2, 1.8 })
                    {
                        double x = r.A.X + dx * length * t - dz * side * from, z = r.A.Z + dz * length * t + dx * side * from;
                        tried++;
                        bool allowed = Allowed(m, x, z, x - dz * side * across, z + dx * side * across, out float up);
                        if (up > 1) steep++;
                        if (allowed) outOf++;
                        if (Allowed(m, x, z, x - dz * side * across, z + dx * side * across, out _, true)) steepEnough++;
                    }
                }
            double width = m.Config.width;
            for (double z = 50; z < m.TotalLength; z += 40)
                for (double x = .5; x < m.Config.edgeWallWidth * .8; x += .5)
                {
                    if (Allowed(m, x + 1.2, z, x, z, out _)) edges++;
                    if (Allowed(m, width - x - 1.2, z, width - x, z, out _)) edges++;
                }
        }
        Console.WriteLine($"        {tried} places on ravine walls, {steep} of them rising more than a metre");
        Check(steepEnough > 100 && outOf == 0, $"nobody is pulled up a ravine's wall ({outOf}), though {steepEnough} would do if it weren't off limits");
        Check(edges == 0, $"nor up the mountain's edges ({edges})");

        Check(Within((p, t) => p.Help(t)) && Within((p, t) => p.Helped(t)), "both poses stay within what the body can do");
        var pose = new PlayerPose();
        pose.Stand(1); pose.Help(1);
        var down = PlayerBody.End(pose, true, false);
        pose.Stand(1); pose.Helped(1);
        var reach = PlayerBody.End(pose, true, false);
        Check(down.Z > .4f && down.Y < .8f && reach.Y > 1.3f, $"one reaches down and ahead, the other up ({down.Y:0.00} m and {reach.Y:0.00} m)");
        foreach (float late in new[] { 0f, .15f, .3f })
        {
            var (jumps, landings, twitch) = Pull(2, late);
            Check(jumps == 0 && landings == 0 && twitch < 25, $"2 m up, {late:0.00} s behind: no jump, no landing and no twitch ({twitch:0} degrees in a frame)");
        }
        return failures;
    }
}
