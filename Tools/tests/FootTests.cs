// Tests for the sounds of feet (OnFoot/FootWatch.cs and Sound/FootNoise.cs).
using System;
using System.Linq;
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

    /// <param name="at">Height of the feet and of the ground at a time, seconds.</param>
    static Heard Play(float seconds, float fps, Func<float, (float feet, float ground)> at, bool moving = false, float pace = 0f, float forward = 0f, FootWatch watch = null)
    {
        watch ??= new FootWatch();
        var heard = new Heard();
        float dt = 1f / fps;
        for (int i = 0; i * dt < seconds; i++)
        {
            float t = i * dt;
            var (feet, ground) = at(t);
            var news = watch.Tick(dt, 0f, feet, forward * t, Math.Max(0f, feet - ground), moving, t * 1.5f % 1f, pace);
            if (news.stepped) heard.steps++;
            if (news.jumped) heard.jumps++;
            if (news.landed) { heard.lands++; heard.speed = news.landedAt; }
        }
        return heard;
    }

    /// <summary>A jump at half a second, from flat ground.</summary>
    static Func<float, (float, float)> Jump(float speed) => t => (Math.Max(0f, t < 0.5f ? 0f : speed * (t - 0.5f) - 4.905f * (t - 0.5f) * (t - 0.5f)), 0f);

    public static int Run()
    {
        failures = 0;
        Console.WriteLine("Feet: steps, jumps and landings");
        foreach (float fps in new[] { 25f, 60f, 144f })
        {
            var walk = Play(4f, fps, t => (0f, 0f), pace: 3f, forward: 3f);
            Check(walk.steps >= 11 && walk.steps <= 12 && walk.jumps + walk.lands == 0, $"{fps} fps: walking is two steps in each cycle ({walk.steps} in 6), and nothing else");
            var jump = Play(3f, fps, Jump(4.2f));
            Check(jump.jumps == 1 && jump.lands == 1 && Math.Abs(jump.speed - 4.2f) < 0.4f, $"{fps} fps: a jump is one jump and one landing, at {jump.speed:0.0} m/s");
            var piano = Play(3f, fps, Jump(1.8f));
            Check(piano.jumps == 1 && piano.lands <= 1, $"{fps} fps: a hop with a piano is a jump");
            var fall = Play(3f, fps, t => (t < 0.5f ? 2f : Math.Max(0f, 2f - 4.905f * (t - 0.5f) * (t - 0.5f)), t < 0.5f ? 2f : 0f));
            Check(fall.jumps == 0 && fall.lands == 1 && Math.Abs(fall.speed - 6.3f) < 0.5f, $"{fps} fps: stepping off a ledge is a landing at {fall.speed:0.0} m/s, but no jump");
        }
        Check(Play(3f, 60f, t => (0f, 0f), pace: 0.2f).steps == 0, "shuffling on the spot makes no steps");

        // Uphill at a sprint and over the crest.
        float Hill(float t) => t < 1f ? 3f * t : 3f - 1f * (t - 1f);
        float Over(float t) { float air = t - 1f; return air < 0f ? 3f * t : Math.Max(Hill(t), 3f + 3f * air - 4.905f * air * air); }
        Check(Play(3f, 60f, t => (Over(t), Hill(t))).jumps == 0, "running over the top of a hill isn't a jump");
        var random = new SeededRandom(3);
        var rough = Play(20f, 60f, t => (random.Range(0f, 0.06f), 0f), pace: 5f);
        Check(rough.jumps + rough.lands == 0, "nor are small bumps");

        // Corrections: put higher up, then back down.
        foreach (float high in new[] { 0.3f, 0.8f, 2f })
        {
            var snap = Play(2f, 60f, t => (t > 1f && t < 1.05f ? high : 0f, 0f));
            var ease = Play(2f, 60f, t => (t > 1f && t < 1.1f ? high * (1.1f - t) * 10f : 0f, 0f));
            Check(snap.lands + ease.lands == 0, $"being put {high} m too high for a moment isn't a landing");
        }
        Check(Play(2f, 60f, t => (t > 1f && t < 1.1f ? 1.5f : 0f, 0f)).jumps == 0, "nor a jump, when it is faster than anyone can");
        var moved = Play(3f, 60f, t => (t < 1f ? 0f : Math.Max(-30f, 10f - 4.905f * (t - 1f) * (t - 1f)), t < 1f ? 0f : -30f));
        Check(moved.jumps + moved.lands == 0, "someone put high in the air makes no sound until they have stood on something");

        // On a car's roof, which bounces and goes downhill.
        var roof = Play(5f, 60f, t => (2f - 5f * t + 0.15f * (float)Math.Sin(t * 9f) + 0.1f, 2f - 5f * t + 0.15f * (float)Math.Sin(t * 9f + 0.5f)), moving: true, forward: 25f);
        Check(roof.jumps + roof.lands + roof.steps == 0, "standing on a moving roof is silent");

        // Knocked down by the landing itself.
        var watch = new FootWatch();
        Play(0.5f, 60f, t => (5f, 5f), watch: watch);
        Play(0.95f, 60f, t => (5f - 4.905f * t * t, 0f), watch: watch);
        var limp = watch.GoLimp();
        Check(limp.landed && limp.landedAt > 7f && !watch.GoLimp().landed && !watch.Airborne, "a fall that knocks them down lands once");
        watch = new FootWatch();
        Play(1f, 60f, t => (0f, 0f), watch: watch);
        Check(!watch.GoLimp().landed, "being run over on the ground isn't a landing");

        watch = new FootWatch();
        Play(0.75f, 60f, Jump(4.2f), watch: watch);
        Check(watch.Airborne && watch.Jumping && watch.AirTime > 0.2f, "in the air they are known to have jumped, and for how long");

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
