// Tests for stunts: what counts, and that it can't be farmed. No UnityEngine dependency, run with Tools/run-tests.sh.
using System;
using System.Linq;
using Downhill.Menus;
using Downhill.Rules.Economy;
using Downhill.Rules.Run;

static class StuntTests
{
    const float Dt = 0.02f;
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine($"  {(ok ? "pass" : "FAIL")}  {what}");
        if (!ok) failures++;
    }

    /// <summary>One player at the wheel, driven straight down the mountain.</summary>
    sealed class Drive
    {
        public readonly StuntJudge judge = new StuntJudge();
        public DriveSample s = new DriveSample { onWheels = true, speed = 20f };
        public int air, near, rescue;

        public void Tick()
        {
            judge.Step(Dt);
            judge.Drive(s, Dt);
            Count();
        }

        public void Count()
        {
            while (judge.Take(out var stunt))
                if (stunt.move == StyleMove.BigAir) air++;
                else if (stunt.move == StyleMove.NearMiss) near++;
                else rescue++;
        }

        public void Roll(float seconds, float speed = 20f)
        {
            s.speed = speed;
            s.airborne = false;
            s.onWheels = true;
            for (float t = 0f; t < seconds; t += Dt) { s.z += speed * Dt; Tick(); }
        }

        public void Fly(float seconds, float speed = 20f, float down = 0f, bool lands = true)
        {
            s.speed = Math.Max(speed, down);
            s.airborne = true;
            s.onWheels = false;
            for (float t = 0f; t < seconds; t += Dt) { s.z += speed * Dt; s.y -= down * Dt; Tick(); }
            s.airborne = false;
            s.onWheels = lands;
        }

        public void Jump(float seconds = 1.5f, float speed = 20f, float down = 0f)
        {
            Fly(seconds, speed, down);
            Roll(3f, speed);
        }
    }

    public static int Run()
    {
        failures = 0;
        BigAir();
        NearMisses();
        Rescues();
        var till = KaChing.Samples(22050);
        Check(till.All(v => Math.Abs(v) <= 1f) && till.Max() > 0.4f && Math.Abs(till[^1]) < 0.01f, "the till rings loudly enough and doesn't end in a click");
        return failures;
    }

    static void BigAir()
    {
        Console.WriteLine("Stunts: big air");
        var d = new Drive();
        d.Roll(1f);
        d.Jump();
        Check(d.air == 1, "a long jump landed on its wheels counts, once");
        d = new Drive(); d.Roll(1f); d.Jump(0.6f);
        Check(d.air == 0, "a hop doesn't");
        d = new Drive(); d.Roll(1f); d.Jump(2f, speed: 5f);
        Check(d.air == 0, "nor does going almost straight up");
        d = new Drive(); d.Roll(1f); d.Jump(2f, speed: 20f, down: 20f);
        Check(d.air == 0, "nor does falling off the mountain");

        d = new Drive(); d.Roll(1f); d.Fly(1.5f, lands: false);
        for (int i = 0; i < 300; i++) d.Tick();
        d.Roll(3f);
        Check(d.air == 0, "landing on the roof is worth nothing, even once flipped back");
        d = new Drive(); d.Roll(1f); d.Fly(1.5f); d.judge.NotDriving(0); d.Roll(3f);
        Check(d.air == 0, "nor is being thrown out or wrecked by it");
        d = new Drive(); d.Roll(1f); d.s.airborne = true; d.s.z += 60f; d.Jump();
        Check(d.air == 0, "being put somewhere else isn't flying");
        d = new Drive(); d.Fly(3f); d.Roll(3f);
        Check(d.air == 0, "nor is a flight nobody saw begin");

        d = new Drive();
        d.Roll(1f);
        for (int i = 0; i < 10; i++) { d.s.z = 100f; d.Roll(9f, speed: 0.1f); d.Jump(); }
        Check(d.air == 1, "the same ramp pays once, however often");
        d.judge.NewStage();
        d.s.z = 100f; d.Roll(9f, speed: 0.1f); d.Jump();
        Check(d.air == 1, "on the next stage too");
        d = new Drive();
        for (int i = 0; i < 12; i++) { d.Roll(9f); d.Jump(); }
        Check(d.air == new StuntConfig().bigAirsPerStage, "there is a limit for each stage");
        d.judge.NewStage();
        d.Roll(9f); d.Jump();
        Check(d.air == new StuntConfig().bigAirsPerStage + 1, "which starts again on the next");
        d = new Drive(); d.Roll(1f); d.Jump(); d.Jump();
        Check(d.air == 1, "two in a row need a rest between them");
    }

    static void NearMisses()
    {
        Console.WriteLine("Stunts: near misses");
        var d = new Drive();
        d.Roll(1f);
        Check(d.judge.Passed(0, 0.3f) && d.near == 0, "a near miss isn't paid at once");
        d.Roll(1f);
        Check(d.near == 1, "but once they have got away with it");
        d.Roll(1f);
        Check(!d.judge.Passed(0, 0.3f), "and the next needs a rest first");

        d = new Drive(); d.Roll(1f); d.judge.Passed(0, 0.3f); d.Roll(0.3f); d.s.touching = true; d.Tick(); d.s.touching = false; d.Roll(2f);
        Check(d.near == 0, "hitting something straight after spoils it");
        d = new Drive(); d.Roll(1f); d.s.touching = true; d.Tick(); d.s.touching = false; d.Roll(0.2f);
        Check(!d.judge.Passed(0, 0.3f), "as does scraping along something before");
        d = new Drive(); d.Roll(1f, speed: 8f);
        Check(!d.judge.FastEnough(0) && !d.judge.Passed(0, 0.3f), "slowly doesn't count");
        d = new Drive(); d.Roll(1f);
        Check(!d.judge.Passed(0, 1.5f) && !d.judge.Passed(0, float.NaN) && !d.judge.Passed(5, 0.3f), "nor does a wide miss, or someone who isn't driving");

        d = new Drive();
        for (int i = 0; i < 20; i++) { d.Roll(7f); d.judge.Passed(0, 0.1f); }
        Check(d.near == new StuntConfig().nearMissesPerStage, "there is a limit for each stage");
        d = new Drive();
        for (int i = 0; i < 5; i++) { d.s.z = 0f; d.Roll(7f); d.s.z = 500f; d.Roll(1f); d.judge.Passed(0, 0.1f); d.Roll(1f); }
        Check(d.near == 1, "going round and round one tree pays once");
    }

    static void Rescues()
    {
        Console.WriteLine("Stunts: rescues");
        const int Nobody = CargoItem.Nobody;
        var d = new Drive();
        float z = 0f;
        void Carry(int victim, int helper, float metres, float step = 0.3f)
        {
            for (float gone = 0f; gone < metres; gone += Math.Abs(step)) { z += step; d.judge.Step(Dt); d.judge.At(victim, z, helper); }
            d.Count();
        }
        d.judge.At(1, z, Nobody);
        Carry(1, 0, 60f);
        Check(d.rescue == 0, "a short lift isn't a rescue");
        Carry(1, Nobody, 30f);
        Carry(1, 0, 70f);
        Check(d.rescue == 1, "a long one is, with a break in it");
        d.judge.NewStage();
        Carry(1, 0, 400f);
        Carry(0, 1, 400f);
        Check(d.rescue == 1, "the same two can't do it again on that mountain, either way round");
        Carry(2, 0, 400f);
        Check(d.rescue == 2, "someone else can be rescued");
        Carry(3, 0, 400f);
        Check(d.rescue == 2, "but only one a stage");

        d = new Drive();
        z = 0f;
        d.judge.At(1, z, Nobody);
        for (int i = 0; i < 20; i++) { Carry(1, 0, 50f); Carry(1, 0, 50f, step: -0.3f); }
        Check(d.rescue == 0, "up and down the same slope gets nobody anywhere");
        d.judge.At(1, 5000f, 0);
        d.Count();
        Check(d.rescue == 0, "nor does being fetched to camp");
        d = new Drive();
        z = 0f;
        for (int i = 0; i < 8; i++) Carry(1, i % 2 == 0 ? 0 : 2, 100f);
        Check(d.rescue == 0, "passing someone back and forth starts it over");
    }
}
