// Tests for names, colours, joining and losing the connection, kicking and muting, the mountain of the day, teammate tags and the quality presets.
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
        Names();
        NamesInTheRoster();
        Colors();
        ComingBack();
        Requests();
        Files();
        Endings();
        Input();
        Removing();
        Muting();
        Daily();
        Tags();
        Quality();
        return failures;
    }

    static void Names()
    {
        Console.WriteLine("Crew: names");
        void Is(string typed, string cleaned, string what) => Check(PlayerNames.Clean(typed) == cleaned, $"{what}: '{PlayerNames.Clean(typed)}'");
        Is("Ann", "Ann", "an ordinary name stays");
        Is("  Big   Ann \t", "Big Ann", "spaces are tidied");
        Is("Zoë Müller 雪", "Zoë Müller 雪", "other alphabets are fine");
        Is("<size=90><color=red>Bob</color></size>", "Bob", "rich text tags go");
        Is("<<b>b>Bob<</b>/b>", "Bob", "tags hidden in tags too");
        Is("<\u200Bb>Bob", "Bob", "and one with something unseen in it");
        Is("a<b", "ab", "no half tags");
        Is("Bob\nhas won\r\0", "Bob has won", "no line breaks or control characters");
        Is("\u202EBob\u200B\uFEFF", "Bob", "nothing that can't be seen or turns text round");
        Is("Bob\uD800", "Bob", "no broken characters");
        Is("12345678901234567890", "1234567890123456", "16 characters at most");
        Is("123456789012345\U00020000", "123456789012345", "and never half of one");
        foreach (string blank in new[] { null, "", "   ", "<b></b>", "\u200B\u2060", "\u3164\u115F", "\u2800", "...", "\n" })
            if (PlayerNames.Clean(blank) != "" || PlayerNames.Pick(blank, 2, new string[0]) != "Player 3") Check(false, "a blank name got through");
        Check(PlayerNames.Pick(" ", 0, new string[0]) == "Player 1", "someone without a name is Player N");

        string Pick(string asked, int id, params string[] others) => PlayerNames.Pick(asked, id, others);
        Check(Pick("Bob", 1, "Bob") == "Bob (2)" && Pick("Bob", 2, "Bob", "Bob (2)") == "Bob (3)", "equal names get a number");
        Check(Pick("BOB", 1, "Bob") == "BOB (2)" && Pick("\uFF22ob", 1, "Bob") == "\uFF22ob (2)", "so do ones that only look equal");
        Check(Pick("1234567890123456", 1, "1234567890123456") == "123456789012 (2)", "within the 16 characters");
        Check(Pick("Player 1", 2, "Ann") != "Player 1" && Pick("player 4", 0) != "player 4", "nobody passes for a player without a name, here or yet to come");
        Check(Pick("Player 3", 2) == "Player 3", "though that is your own to use");

        var random = new Random(5);
        bool good = true;
        for (int i = 0; i < 20000; i++)
        {
            string typed = new string(Enumerable.Range(0, random.Next(30)).Select(_ => random.Next(3) == 0 ? (char)random.Next(0x10000) : "<b>/ aZ9\uD83D\uDE00\n"[random.Next(11)]).ToArray());
            string name = Pick(typed, 1, "Player 1", "aZ9");
            good &= name.Length > 0 && name.Length <= PlayerNames.MaxLength && name.Trim() == name && name.IndexOfAny(new[] { '<', '>', '\n' }) < 0 && !name.Any(char.IsControl) && PlayerNames.Clean(name) == name;
        }
        Check(good, "whatever is sent, what comes out is short, visible and clean");
    }

    static void NamesInTheRoster()
    {
        Console.WriteLine("Crew: names of players who come and go");
        var roster = new PlayerRoster();
        roster.Sit(0, "host", "h", "Ann");
        roster.Sit(1, "bob", "b", "Ann");
        roster.Sit(2, "cat", "c");
        Check(roster.Names.SequenceEqual(new[] { "Ann", "Ann (2)", "Player 3" }), "each has their own");
        roster.Leave(1);
        roster.Sit(3, "dan", "d", "ann (2)");
        Check(roster.Names.ElementAt(1) == "Ann (2)" && roster.Names.ElementAt(3) != "ann (2)", "a player who is gone keeps theirs");
        roster.Sit(4, "bob", "b2", "Ann");
        Check(roster.Names.ElementAt(1) == "Ann (2)", "and has it when they come back");
        roster.Leave(4);
        roster.Sit(5, "bob", "b3", "Bob");
        Check(roster.Names.ElementAt(1) == "Bob", "unless they have picked another");

        try
        {
            RunText.Names = PlayerNames.Unpack(PlayerNames.Pack(roster.Names));
            Check(RunText.Names.SequenceEqual(roster.Names), "clients get the same list");
            Check(RunText.Player(0) == "Ann" && RunText.Player(0, 0) == "Ann (you)" && RunText.Player(2) == "Player 3", "the screens use them");
            Check(RunText.Player(9) == "Player 10", "and cope with someone not in the list");
            Check(RunText.Delivered(new Delivery { playerId = 1, amount = 5 }, 0).StartsWith("Bob delivered"), "in sentences too");
        }
        finally { RunText.Names = PlayerNames.Unpack(""); }
        Check(RunText.Player(0) == "Player 1", "with no list it is Player N");
    }

    static void Colors()
    {
        Console.WriteLine("Crew: car colours");
        var roster = new PlayerRoster();
        for (ulong c = 0; c < 4; c++) roster.Sit(c, "p" + c);
        Check(Enumerable.Range(0, 4).All(c => roster.ColorOf((ulong)c) == c), "four players, four colours");
        roster.Leave(1);
        roster.Sit(9, "p1");
        Check(roster.ColorOf(9) == 1, "someone who comes back has the colour they had, whatever their client id");
        roster.Leave(3);
        roster.Sit(10, "new");
        Check(roster.ColorOf(10) == 3, "a fifth player gets the one that is free");
        roster.Leave(2);
        roster.Sit(11, "p3");
        Check(roster.ColorOf(11) == 2, "and whoever had it before gets another, not a teammate's");

        var few = new PlayerRoster();
        few.Sit(0, "a"); few.Sit(1, "b"); few.Leave(1); few.Sit(2, "c");
        Check(few.ColorOf(2) == 2, "a newcomer leaves the colour of someone who may be back, if there is another");

        few.Leave(2);
        var random = new Random(3);
        var here = new System.Collections.Generic.Dictionary<string, ulong>();
        bool distinct = true;
        ulong next = 100;
        for (int i = 0; i < 5000; i++)
        {
            string who = "r" + random.Next(9);
            if (here.TryGetValue(who, out ulong client)) { few.Leave(client); here.Remove(who); }
            else if (here.Count < 3) { here[who] = ++next; few.Sit(next, who); } // and the host
            distinct &= here.Values.Append(0ul).Select(few.ColorOf).Distinct().Count() == here.Count + 1;
        }
        Check(distinct, "however they come and go, no two players here share one");
    }

    static void ComingBack()
    {
        Console.WriteLine("Crew: coming back");
        var roster = new PlayerRoster();
        roster.Sit(0, "host", "h");
        int bob = roster.Sit(1, "bob", "start1");
        Check(roster.DeadConnection("bob", "start1") == 1, "the same start of the game again means the old connection is dead");
        Check(roster.DeadConnection("bob", "start2") == null && roster.DeadConnection("bob", "") == null && roster.DeadConnection("cat", "start1") == null, "a second copy, an unknown one and another player don't");
        int copy = roster.Sit(2, "bob", "start2");
        Check(copy != bob && roster.DeadConnection("bob", "start2") == 2, "each of two copies has its own");
        roster.Leave(1); roster.Leave(2);
        Check(roster.DeadConnection("bob", "start1") == null, "someone who is known to be gone has none");
        Check(roster.IdFor("bob", "start2") == copy && roster.Sit(3, "bob", "start2") == copy && roster.Sit(4, "bob", "start1") == bob, "and two copies each get their own seat back, in any order");
        roster.Leave(4);
        Check(roster.Sit(5, "bob", "start3") == bob, "a restarted game gets it back too");
    }

    static void Requests()
    {
        Console.WriteLine("Crew: asking to join");
        string token = new string('a', 32) + "/2", launch = new string('b', 32);
        byte[] sent = new JoinRequest { token = token, launch = launch, name = "<b>Zoë</b>" }.Write();
        Check(JoinRequest.Read(sent, out var got) == JoinRequest.Result.Ok && got.token == token && got.launch == launch && got.name == "Zoë", "the host reads what was sent");
        Check(JoinRequest.Read(new JoinRequest { token = token }.Write(), out got) == JoinRequest.Result.Ok && got.name == "", "a name isn't needed");
        Check(JoinRequest.Read(System.Text.Encoding.UTF8.GetBytes(new string('a', 32)), out got) == JoinRequest.Result.OtherVersion && got == null, "a build from before there were names is another version");
        byte[] newer = (byte[])sent.Clone();
        newer[4]++;
        Check(JoinRequest.Read(newer, out _) == JoinRequest.Result.OtherVersion, "and so is a newer one");
        Check(JoinRequest.Read(null, out _) == JoinRequest.Result.Unreadable && JoinRequest.Read(new byte[0], out _) == JoinRequest.Result.Unreadable, "nothing at all is refused");
        Check(Enumerable.Range(1, sent.Length - 1).All(n => JoinRequest.Read(sent.Take(n).ToArray(), out _) != JoinRequest.Result.Ok), "cut short anywhere, it is refused");
        Check(JoinRequest.Read(sent.Append((byte)0).ToArray(), out _) == JoinRequest.Result.Unreadable, "so is anything extra");
        byte[] broken = (byte[])sent.Clone();
        broken[broken.Length - 1] = 0xFF;
        Check(JoinRequest.Read(broken, out _) == JoinRequest.Result.Unreadable, "and text that isn't text");

        var random = new Random(7);
        for (int i = 0; i < 50000; i++)
        {
            byte[] data = (byte[])sent.Clone();
            for (int n = random.Next(1, 6); n > 0; n--) data[random.Next(data.Length)] = (byte)random.Next(256);
            if (JoinRequest.Read(data, out var any) == JoinRequest.Result.Ok) PlayerNames.Pick(any.name, 1, new[] { "Ann" });
        }
        Check(true, "50,000 damaged ones throw nothing");
    }

    static void Files()
    {
        Console.WriteLine("Crew: the name and address of last time");
        var file = JoinFile.Read(new JoinFile { name = "Ann", address = " 192.168.1.20\n", port = 7778 }.Write());
        Check(file.name == "Ann" && file.address == "192.168.1.20" && file.port == 7778, "they are there next time");
        file = JoinFile.Read("hello\n=\nport=99999\nname=<b>Ann</b>\r\nlater=1\naddress=" + new string('x', 400));
        Check(file.name == "Ann" && file.address == "" && file.port == 0, "a damaged or newer file gives what can be read");
        Check(JoinFile.Read(null).name == "" && JoinFile.Read("").port == 0, "an empty one gives nothing");
    }

    static void Endings()
    {
        Console.WriteLine("Crew: why the connection ended");
        // As Netcode 3.2.1 puts it.
        const string header = "[Disconnect Event][Client-1][TransportClientId-1]";
        const string timeout = header + "[ProtocolTimeout] Connection closed due to timed out.", closed = header + "[ClosedByRemote] Connection was closed by remote endpoint.";
        ConnectionEnd Of(bool wasIn, string reason) => ConnectionEnd.Of(wasIn, reason, "10.0.0.2:7777");
        var lost = Of(true, timeout);
        var kicked = Of(true, PlayerRoster.Removed);
        Check(lost.kind == ConnectionEnd.Kind.Lost && lost.title == "Connection lost" && lost.CanRetry && lost.RetryLabel == "Rejoin", "a lost connection says so, and offers to rejoin");
        Check(kicked.kind == ConnectionEnd.Kind.Kicked && !kicked.CanRetry && kicked.title != lost.title && kicked.text == PlayerRoster.Removed, "being kicked reads differently and doesn't");
        Check(Of(false, PlayerRoster.Removed).kind == ConnectionEnd.Kind.Kicked, "nor does trying again after that");
        Check(Of(true, closed).kind == ConnectionEnd.Kind.HostClosed && Of(true, "Disconnected due to host shutting down.").kind == ConnectionEnd.Kind.HostClosed, "the host quitting is told from the network failing");
        Check(Of(true, "").kind == ConnectionEnd.Kind.Lost && Of(true, null).kind == ConnectionEnd.Kind.Lost, "with no reason it is lost");
        Check(Of(false, header + "[MaxConnectionAttempts] x").kind == ConnectionEnd.Kind.NoAnswer && Of(false, "").text.Contains("10.0.0.2:7777"), "no answer names the address");
        Check(Of(false, JoinRequest.OtherVersionReason).kind == ConnectionEnd.Kind.OtherVersion && Of(false, "Client-3 disconnected by server.").kind == ConnectionEnd.Kind.OtherVersion, "another version is explained, also when Netcode notices it first");
        var full = Of(false, "The crew is full (4 players).");
        Check(full.kind == ConnectionEnd.Kind.Refused && full.text.Contains("full") && full.RetryLabel == "Try again", "the host's own reasons are passed on");
        Check(new[] { lost, kicked, full, Of(true, closed), Of(false, "") }.All(e => !e.text.Contains("[")), "and nobody sees Netcode's");
    }

    static void Input()
    {
        Console.WriteLine("Crew: controls that stop arriving");
        var watch = new InputWatch();
        Check(!watch.WentQuiet(100f), "nothing is let go before anything was held");
        watch.Heard(100f);
        Check(!watch.WentQuiet(100.49f) && watch.WentQuiet(100.51f) && !watch.WentQuiet(101f), "half a second of silence lets go, once");
        watch.Heard(102f);
        Check(!watch.WentQuiet(102.1f) && watch.WentQuiet(102.6f), "and again after they come back");

        // A key held for ten minutes at 60 and at 25 frames a second: 200 ms of lag give or take 50, and one packet in ten lost.
        foreach (int fps in new[] { 60, 25 })
        {
            var random = new Random(11);
            var arrivals = new System.Collections.Generic.List<(float at, int number)>();
            float sentAt = -1f;
            int number = 0;
            for (int frame = 0; frame < 600 * fps; frame++)
            {
                float now = frame / (float)fps;
                if (now - sentAt < InputWatch.ResendEvery) continue;
                sentAt = now;
                number++;
                if (random.NextDouble() >= 0.1) arrivals.Add((now + 0.2f + (float)(random.NextDouble() - 0.5) * 0.1f, number));
            }
            arrivals.Sort();
            watch = new InputWatch();
            int cut = 0, next = 0, newest = 0;
            for (float now = 0f; now < 600f; now += 1f / 60f)
            {
                for (; next < arrivals.Count && arrivals[next].at <= now; next++)
                    if (arrivals[next].number > newest) { newest = arrivals[next].number; watch.Heard(now); }
                if (watch.WentQuiet(now)) cut++;
            }
            Check(cut == 0, $"a held key is never cut off at {fps} frames a second with lag and loss");
        }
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
        Check(looks.All(l => l.shadowCascades >= 2 && l.renderScale >= 0.75f && l.renderScale <= 1f && l.snowShare > 0f && l.coverShare > 0f && l.shadowDistance > 0f && l.puffShare > 0f && l.skidPieces > 0),
            "none turns anything off altogether");
        var high = QualityRules.For(QualityPreset.High);
        Check(high.renderScale == 1f && high.treeDistance == 0f && high.coverShare == 1f && high.snowShare == 1f && high.puffShare == 1f && !high.restMainCamera, "High draws as the project did");
        QualityLook low = QualityRules.For(QualityPreset.Low), medium = QualityRules.For(QualityPreset.Medium);
        Check(low.renderScale < medium.renderScale && low.shadowDistance < medium.shadowDistance && low.coverShare < medium.coverShare && low.treeDistance < medium.treeDistance
              && low.puffShare < medium.puffShare && low.skidPieces < medium.skidPieces && looks.All(l => l.skidPieces <= high.skidPieces),
            "Low draws less than Medium");
        Check(QualityRules.IsSteamDeck("1", null) && QualityRules.IsSteamDeck(null, "Jupiter (Valve)") && QualityRules.IsSteamDeck("", "Galileo") && !QualityRules.IsSteamDeck(null, "B550"),
            "a Steam Deck is known by Steam or its name");
        Check(QualityRules.FirstRun(true, 16000) == QualityPreset.SteamDeck && QualityRules.FirstRun(false, 1024) == QualityPreset.Low
              && QualityRules.FirstRun(false, 2048) == QualityPreset.Medium && QualityRules.FirstRun(false, 8192) == QualityPreset.High
              && QualityRules.FirstRun(false, 0) == QualityPreset.Medium, "first run goes by the machine");
        Check(all.Select(QualityRules.Name).Distinct().Count() == all.Length, "each has a name");
    }
}
