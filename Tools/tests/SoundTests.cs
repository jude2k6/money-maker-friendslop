// Tests for the made-up sounds, how they are mixed, what a car sounds like and its horn (the Unity-free half of
// SoundStage, CarSound and CarHorn).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Downhill.Animation;
using Downhill.Cars;
using Downhill.Radio;
using Downhill.Rules;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Mountain;
using Downhill.Sound;

static class SoundTests
{
    static int failures;
    static readonly Dictionary<SoundId, float[]> Sounds = new Dictionary<SoundId, float[]>();

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        Clips();
        Mixing();
        Rendered();
        Engines();
        Damage();
        Jolts();
        Road();
        Horns();
        return failures;
    }

    // ---------- The clips ----------

    static void Clips()
    {
        Console.WriteLine("Sounds: made from sums");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var ids = (SoundId[])Enum.GetValues(typeof(SoundId));
        foreach (var id in ids) Sounds[id] = SoundRecipes.Make(id);
        Console.WriteLine($"        {ids.Length} sounds, {Sounds.Values.Sum(s => s.Length) * 4 / 1e6:0.0} MB, made in {clock.ElapsedMilliseconds} ms");

        string Wrong(Func<SoundId, float[], bool> ok, bool? loops = null) => string.Join(", ", ids.Where(id => loops == null || SoundRecipes.Loops(id) == loops).Where(id => !ok(id, Sounds[id])));
        void All(string what, Func<SoundId, float[], bool> ok, bool? loops = null)
        {
            string wrong = Wrong(ok, loops);
            Check(wrong.Length == 0, what + (wrong.Length > 0 ? ": not " + wrong : ""));
        }
        All("every one is a number all through, and none is clipped", (id, s) => s.All(v => !float.IsNaN(v) && Math.Abs(v) <= Synth.Loudest + 1e-4f));
        All("and none is silent", (id, s) => s.Max(v => Math.Abs(v)) > 0.89f && Math.Sqrt(s.Average(v => (double)v * v)) > 0.01);
        All("loops meet without a click", (id, s) =>
        {
            double step = 0;
            for (int i = 1; i < s.Length; i++) step = Math.Max(step, Math.Abs(s[i] - s[i - 1]));
            return Math.Abs(s[0] - s[^1]) <= step + 1e-6;
        }, loops: true);
        All("nor does the slope change there more than anywhere else", (id, s) =>
        {
            double bend = 0;
            for (int i = 2; i < s.Length; i++) bend = Math.Max(bend, Math.Abs(s[i] - 2 * s[i - 1] + s[i - 2]));
            return Math.Abs(s[1] - 2 * s[0] + s[^1]) <= bend + 1e-6 && Math.Abs(s[0] - 2 * s[^1] + s[^2]) <= bend + 1e-6;
        }, loops: true);
        All("loops are centred, so that starting one doesn't thump", (id, s) => Math.Abs(s.Average()) < 0.01, loops: true);
        All("the others start and end in silence", (id, s) => Math.Abs(s[0]) < 1e-4 && Math.Abs(s[^1]) < 0.01, loops: false);
        All("the sum of what is left never says too little", (id, s) =>
        {
            var peaks = SoundRecipes.PeaksLeft(s);
            for (int i = 0; i < s.Length; i++)
                if (Math.Abs(s[i]) > peaks[(int)((long)i * SoundRecipes.PeakSteps / s.Length)] + 1e-6f) return false;
            return true;
        });
        Check(SoundRecipes.Make(SoundId.CrashHeavy).SequenceEqual(Sounds[SoundId.CrashHeavy]) && SoundRecipes.Make(SoundId.EngineOwn).SequenceEqual(Sounds[SoundId.EngineOwn]),
            "they come out the same every time");
        Check(ids.Select(id => Sounds[id].Take(4000).Aggregate(17L, (h, v) => h * 31 + (long)(v * 1e5))).Distinct().Count() == ids.Length, "and no two are alike");

        var stuffs = Enum.GetNames(typeof(CargoStuff));
        Check(new[] { "Rattle", "Thump", "Break" }.All(kind => stuffs.Select((s, i) => ((SoundId)Enum.Parse(typeof(SoundId), kind + "Wood") + i).ToString() == kind + s).All(ok => ok)), "cargo sounds are in the order that CargoStuff gives");
        Check(CargoCatalogue.All.Select(t => CarNoise.StuffOf(t.id)).Distinct().Count() == stuffs.Length && CarNoise.StuffOf("something new") == CargoStuff.Wood && CarNoise.StuffOf("pig") == CargoStuff.Wood && CarNoise.StuffOf("pig", uncrated: true) == CargoStuff.Soft, "every sort of stuff is some cargo, and new cargo has a sound");
    }

    // ---------- The mix ----------

    static void Mixing()
    {
        Console.WriteLine("Sounds: the mix");
        var config = new MixConfig();
        var random = new SeededRandom(5);
        var mix = new SoundMix(config);
        var lines = Enumerable.Range(0, 55).Select(i => new MixLine { importance = random.Range(0.7f, 3f) }).ToList();
        bool fits = true, few = true, sane = true;
        const float dt = 1f / 60f;
        for (int step = 0; step < 3000; step++)
        {
            foreach (var line in lines) if (random.Chance(0.05f)) { line.wanted = random.Range(-0.2f, 1.4f); line.changing = random.Chance(0.2f); }
            if (step == 700) lines[3].wanted = float.NaN;
            if (step == 800) lines[4].wanted = float.PositiveInfinity;
            float shots = random.Chance(0.1f) ? random.Range(0f, 5f) : step == 900 ? float.NaN : 0f;
            mix.Step(step % 7 == 0 ? 0.1f : dt, lines, shots, step / 300 % 2 == 1);
            float sum = lines.Sum(l => l.Gain) * Synth.Loudest + (shots > 0f ? shots : 0f);
            fits &= sum * mix.Master <= config.headroom + 1e-4f;
            few &= lines.Count(l => l.Chosen) <= config.mostLoops;
            sane &= mix.Master >= 0f && mix.Master <= 1f && lines.All(l => l.Gain >= 0f && l.Gain <= 1f);
        }
        Check(fits, "however much goes on, it never adds up to more than its share");
        Check(few && sane, $"never more than {config.mostLoops} loops are picked, and no nonsense gets in");
        Check(config.mostLoops + config.mostShots <= 24, "and Unity's 32 voices leave room for the CB, storm and rockets");

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) mix.Step(dt, lines, 0.1f, false);
        Check(GC.GetAllocatedBytesForCurrentThread() - before == 0, "mixing makes no garbage");

        // One horn among a crowd of louder rattles.
        mix = new SoundMix(config);
        lines = Enumerable.Range(0, 20).Select(i => new MixLine { wanted = 0.4f + i * 0.001f, importance = 0.7f }).ToList();
        var horn = new MixLine { wanted = 0.3f, importance = 3f };
        lines.Add(horn);
        for (int i = 0; i < 60; i++) mix.Step(dt, lines, 0f, false);
        Check(horn.Chosen && horn.Gain > 0.29f, "a horn keeps its place among rattles that are louder");
        var picked = lines.Where(l => l.Chosen).ToList();
        for (int i = 0; i < 60; i++) { foreach (var l in lines) if (l != horn) l.wanted = random.Range(0.38f, 0.44f); mix.Step(dt, lines, 0f, false); }
        Check(picked.All(l => l.Chosen), "sounds that are about as loud don't take turns");
        horn.wanted = 0f;
        float last = horn.Gain;
        mix.Step(dt, lines, 0f, false);
        bool eases = horn.Gain > last * 0.3f && horn.Gain < last;
        for (int i = 0; i < 60; i++) mix.Step(dt, lines, 0f, false);
        Check(eases && horn.Silent, "one that stops fades out first, and then lets go of its place");

        foreach (var l in lines) l.wanted = 0f;
        mix.Step(dt, lines, 0f, false);
        for (int i = 0; i < 120; i++) mix.Step(dt, lines, 0f, false);
        float open = mix.Master;
        for (int i = 0; i < 12; i++) mix.Step(dt, lines, 0f, true);
        float under = mix.Duck;
        for (int i = 0; i < 300; i++) mix.Step(dt, lines, 0f, true);
        Check(open > 0.99f && under < 0.35f && Math.Abs(mix.Duck - config.underVoices) < 0.01f, $"it makes way for a voice within a fifth of a second (down to {under:0.00}, then {mix.Duck:0.00})");
        Check(config.headroom * config.underVoices < 0.25f, "and leaves the voice more than three quarters of the room");
        mix.Step(dt, lines, 0f, false);
        Check(mix.Duck < 0.35f, "and it comes back gently");

        var radio = new RadioReceiver();
        var nearby = new ProximityMixer();
        nearby.Place(1, 1f, 1f);
        bool silent = !radio.Receiving && !nearby.AnyPlaying;
        int index = 0;
        var packet = RadioCodec.Encode(new float[RadioCodec.FrameSamples], ref index);
        radio.Push(1, 0, packet);
        nearby.Push(1, 0, packet);
        Check(silent && radio.Receiving && nearby.AnyPlaying, "someone talking is noticed, on the CB or nearby");

        Check(SoundMix.Carry(3f, 12f, 100f) == 1f && SoundMix.Carry(100f, 12f, 100f) == 0f && SoundMix.Carry(float.NaN, 12f, 100f) == 0f
            && SoundMix.Carry(50f, 12f, 100f) > SoundMix.Carry(51f, 12f, 100f) && SoundMix.Carry(56f, 12f, 100f) < 0.3f, "sounds fade with distance, and are gone where they should be");

        var levels = new float[] { 0.5f, 0.1f, 0.4f };
        Check(SoundMix.PlaceFor(0.6f, levels) == 1 && SoundMix.PlaceFor(0.12f, levels) == -1, "a loud crash takes the place of the quietest sound, and a quiet one is left out");
        levels[2] = 0f;
        Check(SoundMix.PlaceFor(0.01f, levels) == 2, "a free place goes to anything");
    }

    /// <summary>Plays five wrecks at full tilt through the real mix, as Unity would, and looks at what comes out.</summary>
    static void Rendered()
    {
        Console.WriteLine("Sounds: five cars, played through");
        const int block = 368; // a sixtieth of a second
        var config = new MixConfig();
        var mix = new SoundMix(config);
        var random = new SeededRandom(9);
        var engines = Enumerable.Range(0, 5).Select(i => new EngineSound((ulong)i + 1)).ToArray();
        var kinds = new LoanerBody?[] { null, LoanerBody.MilkFloat, LoanerBody.GolfCart, LoanerBody.Hearse, null }.Select(EngineKind.Of).ToArray();
        var voices = new List<(MixLine line, float[] clip, double[] at, float[] last)>();
        void Voice(SoundId id) => voices.Add((new MixLine(), Sounds[id], new double[1], new float[1]));
        foreach (var k in kinds) foreach (var id in new[] { k.smooth, k.strained, SoundId.Clatter, SoundId.RollScree, SoundId.SlideGravel, SoundId.Grind, k.loose, SoundId.RattleChina, k.horn }) Voice(id);
        var lines = voices.Select(v => v.line).ToList();
        var pitches = new float[voices.Count];
        var shot = Sounds[SoundId.CrashHeavy];
        var peaks = SoundRecipes.PeaksLeft(shot);
        int shotAt = shot.Length;

        double most = 0;
        bool real = true;
        for (int step = 0; step < 900; step++)
        {
            for (int c = 0; c < 5; c++)
            {
                engines[c].Step(1f / 60f, kinds[c], new EngineWork { running = step % 400 > 5, pace = step % 200 / 200f, push = step % 90 < 60 ? 1f : 0f, labour = 0.6f, wear = 1f, tone = 1f });
                float[] wants = { engines[c].Smooth, engines[c].Strained, engines[c].Clatter, 0.4f, 0.6f, 0.9f, 0.5f, 0.5f, 0.75f };
                for (int v = 0; v < 9; v++) { lines[c * 9 + v].wanted = wants[v]; pitches[c * 9 + v] = v < 2 ? engines[c].Pitch : 1f; }
            }
            if (step % 120 == 0) shotAt = 0;
            float left = shotAt < shot.Length ? peaks[(int)((long)shotAt * SoundRecipes.PeakSteps / shot.Length)] : 0f, was = mix.Master;
            mix.Step(1f / 60f, lines, left, voices: false);
            var mixed = new double[block];
            for (int v = 0; v < voices.Count; v++)
            {
                var (line, clip, at, last) = voices[v];
                float now = line.Gain * mix.Master;
                for (int i = 0; i < block; i++)
                {
                    float volume = last[0] + (now - last[0]) * Math.Min(1f, i / 64f);
                    int k = (int)at[0];
                    double between = at[0] - k;
                    mixed[i] += volume * (clip[k] * (1 - between) + clip[(k + 1) % clip.Length] * between);
                    at[0] = (at[0] + pitches[v]) % clip.Length;
                }
                last[0] = now;
            }
            for (int i = 0; i < block && shotAt < shot.Length; i++) mixed[i] += shot[shotAt++] * mix.Master;
            foreach (double s in mixed) { real &= !double.IsNaN(s); most = Math.Max(most, Math.Abs(s)); }
        }
        Check(real && most <= 1.0, $"five wrecks crashing with every horn on don't distort (peak {most:0.00})");
        Check(most > 0.2, "and can be heard");
    }

    // ---------- Engines ----------

    static EngineSound Settled(EngineKind kind, EngineWork w, float seconds = 3f)
    {
        var e = new EngineSound(3);
        for (float t = 0; t < seconds; t += 1f / 60f) e.Step(1f / 60f, kind, w);
        return e;
    }

    static void Engines()
    {
        Console.WriteLine("Sounds: engines");
        var own = EngineKind.Of(null);
        var kinds = new LoanerBody?[] { null, LoanerBody.MilkFloat, LoanerBody.GolfCart, LoanerBody.Hearse }.Select(EngineKind.Of).ToArray();
        Check(kinds.Select(k => k.smooth).Distinct().Count() == 4 && kinds.Select(k => k.strained).Distinct().Count() == 4 && kinds.Select(k => k.horn).Distinct().Count() == 4
            && kinds.All(k => SoundRecipes.Loops(k.smooth) && SoundRecipes.Loops(k.strained) && SoundRecipes.Loops(k.horn) && SoundRecipes.Loops(k.loose)), "every body has an engine and a horn of its own");
        Check(Enum.GetValues(typeof(LoanerBody)).Cast<LoanerBody>().All(b => EngineKind.Of(b) != own), "and no loaner falls back on the player's own");

        var idle = new EngineWork { running = true, tone = 1f };
        var quiet = Settled(own, idle);
        Check(quiet.Smooth > 0.1f && quiet.Strained == 0f && Math.Abs(quiet.Pitch - own.low) < 0.01f, "it idles");
        Check(Settled(EngineKind.Of(LoanerBody.MilkFloat), idle).Smooth == 0f, "an electric one doesn't");
        Check(Settled(own, new EngineWork { tone = 1f }).Smooth == 0f, "with nobody in it there is nothing to hear");

        var flat = new EngineWork { running = true, pace = 0.5f, push = 1f, tone = 1f };
        var hill = flat;
        hill.labour = 1f;
        var level = Settled(own, flat);
        var climbing = Settled(own, hill);
        Check(climbing.Strained > level.Strained * 2f && climbing.Pitch < level.Pitch && climbing.Smooth < level.Smooth, "uphill it strains, and bogs down");
        var light = flat;
        light.tone = 2f;
        Check(Settled(own, light).Pitch > level.Pitch * 1.05f, "a rocket or a stripped car sounds higher, a loaded one lower");

        var e = new EngineSound(1);
        int up = 0, down = 0, gear = 0;
        bool smooth = true, inRange = true;
        float last = own.low;
        for (int i = 0; i < 1200; i++)
        {
            float pace = i < 600 ? i / 600f : (1200 - i) / 600f;
            e.Step(1f / 60f, own, new EngineWork { running = true, pace = pace, push = i < 600 ? 1f : 0f, tone = 1f });
            if (e.Gear > gear) up++;
            if (e.Gear < gear) down++;
            gear = e.Gear;
            smooth &= Math.Abs(e.Pitch - last) < 0.25f;
            last = e.Pitch;
            inRange &= e.Pitch >= 0.1f && e.Pitch <= 3f && e.Smooth >= 0f && e.Smooth + e.Strained <= 1f && e.Clatter == 0f && !e.Backfired;
        }
        Check(up == own.gears - 1 && down == own.gears - 1, "it goes up through its gears once and down once");
        Check(smooth && inRange, "without jumping, and a sound engine never misses or bangs");

        (float loud, int bangs, float clatter) Beaten(float wear)
        {
            var w = new EngineSound(8);
            float least = 1f, clatter = 0f;
            int bangs = 0;
            for (int i = 0; i < 60 * 120; i++)
            {
                w.Step(1f / 60f, own, new EngineWork { running = true, pace = 0.7f, push = i % 240 < 160 ? 0.8f : 0f, wear = wear, tone = 1f });
                if (i > 120) least = Math.Min(least, w.Smooth + w.Strained);
                if (w.Backfired) bangs++;
                clatter = Math.Max(clatter, w.Clatter);
            }
            return (least, bangs, clatter);
        }
        var (whole, wreck) = (Beaten(0f), Beaten(1f));
        Check(wreck.loud < whole.loud * 0.4f && wreck.clatter > 0.2f && whole.clatter == 0f, "a wrecked one misses beats and knocks");
        Check(wreck.bangs >= 6 && wreck.bangs <= 60 && whole.bangs == 0, $"and backfires now and then ({wreck.bangs} times in two minutes)");

        e = new EngineSound(1);
        e.Step(0.02f, own, idle);
        Check(!e.Started, "nobody hears a car start that was already running");
        e.Step(0.02f, own, default);
        bool stopped = e.Stopped;
        e.Step(0.02f, own, idle);
        Check(stopped && e.Started && e.Smooth == 0f, "getting out stops it, and getting in turns it over first");
        for (int i = 0; i < 60; i++) e.Step(0.02f, own, idle);
        Check(e.Smooth > 0f && !e.Started, "then it catches");
        e.Step(float.NaN, own, new EngineWork { running = true, pace = float.NaN, push = float.PositiveInfinity, labour = float.NaN, wear = float.NaN, tone = float.NaN });
        e.Step(0.02f, own, flat);
        Check(!float.IsNaN(e.Pitch + e.Smooth + e.Strained + e.Clatter), "nonsense from the physics doesn't stick");

        // What a client works out against what is really going on: 7.5 m/s^2 at a standstill.
        float Guess(float throttle, float uphill, float speed)
        {
            float pace = speed / 30f, moving = throttle * 7.5f * (1f - pace) - 9.81f * uphill - 0.05f * speed;
            return EngineSound.GuessPush(moving, uphill, speed, pace, 0.05f, 7.5f);
        }
        Check(Math.Abs(Guess(1f, 0f, 10f) - 1f) < 0.02f && Math.Abs(Guess(0.5f, 0.2f, 10f) - 0.5f) < 0.02f && Guess(0f, -0.3f, 15f) < 0.02f,
            "other machines can tell the throttle from how a car moves, and coasting downhill from driving");
        Check(EngineSound.GuessPush(-10f, 0f, 20f, 0.6f, 0.05f, 7.5f) == 0f && EngineSound.GuessPush(-6f, 0f, -3f, 0.1f, 0.05f, 7.5f) > 0.8f, "braking isn't pushing, but reversing is");
    }

    // ---------- Damage ----------

    static void Damage()
    {
        Console.WriteLine("Sounds: damage");
        var d = new CarDamageState();
        Check(CarNoise.EngineWear(d) == 0f && CarNoise.Looseness(d) == 0f, "a whole car makes no noise about it");
        var before = DamageHeard.Of(d);
        var none = DamageHeard.Of(d).Since(before);
        Check(none.severity == 0f && !none.repaired && !none.sprung && !none.wheelOff && !none.torn, "nothing happens, nothing is heard");

        // As CarDamage.ApplyHit does to a front corner.
        void Hit(float severity)
        {
            d.wheelLoose[0] = Math.Min(1f, d.wheelLoose[0] + severity * 0.7f);
            d.axleBend = Math.Max(-1f, d.axleBend - severity * 0.5f);
            if (severity > 0.4f) d.steeringJam = Math.Max(-1f, d.steeringJam - severity * 0.5f);
            d.loosePanels |= CarPanelHits.Sprung(-0.5f, 1.7f, severity);
            d.windshield = Math.Min(1f, d.windshield + CarPanelHits.Windshield(0.6f, 1.7f, severity));
        }
        Hit(0.5f);
        var news = DamageHeard.Of(d).Since(before);
        Check(Math.Abs(news.severity - 0.5f) < 0.01f && news.sprung && news.glass > 0.1f && !news.wheelOff, "how hard a crash was can be told from its damage, with no message");
        Check(Math.Abs(CarNoise.SpeedOf(0.5f, 1f) - 10f) < 0.01f && CarNoise.SpeedOf(0.25f, 0.5f) == CarNoise.SpeedOf(0.5f, 1f) && CarNoise.SpeedOf(0f, 1f) == 0f, "roll cage or not");
        before = DamageHeard.Of(d);
        d.wheelDetached[1] = true;
        d.tornPanels = CarPanels.LeftDoor;
        news = DamageHeard.Of(d).Since(before);
        Check(news.wheelOff && news.torn && news.severity >= 0.4f, "a wheel or a door coming off is heard");
        before = DamageHeard.Of(d);
        float half = CarNoise.EngineWear(d);
        for (int i = 0; i < 5; i++) Hit(0.9f);
        d.loosePanels = CarPanels.All;
        Check(half > 0.2f && CarNoise.EngineWear(d) > 0.8f && CarNoise.EngineWear(d) > half && CarNoise.Looseness(d) > 0.8f, "a wrecked car sounds wrecked");
        before = DamageHeard.Of(d);
        d.Repair();
        news = DamageHeard.Of(d).Since(before);
        Check(news.repaired && news.severity == 0f && !news.wheelOff, "a repair isn't a crash");
        before = DamageHeard.Of(d);
        d.wheelDetached[2] = true;
        d.restores++;
        Check(!DamageHeard.Of(d).Since(before).wheelOff, "nor is getting old damage back after rejoining");

        var flap = new Flap { angle = 0.5f };
        float hardest = 0f;
        for (int i = 0; i < 300; i++) { flap.Step(1f / 60f, 1.2f, i % 60 < 30 ? 30f : -30f, 0f, 0f, 0f, 0f); hardest = Math.Max(hardest, flap.struck); }
        for (int i = 0; i < 600; i++) flap.Step(1f / 60f, 1.2f, -10f, 0f, 0f, 0f, 0f);
        Check(hardest > 3f && flap.struck < 0.3f, "a swinging door says how hard it bangs, and is quiet once it hangs still");
    }

    // ---------- Knocks ----------

    static void Jolts()
    {
        Console.WriteLine("Sounds: knocks seen from another machine");
        // The most felt while moving like this for 3 seconds, at this many pictures a second.
        (float most, int count) Watch(Func<float, Vector3> at, int fps)
        {
            var watch = new JoltWatch();
            float most = 0f;
            int count = 0;
            for (int i = 0; i < fps * 3; i++)
            {
                float jolt = watch.Step(1f / fps, at(i / (float)fps));
                if (jolt > 0f) count++;
                most = Math.Max(most, jolt);
            }
            return (most, count);
        }
        foreach (int fps in new[] { 30, 60, 144, 400 })
        {
            var crash = Watch(t => new Vector3(0, 0, t < 1.5f ? 12f * t : 18f + 2f * (t - 1.5f)), fps);
            Check(crash.count == 1 && Math.Abs(crash.most - 10f) < 1.5f, $"losing 10 m/s is one knock at {fps} a second ({crash.most:0.0} m/s)");
            Check(Watch(t => new Vector3(0, 0, 30f * t - 0.5f * 8f * t * t), fps).count == 0 && Watch(t => new Vector3(0, -4.9f * t * t, 20f * t), fps).count == 0, "braking and falling aren't");
        }
        Check(Watch(t => new Vector3(0, 0, t < 1f ? 5f * t : 400f + 5f * t), 60).count == 0, "nor is being put somewhere else");
        Check(Watch(t => new Vector3(float.NaN, 0, 0), 60).count == 0, "and nonsense is ignored");
    }

    static void Road()
    {
        Console.WriteLine("Sounds: the road");
        var grounds = (Surface[])Enum.GetValues(typeof(Surface));
        Check(grounds.All(g => SoundRecipes.Loops(CarNoise.Rolling(g, false)) && SoundRecipes.Loops(CarNoise.Sliding(g, true))), "there is a sound for every kind of ground");
        Check(new[] { CarNoise.Rolling(Surface.Trail, false), CarNoise.Rolling(Surface.Grass, false), CarNoise.Rolling(Surface.Scree, false), CarNoise.Rolling(Surface.Trail, true) }.Distinct().Count() == 4,
            "gravel, grass, scree and ice can be told apart");
        Check(CarNoise.RollLoudness(0f, 1f) == 0f && CarNoise.RollLoudness(20f, 1f) > CarNoise.RollLoudness(5f, 1f) && CarNoise.RollLoudness(20f, 0f) == 0f, "tyres are louder at speed, and silent in the air");
        Check(CarNoise.SlideLoudness(1f, 1f) == 0f && CarNoise.SlideLoudness(6f, 1f) > 0.3f, "sliding is heard once it is a slide");
        Check(CarNoise.GrindLoudness(10f, 0, true, false) == 0f && CarNoise.GrindLoudness(10f, 1, true, false) > 0.3f && CarNoise.GrindLoudness(10f, 2, true, false) > CarNoise.GrindLoudness(10f, 1, true, false)
            && CarNoise.GrindLoudness(0f, 1, true, false) == 0f && CarNoise.GrindLoudness(10f, 0, false, true) > 0.3f, "a missing wheel's hub grinds while it moves, and so does a roof");
        Check(CarNoise.KnockLoudness(1f, 0f) == 0f && CarNoise.KnockLoudness(1f, 1f) > 0f && CarNoise.KnockLoudness(5f, 0f) > 0.5f, "hard bumps knock, and a loose wheel at lighter ones");
        Check(CarNoise.CrashLoudness(0.5f) == 0f && CarNoise.CrashLoudness(3f) < CarNoise.CrashLoudness(8f) && CarNoise.CrashLoudness(40f) == 1f && CarNoise.CrashLoudness(float.NaN) == 0f, "the harder the crash the louder");
    }

    // ---------- The horn ----------

    static void Horns()
    {
        Console.WriteLine("Sounds: the horn");
        var state = new HornState(true, false, 66);
        Check(state.Sounding && !state.Jammed && state.Snaps == 2 && new HornState(state.packed).Equals(state) && new HornState(false, true, 63).Jammed, "it all fits in one byte");

        var c = new HornConfig();
        HornJam Jam()
        {
            var j = new HornJam(c);
            j.Crash(12f, 0f);
            return j;
        }
        void Wait(HornJam j, float seconds, bool pressed) { for (float t = 0; t < seconds; t += 0.02f) j.Step(0.02f, pressed); }
        int Thumps(float every, int most)
        {
            var j = Jam();
            for (int i = 1; i <= most; i++)
            {
                Wait(j, 0.08f, true);
                if (!j.Jammed) return i;
                Wait(j, every - 0.08f, false);
            }
            return int.MaxValue;
        }

        var horn = new HornJam(c);
        horn.Step(0.02f, true);
        bool sounds = horn.Sounding;
        horn.Step(0.02f, false);
        Check(sounds && !horn.Sounding, "it sounds while the button is down");
        horn.Crash(5f, 0f);
        horn.Crash(12f, 0.99f);
        horn.Crash(float.NaN, 0f);
        Check(!horn.Jammed && Jam().Jammed, "only a hard crash can jam it, and not every time");
        Check(Thumps(0.25f, 20) == 5, "five quick thumps free it");
        Check(Thumps(1f, 30) is int slow && slow > 5 && slow < 12, $"slow ones do too, in the end ({slow})");
        var held = Jam();
        Wait(held, 5f, true);
        Check(held.Jammed && !held.Sounding, "holding it down doesn't help");
        var freed = Jam();
        while (freed.Jammed) { Wait(freed, 0.1f, false); Wait(freed, 0.1f, true); }
        bool shutUp = !freed.Sounding;
        Wait(freed, 0.1f, true);
        shutUp &= !freed.Sounding;
        Wait(freed, 0.1f, false);
        Wait(freed, 0.1f, true);
        Check(shutUp && freed.Sounding, "the thump that frees it isn't a honk, and the next is");
        var mended = Jam();
        mended.Free();
        var again = Jam();
        again.Crash(12f, 0f);
        bool same = again.Jammed;
        Wait(again, 1.5f, false);
        again.Crash(12f, 0f);
        Check(!mended.Jammed && same && !again.Jammed, "a repair frees it, and so does another hard crash, but not the same one");
        var alone = Jam();
        Wait(alone, c.lasts - 1f, false);
        bool still = alone.Jammed;
        Wait(alone, 2f, false);
        Check(still && !alone.Jammed, "left alone it runs its battery flat");

        double Loud(float from, float to)
        {
            double sum = 0;
            int n = 0;
            for (float t = from; t < to; t += 0.02f, n++) { HornSound.Stuck(t, false, c, out float l, out _); sum += l; }
            return sum / n;
        }
        bool sane = true;
        for (float t = -1f; t < 100f; t += 0.05f)
        {
            HornSound.Stuck(t, t % 1f < 0.5f, c, out float l, out float p);
            sane &= l >= 0f && l <= 1f && p > 0.3f && p < 1.5f;
        }
        Check(sane && Loud(0, 3) > 0.9 && Loud(13, 20) < 0.3 && Loud(35, 45) < 0.12, $"a stuck horn fades: {Loud(0, 3):0.00} at first, {Loud(13, 20):0.00} later, {Loud(35, 45):0.00} by the end");
        HornSound.Stuck(1f, true, c, out float hit, out float high);
        HornSound.Stuck(1f, false, c, out float free, out float low);
        Check(hit < free && high > low, "and yelps when it is thumped");
        Check(HornSound.Held(0.5f) == 1f && HornSound.Held(60f) == 0.5f, "leaning on it gets quieter too");
    }
}
