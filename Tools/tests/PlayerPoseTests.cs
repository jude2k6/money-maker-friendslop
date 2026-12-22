// Tests for the player's poses and animal gaits (Assets/Scripts/Animation/PlayerPose.cs).
using System;
using Downhill.Animation;

static class PlayerPoseTests
{
    static int failures;
    const double Deg = Math.PI / 180;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    /// <summary>An ankle or palm, from its hip or shoulder, worked out the way ModelJoint turns parts: x outermost, then z, then the bend.</summary>
    static (double x, double y, double z) End(PlayerPose pose, bool arm, bool left)
    {
        int i = (int)(arm ? left ? PlayerJoint.ArmLPitch : PlayerJoint.ArmRPitch : left ? PlayerJoint.LegLPitch : PlayerJoint.LegRPitch);
        double pitch = pose.values[i] * Deg, outward = pose.values[i + 1] * Deg * (left ? -1 : 1), bend = pose.values[i + 2] * Deg;
        double upper = arm ? PlayerPose.UpperArm : PlayerPose.Thigh, lower = arm ? PlayerPose.Forearm : PlayerPose.Shin;
        double y = -upper - lower * Math.Cos(bend), z = -lower * Math.Sin(bend);
        double x = -y * Math.Sin(outward), y2 = y * Math.Cos(outward);
        return (x, y2 * Math.Cos(pitch) - z * Math.Sin(pitch), y2 * Math.Sin(pitch) + z * Math.Cos(pitch));
    }

    static double Miss(bool arm, bool left, float x, float y, float z)
    {
        var pose = new PlayerPose();
        pose.Reach(arm, left, x, y, z);
        var e = End(pose, arm, left);
        return Math.Sqrt(Math.Pow(e.x - x, 2) + Math.Pow(e.y - y, 2) + Math.Pow(e.z - z, 2));
    }

    public static int Run()
    {
        Console.WriteLine("Player poses");
        Check(Miss(true, false, -.05f, -.1f, .38f) < .002 && Miss(true, true, .05f, -.1f, .38f) < .002, "hands land on the steering wheel");
        Check(Miss(true, false, .12f, .25f, .25f) < .002 && Miss(true, true, -.15f, .3f, .1f) < .002, "and reach up and out to the side");
        Check(Miss(false, false, .02f, -.2f, .46f) < .002 && Miss(false, true, 0f, -.4f, .3f) < .002, "feet land on the pedals");
        var far = new PlayerPose();
        far.Reach(true, false, 0f, 0f, 3f);
        var e = End(far, true, false);
        Check(e.z > .49 && Math.Abs(e.y) < .02, "an arm points at what it can't reach");

        var walk = new PlayerPose(); var before = new PlayerPose();
        foreach (float speed in new[] { .6f, 1.4f, 3f, 5f })
        {
            double lowest = 0, highest = -1, slide = 0, jump = 0; int samples = 0;
            const int N = 400;
            double rate = PlayerPose.StepRate(speed), lastZ = 0; bool wasDown = false;
            before.Walk(1f - 1f / N, speed);
            for (int i = 0; i < N; i++)
            {
                walk.Walk(i / (float)N, speed);
                for (int j = 0; j < walk.values.Length; j++) jump = Math.Max(jump, Math.Abs(walk.values[j] - before.values[j]) * (j == 0 ? 100 : 1));
                Array.Copy(walk.values, before.values, walk.values.Length);
                var l = End(walk, false, true); var r = End(walk, false, false);
                double leg = PlayerPose.Thigh + PlayerPose.Shin, height = walk[PlayerJoint.HipsHeight];
                double left = leg + height + l.y, right = leg + height + r.y; // above the ground
                lowest = Math.Min(lowest, Math.Min(left, right)); highest = Math.Max(highest, Math.Min(left, right));
                bool down = i / (double)N < PlayerPose.Duty(speed);
                if (down && wasDown) { slide += (lastZ - l.z) * N * rate; samples++; }
                wasDown = down; lastZ = l.z;
            }
            Check(lowest > -.02 && highest < .07, $"at {speed} m/s the feet stay out of the ground ({lowest:0.000}) and near it ({highest:0.000})");
            Check(Math.Abs(slide / samples - speed) < speed * .12, $"  and a planted foot moves back at {slide / samples:0.00} m/s");
            Check(jump < 9, $"  with no jumps in the cycle ({jump:0.0})");
        }
        Check(PlayerPose.StepRate(0f) == 0f && PlayerPose.StepRate(5f) < 4f, "standing still takes no steps, and running isn't a blur");

        AnimalGait.Leg(0, .75f, 25f, 0f, out _, out float front);
        AnimalGait.Leg(3, .75f, 25f, 0f, out _, out float rear);
        Check(front > 10f && rear < -10f, "animals fold front knees back and rear hocks forward");
        AnimalGait.Leg(1, .3f, 25f, 0f, out float a, out _); AnimalGait.Leg(2, .3f, 25f, 0f, out float b, out _);
        Check(Math.Abs(a - b) < .001f, "opposite corners trot together");
        return failures;
    }
}
