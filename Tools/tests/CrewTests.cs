// Tests for kicking and muting, the mountain of the day, teammate tags and the quality presets.
using System;
using System.Globalization;
using System.Linq;
using Downhill.Menus;
using Downhill.Radio;
using Downhill.Rules.Economy;
using Downhill.Rules.Mountain;
using Downhill.Rules.Run;
using Downhill.Settings;

static class CrewTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        failures = 0;
        Removing();
        Muting();
        Daily();
        Tags();
        Quality();
        return failures;
    }

    static void Removing()
    {
        Console.WriteLine("Crew: removing a player");
        var roster = new PlayerRoster();
        int host = roster.Sit(0, "host"), ann = roster.Sit(1, "ann");
        roster.Ban(ann);
        roster.Leave(1);
        Check(roster.Banned("ann") && !roster.Banned("host") && !roster.Banned("bob"), "a removed player is turned away, and nobody else");
        int bob = roster.Sit(2, "bob");
        Check(bob != ann && !roster.Banned("bob") && roster.Banned("ann"), "their seat isn't handed to the next to join");
        roster.Ban(PlayerRoster.Nobody);
        Check(!roster.Banned("cat"), "banning nobody bans nobody");
        Check(!new PlayerRoster().Banned("ann"), "and hosting again forgets it");

        // Two copies on one machine share a token, and the second has its own seat.
        int second = roster.Sit(3, "host");
        roster.Ban(second);
        roster.Leave(3);
        Check(roster.Banned("host") && roster.PlayerOf(0) == host, "a second copy on one machine stays out too");
    }

    static void Muting()
    {
        Console.WriteLine("Crew: muting and volume");
        var mix = new VoiceMix();
        Check(mix.Gain(1) == 1f && mix.Gain(PlayerRoster.Nobody) == 1f, "everyone is as they come at first");
        mix.Turn(1, -1);
        Check(mix.Volume(1) == 0.75f && mix.Gain(1) == 0.75f && mix.Gain(2) == 1f, "one player can be turned down alone");
        mix.Turn(1, -20);
        bool floor = mix.Volume(1) == 0f;
        mix.Turn(1, 40);
        Check(floor && mix.Volume(1) == VoiceMix.Loudest, "between nothing and twice as loud");
        mix.SetMuted(1, true);
        Check(mix.Gain(1) == 0f && mix.Volume(1) == VoiceMix.Loudest && mix.Gain(PlayerRoster.Nobody) == 0f,
            "a muted player is silent, and so is someone not yet known, who might be them coming back");
        mix.SetMuted(1, false);
        Check(mix.Gain(1) == VoiceMix.Loudest && mix.Gain(PlayerRoster.Nobody) == 1f, "unmuting gives their volume back");

        // The same packet, played at two volumes.
        byte[] packet = null;
        var transmitter = new RadioTransmitter(RadioCodec.SampleRate, sent => packet = sent);
        transmitter.Feed(Enumerable.Range(0, RadioCodec.FrameSamples).Select(i => 0.3f * (float)Math.Sin(i * 0.35)).ToArray(), RadioCodec.FrameSamples);
        double Heard(float gain)
        {
            var mixer = new ProximityMixer();
            mixer.Place(1, 1f, 1f);
            mixer.Push(1, 0, packet, gain);
            float[] left = new float[4000], right = new float[4000];
            mixer.Read(left, right, left.Length);
            return left.Sum(x => Math.Abs((double)x));
        }
        Check(packet != null && Heard(1f) > 0 && Math.Abs(Heard(0.5f) - Heard(1f) / 2) < Heard(1f) * 0.01, "volume changes what is heard");
    }

    static void Daily()
    {
        Console.WriteLine("Crew: the mountain of the day");
        var late = new DateTime(2026, 12, 23, 23, 59, 59, DateTimeKind.Utc);
        int day = DailyMountain.DateOf(late), next = DailyMountain.DateOf(late.AddSeconds(1));
        Check(day == 20261223 && next == 20261224 && DailyMountain.Name(day) == "2026-12-23", "a day is a UTC date");
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("th-TH"); // counts years differently
        bool same = DailyMountain.DateOf(late) == day && DailyMountain.Name(day) == "2026-12-23";
        CultureInfo.CurrentCulture = culture;
        Check(same, "whatever the machine's calendar");
        ulong seed = DailyMountain.Seed(day);
        Check(seed == DailyMountain.Seed(day) && seed != DailyMountain.Seed(next), "each day has its own seed");
        Check(seed == PinnedSeed, $"and it never changes (got {seed})");

        bool match = true;
        for (int date = 20270101; date <= 20270108; date++)
            match &= DailyMountain.Modifiers(date) == MountainGenerator.Build(DailyMountain.Seed(date), DailyMountain.Number).Modifiers;
        Check(match, "the modifiers named are the ones the mountain gets");
        var flags = (MountainModifiers[])Enum.GetValues(typeof(MountainModifiers));
        Check(flags.All(f => RunText.Modifiers(f).Length > 0) && RunText.Modifiers(MountainModifiers.Fog | MountainModifiers.Night) == "fog, night",
            "every modifier has a name");

        var run = new TeamRun(RunMode.Daily, seed, new[] { 0, 1 });
        run.state.date = day;
        var copy = RunCodec.Read(RunCodec.Write(run));
        Check(copy.state.mode == RunMode.Daily && copy.state.date == day, "clients are told the run's date");
        run.TryStartMountain(new[] { 200.0, 200, 200 });
        while (run.state.phase != RunPhase.QuotaCheck)
        {
            if (run.state.phase == RunPhase.AtCamp) run.TryLeaveCamp();
            run.TryArrive(0);
            run.TryArrive(1);
        }
        run.state.ledger.chippedIn = run.state.ledger.quota;
        Check(run.TrySettle() && run.state.phase == RunPhase.Won && run.state.mountain == 0, "one mountain wins it");
        var config = new EconomyConfig();
        Check(config.CampSeconds(RunMode.Daily, 3) == config.CampSeconds(RunMode.Season, 3) && config.CampSeconds(RunMode.Endless, 3) < config.CampSeconds(RunMode.Daily, 3),
            "camps wait as long as in a Season");

        var best = DailyBest.Read(null);
        Check(best.Best == 0 && best.On(day) == 0, "no record to start with");
        Check(best.Offer(day, 300) && !best.Offer(day, 200) && best.On(day) == 300 && best.Best == 300, "only a better score is kept");
        Check(best.Offer(next, 100) && best.On(next) == 100 && best.Best == 300 && best.BestDay == day, "a new day starts again, and the best ever stays");
        var back = DailyBest.Read(best.Write());
        Check(back.On(next) == 100 && back.Best == 300 && back.BestDay == day, "it is saved and read back");
        Check(back.Offer(day, 500) && back.On(next) == 100 && back.Best == 500, "an older day can't push out a newer one");
        Check(DailyBest.Read("nonsense").Best == 0 && DailyBest.Read("1,2,3").Best == 0, "a bad record is no record");
    }

    const ulong PinnedSeed = 126315256541969982UL; // for 2026-12-23: changing it changes that day for everyone

    static void Tags()
    {
        Console.WriteLine("Crew: teammate tags");
        var c = new TagConfig();
        Check(TagRules.State(false, false, 1f, 0f, c) == TagState.Driving && TagRules.State(false, true, 1f, 0f, c) == TagState.OnFoot, "driving and on foot");
        Check(TagRules.State(true, true, 1f, 0f, c) == TagState.NoCar && TagRules.State(true, false, 1f, 0f, c) == TagState.Driving, "no car, unless they have borrowed one");
        Check(TagRules.State(false, false, -1f, 999f, c) == TagState.Flipped && TagRules.State(false, false, 0.9f, 999f, c) == TagState.FarBehind
              && TagRules.State(false, true, 0f, 999f, c) == TagState.FarBehind, "flipped, or far behind");
        var states = (TagState[])Enum.GetValues(typeof(TagState));
        Check(states.Where(TagRules.Trouble).SequenceEqual(new[] { TagState.FarBehind, TagState.Flipped, TagState.NoCar }), "and those are trouble");
        Check(states.Where(s => s != TagState.Driving).Select(TagRules.Note).Distinct().Count() == states.Length - 1 && TagRules.Note(TagState.Driving) == null,
            "each is told apart in words");
        Check(TagRules.Alpha(3f, TagState.Flipped, c) == 0f && TagRules.Alpha(13f, TagState.Flipped, c) == 0.5f && TagRules.Alpha(500f, TagState.Flipped, c) == 1f
              && TagRules.Alpha(500f, TagState.Driving, c) == c.calmAlpha && TagRules.Alpha(float.NaN, TagState.Driving, c) == 0f, "tags fade out close to");
        Check(TagRules.Distance(12.4f) == "12 m" && TagRules.Distance(63f) == "65 m" && TagRules.Distance(1234f) == "1.2 km", "distances are short");
        Check(TagRules.Label("Player 2", 30f, TagState.Driving) == "Player 2  30 m" && TagRules.Label("Player 2", 30f, TagState.Flipped).EndsWith("\nFLIPPED"), "a label");
    }

    static void Quality()
    {
        Console.WriteLine("Crew: quality presets");
        var all = (QualityPreset[])Enum.GetValues(typeof(QualityPreset));
        var looks = all.Select(QualityRules.For).ToList();
        Check(looks.All(l => l.treeDistance == 0f || l.treeDistance >= QualityRules.LeastTreeDistance), "no preset culls trees near enough to matter");
        Check(looks.All(l => l.shadowCascades >= 2 && l.renderScale >= 0.75f && l.renderScale <= 1f && l.snowShare > 0f && l.coverShare > 0f && l.shadowDistance > 0f),
            "none turns anything off altogether");
        var high = QualityRules.For(QualityPreset.High);
        Check(high.renderScale == 1f && high.treeDistance == 0f && high.coverShare == 1f && high.snowShare == 1f && !high.restMainCamera, "High draws as the project did");
        QualityLook low = QualityRules.For(QualityPreset.Low), medium = QualityRules.For(QualityPreset.Medium);
        Check(low.renderScale < medium.renderScale && low.shadowDistance < medium.shadowDistance && low.coverShare < medium.coverShare && low.treeDistance < medium.treeDistance,
            "Low draws less than Medium");
        Check(QualityRules.IsSteamDeck("1", null) && QualityRules.IsSteamDeck(null, "Jupiter (Valve)") && QualityRules.IsSteamDeck("", "Galileo") && !QualityRules.IsSteamDeck(null, "B550"),
            "a Steam Deck is known by Steam or its name");
        Check(QualityRules.FirstRun(true, 16000) == QualityPreset.SteamDeck && QualityRules.FirstRun(false, 1024) == QualityPreset.Low
              && QualityRules.FirstRun(false, 2048) == QualityPreset.Medium && QualityRules.FirstRun(false, 8192) == QualityPreset.High
              && QualityRules.FirstRun(false, 0) == QualityPreset.Medium, "first run goes by the machine");
        Check(all.Select(QualityRules.Name).Distinct().Count() == all.Length, "each has a name");
    }
}
