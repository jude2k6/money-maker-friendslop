// Tests for emotes: their rules and wheel (Assets/Scripts/OnFoot/Emotes.cs), their poses
// (Animation/PlayerPose.Emotes.cs), and keeping a new default off a key the player had taken.
using System;
using Downhill.Animation;
using Downhill.Controls;
using Downhill.OnFoot;

static class EmoteTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    // The player model's joint limits, in PlayerJoint order (Tools/blender/characters.py). The hips slide is scaled with the model.
    static readonly float[] Low = { -.6f, -100, -40, -50, -35, -25, -80, -50, -30, 0, -190, -45, -145, -70, -190, -45, -145, -70, -125, -15, 0, -50, -125, -15, 0, -50 };
    static readonly float[] High = { .36f, 100, 40, 50, 60, 25, 80, 45, 30, 28, 70, 160, 0, 70, 70, 160, 0, 70, 65, 60, 140, 50, 65, 60, 140, 50 };

    static void Run(EmoteState s, float seconds, EmoteBlock block = EmoteBlock.None)
    {
        for (float t = 0f; t < seconds - .001f; t += .02f) s.Tick(.02f, block);
    }

    static void Poses()
    {
        var pose = new PlayerPose(); var before = new PlayerPose();
        foreach (Emote emote in Enum.GetValues(typeof(Emote)))
        {
            if (emote == Emote.None) continue;
            float length = EmoteRules.Loops(emote) ? 3f * PlayerPose.DanceSeconds : EmoteRules.Seconds(emote);
            string outside = null;
            double jump = 0, sunk = 0, moved = 0;
            const float Step = 1f / 120f;
            for (float t = 0f; t < length; t += Step)
            {
                pose.Stand(0f);
                pose.Perform(emote, t);
                for (int i = 0; i < pose.values.Length; i++)
                {
                    if (pose.values[i] < Low[i] - .01f || pose.values[i] > High[i] + .01f) outside = $"{(PlayerJoint)i} {pose.values[i]:0.0} at {t:0.00} s";
                    if (t > 0f) jump = Math.Max(jump, Math.Abs(pose.values[i] - before.values[i]) * (i == 0 ? 100 : 1));
                }
                // The lower foot, against the ground.
                double deg = Math.PI / 180, lowest = double.MaxValue;
                foreach (var leg in new[] { PlayerJoint.LegLPitch, PlayerJoint.LegRPitch })
                {
                    double hip = pose[leg] * deg, knee = pose.values[(int)leg + 2] * deg;
                    lowest = Math.Min(lowest, PlayerPose.Thigh + PlayerPose.Shin + pose[PlayerJoint.HipsHeight]
                        - PlayerPose.Thigh * Math.Cos(hip) - PlayerPose.Shin * Math.Cos(hip + knee));
                }
                sunk = Math.Min(sunk, lowest);
                before.Stand(0f);
                moved = Math.Max(moved, Math.Max(Math.Abs(pose[PlayerJoint.ArmRPitch] - before[PlayerJoint.ArmRPitch]), Math.Abs(pose[PlayerJoint.ArmLPitch] - before[PlayerJoint.ArmLPitch])));
                Array.Copy(pose.values, before.values, pose.values.Length);
            }
            Check(outside == null, $"{emote} keeps within the model's joints{(outside == null ? "" : ": " + outside)}");
            Check(jump < 12 && sunk > -.02 && moved > 30, $"  moves smoothly ({jump:0.0}), with its feet out of the ground ({sunk:0.000}) and an arm up to something ({moved:0})");
        }
        pose.Stand(0f); pose.Perform(Emote.Dance, .3f);
        before.Stand(0f); before.Perform(Emote.Dance, .3f + PlayerPose.DanceSeconds);
        bool same = true;
        for (int i = 0; i < pose.values.Length; i++) same &= Math.Abs(pose.values[i] - before.values[i]) < .01f;
        Check(same, "the dance joins up with itself");
        bool seated = true;
        foreach (var emote in EmoteRules.Choosable)
        {
            if (!EmoteRules.CanSit(emote)) continue;
            for (float t = 0f; t < EmoteRules.Seconds(emote); t += .02f)
            {
                var act = new PlayerPose(); act.Perform(emote, t);
                pose.Clear(); // sitting, one hand on a knee, legs bent, leaning
                pose[PlayerJoint.ChestPitch] = 8f; pose[PlayerJoint.ChestRoll] = 18f;
                pose[PlayerJoint.ArmLPitch] = -30f; pose[PlayerJoint.LegLPitch] = -80f;
                pose.AddBody(act, 1f); pose.TakeArms(act, emote, 1f);
                seated &= pose[PlayerJoint.LegLPitch] == -80f && pose[PlayerJoint.HipsHeight] == 0f && pose[PlayerJoint.ArmRPitch] == act[PlayerJoint.ArmRPitch]
                    && (pose[PlayerJoint.ArmLPitch] == -30f) == (emote != Emote.Cheer);
                for (int i = 0; i < pose.values.Length; i++) seated &= pose.values[i] >= Low[i] - .01f && pose.values[i] <= High[i] + .01f;
            }
        }
        Check(seated, "sitting, they only move the body, the head and the arms they need");
        pose.Perform(Emote.Cheer, .1f); pose.Talk(1f);
        before.Clear(); before.Talk(1f);
        Check(pose[PlayerJoint.Jaw] == before[PlayerJoint.Jaw], "a talking mouth still moves during an emote");
    }

    static void Rules()
    {
        var s = new EmoteState();
        Check(s.Request(Emote.Wave, EmoteBlock.None) && s.Current == Emote.Wave, "a player can wave");
        Check(!s.Request(Emote.Cheer, EmoteBlock.None) && s.Current == Emote.Wave, "but not start another at once");
        Run(s, EmoteRules.Cooldown + .05f);
        byte serial = s.Serial;
        Check(s.Request(Emote.Wave, EmoteBlock.None) && s.Serial != serial, "the same one again counts as new");
        Run(s, EmoteRules.Seconds(Emote.Wave) + .05f);
        Check(s.Current == Emote.None, "it ends by itself");
        Check(!s.Request(Emote.Payday, EmoteBlock.None) && !s.Request(Emote.None, EmoteBlock.None) && !s.Request((Emote)200, EmoteBlock.None),
            "nobody can ask for payday, nothing or nonsense");
        bool refused = true, stopped = true;
        foreach (EmoteBlock block in Enum.GetValues(typeof(EmoteBlock)))
        {
            if (block == EmoteBlock.None) continue;
            var other = new EmoteState();
            refused &= !other.Request(Emote.Dance, block) && other.Current == Emote.None;
            other.Request(Emote.Dance, EmoteBlock.None);
            other.Tick(.02f, block);
            stopped &= other.Current == Emote.None;
        }
        Check(refused && stopped, "moving, falling, riding, being dragged or carrying refuses and stops one");
        bool sits = true;
        foreach (var emote in EmoteRules.Choosable)
        {
            var passenger = new EmoteState();
            sits &= passenger.Request(emote, EmoteBlock.Seated) == (emote != Emote.Dance);
            passenger.Tick(.02f, EmoteBlock.Seated);
            sits &= (passenger.Current == emote) == (emote != Emote.Dance);
            passenger.Tick(.02f, EmoteBlock.Seated | EmoteBlock.Carrying);
            sits &= passenger.Current == Emote.None && !new EmoteState().Request(emote, EmoteBlock.Seated | EmoteBlock.Limp);
        }
        var paid = new EmoteState();
        paid.Celebrate();
        paid.Tick(.02f, EmoteBlock.Seated);
        Check(sits && paid.Current == Emote.None, "a passenger can do all but dance and celebrate, with their hands free");
        s.Request(Emote.Dance, EmoteBlock.None);
        Run(s, 60f);
        Check(s.Current == Emote.Dance, "a dance goes on");

        var client = new EmoteState();
        client.Show(s.Packed);
        Check(client.Current == Emote.Dance && client.Serial == s.Serial, "someone joining late is told of it");

        s.Celebrate();
        s.Tick(.02f, EmoteBlock.None);
        Check(s.Current == Emote.Payday, "payday takes over from whatever they were doing");
        var walking = new EmoteState();
        walking.Celebrate();
        Run(walking, 1f, EmoteBlock.Moving);
        walking.Tick(.02f, EmoteBlock.None);
        Check(walking.Current == Emote.Payday, "it waits for someone still moving to stop");
        var away = new EmoteState();
        away.Celebrate();
        Run(away, EmoteRules.PaydayWait + .1f, EmoteBlock.Carrying);
        away.Tick(.02f, EmoteBlock.None);
        var hit = new EmoteState();
        hit.Celebrate();
        hit.Stop();
        hit.Tick(.02f, EmoteBlock.None);
        Check(away.Current == Emote.None && hit.Current == Emote.None, "but not for long, and not past being knocked about");
    }

    static void Wheel()
    {
        var wheel = new EmoteWheel();
        wheel.Open();
        Check(wheel.Choice == Emote.Wave, "a tap of the button waves");
        bool all = true;
        for (int i = 0; i < EmoteRules.Choosable.Length; i++)
        {
            double a = i * 2 * Math.PI / EmoteRules.Choosable.Length;
            wheel.Open();
            wheel.Point(0f, 0f, (float)Math.Sin(a), (float)Math.Cos(a));
            wheel.Point(0f, 0f, 0f, 0f); // the stick springs back
            all &= wheel.Choice == EmoteRules.Choosable[i];
            wheel.Open();
            wheel.Point((float)Math.Sin(a) * 900f, (float)Math.Cos(a) * 900f, 0f, 0f);
            all &= wheel.Choice == EmoteRules.Choosable[i];
        }
        Check(all, "the stick and the mouse reach every emote");
        wheel.Pick(Emote.Dance);
        wheel.Open();
        wheel.Point(3f, -2f, .1f, .1f);
        Check(wheel.Choice == Emote.Dance && wheel.IsOpen, "without pointing it is the last one again");
        Check(EmoteWheel.Dismiss() && !wheel.IsOpen && !EmoteWheel.Dismiss(), "Escape closes the wheel first, once");
    }

    static void Bindings()
    {
        var emote = BindingPath.Plain("Emote", DeviceFamily.Keyboard, "<Keyboard>/g");
        var moved = BindingPath.Plain("Tow", DeviceFamily.Keyboard, "<Keyboard>/G");
        var plain = moved;
        moved.overridden = true;
        var pad = BindingPath.Plain("Tow", DeviceFamily.Gamepad, "<Keyboard>/g");
        pad.overridden = true;
        Check(BindingRules.IsTaken(emote, new[] { emote, moved }), "a new default gives way to a saved rebind on the same key");
        Check(!BindingRules.IsTaken(emote, new[] { emote, plain, pad }), "but not to a default, or the other device");
    }

    public static int Run()
    {
        Console.WriteLine("Emotes");
        Poses();
        Rules();
        Wheel();
        Bindings();
        return failures;
    }
}
