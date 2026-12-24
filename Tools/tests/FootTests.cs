// Tests for the sounds of feet (OnFoot/FootWatch.cs and Sound/FootNoise.cs, with the jumps and landings from Animation/WalkerMotion.cs).
using System;
using System.Linq;
using Downhill.Animation;
using Downhill.OnFoot;
using Downhill.Rules;
using Downhill.Rules.Mountain;
using Downhill.Sound;

static class FootTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    /// <summary>What was heard over a while.</summary>
    struct Heard { public int steps, jumps, lands; public float speed; }

    /// <summary>As FootSounds does it: the same WalkerMotion that moves the model says when they jump and land.</summary>
    /// <param name="at">Height of the feet and of the ground at a time, seconds.</param>
    static Heard Play(float seconds, float fps, Func<float, (float feet, float ground)> at, bool moving = false, float forward = 0f, WalkerMotion motion = null, float kg = 0f)
    {
        motion ??= new WalkerMotion();
        var watch = new FootWatch();
        var heard = new Heard();
        float dt = 1f / fps;
        var (before, below) = at(0f);
        int jumps = motion.Jumps, lands = motion.Landings;
        for (int i = 0; i * dt < seconds; i++)
        {
            var (feet, ground) = at(i * dt);
            float up = feet - before - (moving ? ground - below : 0f);
            (before, below) = (feet, ground);
            motion.Tick(new MotionSample { dt = dt, up = up, forward = forward * dt, gap = Math.Max(0f, feet - ground), shaky = moving, kg = kg, balance = 1f });
            bool landed = motion.Landings != lands && motion.LandedAt >= FootNoise.LeastLanding;
            if (motion.Jumps != jumps) heard.jumps++;
            if (landed) { heard.lands++; heard.speed = motion.LandedAt; }
            (jumps, lands) = (motion.Jumps, motion.Landings);
            if (watch.Tick(dt, motion.Phase, motion.Pace, motion.Airborne, landed)) heard.steps++;
        }
        return heard;
    }

    /// <summary>A jump at half a second, from flat ground.</summary>
    static Func<float, (float, float)> Jump(float speed) => t => (Math.Max(0f, t < 0.5f ? 0f : speed * (t - 0.5f) - 4.905f * (t - 0.5f) * (t - 0.5f)), 0f);

    public static int Run()
    {
        failures = 0;
        Console.WriteLine("Feet: steps, jumps and landings");
        float cycles = PlayerPose.StepRate(3f, PlayerPose.Stride(0f)) * 4f;
        foreach (float fps in new[] { 25f, 60f, 144f })
        {
            var walk = Play(4f, fps, t => (0f, 0f), forward: 3f);
            Check(Math.Abs(walk.steps - 2f * cycles) <= 2f && walk.jumps + walk.lands == 0, $"{fps} fps: walking is two steps in each cycle ({walk.steps} in {cycles:0.0}), and nothing else");
            var jump = Play(3f, fps, Jump(4.2f));
            Check(jump.jumps == 1 && jump.lands == 1 && Math.Abs(jump.speed - 4.2f) < 0.4f, $"{fps} fps: a jump is one jump and one landing, at {jump.speed:0.0} m/s");
            var piano = Play(3f, fps, Jump(1.8f), kg: 250f);
            Check(piano.jumps == 1 && piano.lands == 1, $"{fps} fps: so is a hop with a piano");
            var fall = Play(3f, fps, t => (t < 0.5f ? 2f : Math.Max(0f, 2f - 4.905f * (t - 0.5f) * (t - 0.5f)), t < 0.5f ? 2f : 0f));
            Check(fall.jumps == 0 && fall.lands == 1 && Math.Abs(fall.speed - 6.3f) < 0.5f, $"{fps} fps: stepping off a ledge is a landing at {fall.speed:0.0} m/s, but no jump");
        }
        Check(Play(3f, 60f, t => (0f, 0f), forward: 0.2f).steps == 0, "shuffling on the spot makes no steps");
        Check(Play(4f, 60f, t => (0f, 0f), forward: -2f).steps > 3, "walking backwards does");

        // Uphill at a sprint and over the crest.
        float Hill(float t) => t < 1f ? 3f * t : 3f - 1f * (t - 1f);
        float Over(float t) { float air = t - 1f; return air < 0f ? 3f * t : Math.Max(Hill(t), 3f + 3f * air - 4.905f * air * air); }
        Check(Play(3f, 60f, t => (Over(t), Hill(t)), forward: 5f).jumps == 0, "running over the top of a hill isn't a jump");
        foreach (float bump in new[] { 0.06f, 0.1f })
        {
            var random = new SeededRandom(3);
            var rough = Play(20f, 60f, t => (random.Range(0f, bump), 0f), forward: 5f);
            Check(rough.jumps + rough.lands == 0 && rough.steps > 20, $"nor are bumps of {bump * 100:0} cm, and the steps go on");
        }

        // Corrections: put higher up, then back down.
        foreach (float high in new[] { 0.12f, 0.2f, 0.3f, 0.8f, 2f })
        {
            var heard = new[]
            {
                Play(2f, 60f, t => (t > 1f && t < 1.017f ? high : 0f, 0f)),
                Play(2f, 60f, t => (t > 1f && t < 1.05f ? high : 0f, 0f)),
                Play(2f, 60f, t => (t > 1f && t < 1.1f ? high * (1.1f - t) * 10f : 0f, 0f)),
            };
            Check(heard.All(h => h.jumps + h.lands == 0), $"being put {high} m too high for a moment is neither a jump nor a landing");
        }

        // On a car's roof, which bounces and goes downhill.
        var roof = Play(5f, 60f, t => (2f - 5f * t + 0.15f * (float)Math.Sin(t * 9f) + 0.1f, 2f - 5f * t + 0.15f * (float)Math.Sin(t * 9f + 0.5f)), moving: true);
        Check(roof.jumps + roof.lands + roof.steps == 0, "standing on a moving roof is silent");

        // Knocked down by the landing itself: the model stops there, and FootSounds asks it how fast that was.
        var motion = new WalkerMotion();
        Play(0.95f, 60f, t => (5f - 4.905f * t * t, t < 0.1f ? 5f - 4.905f * t * t : 0f), motion: motion);
        Check(motion.Airborne && motion.FallSpeed > 7f, $"a fall that knocks them down is still known, at {motion.FallSpeed:0.0} m/s");
        motion = new WalkerMotion();
        Play(1f, 60f, t => (0f, 0f), motion: motion);
        Check(!motion.Airborne && motion.FallSpeed == 0f, "being run over on the ground isn't a landing");

        var watch = new FootWatch();
        Check(!watch.Tick(0.1f, 0.7f, 3f, false, false) && watch.Tick(0.2f, 0.1f, 3f, false, false) && !watch.Tick(0.2f, 0.6f, 3f, true, false) && !watch.Tick(0.1f, 0.1f, 3f, false, true) && !watch.Tick(0.1f, 0.6f, 3f, false, false) && watch.Tick(0.1f, 0.1f, 3f, false, false),
            "no step when first seen, in the air, or on top of a landing");

        Console.WriteLine("Feet: how they sound");
        var kinds = new[] { FootNoise.Step(Surface.Trail, false, false), FootNoise.Step(Surface.Grass, false, false), FootNoise.Step(Surface.Scree, false, false), FootNoise.Step(Surface.Trail, false, true), FootNoise.Step(null, true, true) };
        Check(kinds.Distinct().Count() == 5 && FootNoise.Step(null, false, true) == SoundId.StepDirt, "each sort of ground has its own steps, and the slope where players wait is never icy");
        Check(FootNoise.StepLoudness(7f, 0f) > FootNoise.StepLoudness(2f, 0f) && FootNoise.StepLoudness(2f, 200f) > FootNoise.StepLoudness(2f, 0f) && FootNoise.Pitch(200f) < FootNoise.Pitch(0f),
            "faster is louder, and a load makes them louder and deeper");
        Check(FootNoise.StepLoudness(1000f, 1e6f) <= FootNoise.MostStep && FootNoise.LandLoudness(1000f, 1e6f) <= FootNoise.MostLanding && FootNoise.StepLoudness(float.NaN, float.NaN) <= FootNoise.MostStep && FootNoise.Pitch(1e9f) >= 0.7f,
            "but never very loud");
        Check(4 * FootNoise.MostStep * new MixConfig().underVoices <= 0.2f, "and four people running at once leave a voice at least four fifths of the room");
        return failures;
    }
}
