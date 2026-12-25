// Tests for the first-time hints (Assets/Scripts/Menus/HintRules.cs).
using System;
using System.Linq;
using Downhill.Menus;
using Downhill.Settings;

static class HintTests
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
        Words();
        Board();
        Place();
        return failures;
    }

    static int Bit(Hint h) => HintRules.Bit(h);

    static bool Tick(HintBoard board, int matters, float seconds, int done = 0, bool hidden = false)
    {
        bool grew = false;
        for (float t = 0f; t < seconds - 0.001f; t += 0.1f) grew |= board.Tick(matters, done, 0.1f, hidden);
        return grew;
    }

    static void Words()
    {
        Console.WriteLine("Hint words");
        var all = (Hint[])Enum.GetValues(typeof(Hint));
        Check(all.Length == HintRules.ByUrgency.Length && all.All(HintRules.ByUrgency.Contains), "every hint has its place in the order");
        Check(all.All(h => HintRules.Words(h, a => "<" + a + ">", false, 3f, true).Length is > 20 and < 140), "and short words");
        Check(HintRules.Words(Hint.Drive, a => "<" + a + ">", false, 3f, true).Contains("<Throttle>"), "they name the player's own bindings");
        string none = HintRules.Words(Hint.Tow, a => null, true, 3f, true);
        Check(none.Contains("no button set for the tow rope") && none.Contains("Controls"), "and say so when there is none: " + none);
        Check(HintRules.Words(Hint.Tow, a => null, false, 3f, true).Contains("no key set"), "a key, on a keyboard");
        Check(HintRules.Words(Hint.Throw, a => "<" + a + ">", false, 3f, true).Contains("<Throw>") && HintRules.Words(Hint.Ping, a => "<" + a + ">", false, 3f, true).Contains("<Ping>"), "so do those for throwing and pings");
        Check(HintRules.ByUrgency.Last() == Hint.Ping, "pings come last, as they matter on the whole way down");
        string ride = HintRules.Words(Hint.Ride, a => "<" + a + ">", false, 3f, true), stick = HintRules.Words(Hint.Ride, a => null, true, 3f, true);
        Check(ride.Contains("<Steer>") && ride.Contains("<Brake>") && stick.Contains("left stick") && !stick.Contains("no button"), "riding names the keys, or the stick that can't be rebound: " + stick);
        Check(HintRules.Words(Hint.Unstuck, a => "R", false, 3f, true).Contains("Hold R for 3 seconds"), "getting unstuck says how long to hold");
        Check(!HintRules.Words(Hint.Storm, a => null, false, 3f, false).Contains("bar"), "the route strip isn't pointed to when it is off");
        Check(HintRules.Read(HintRules.Write(new[] { Hint.Drive, Hint.Camp })).SetEquals(new[] { Hint.Drive, Hint.Camp }), "what was seen is remembered");
        Check(HintRules.Read(null).Count == 0 && HintRules.Read("Dance,7,,drive").Count == 0, "what isn't known is left out");
    }

    static void Place()
    {
        Console.WriteLine("Hints: where they go");
        const float Strip = 92f, Lines = 700f;
        var texts = HintRules.ByUrgency.Select(h => HintRules.Words(h, a => "S / Down", false, 3f, true)).ToArray();
        foreach (var (w, h) in new[] { (1280, 720), (1280, 800), (1440, 1080), (1920, 1080), (960, 540) })
        foreach (float size in new[] { 1f, 1.5f })
        {
            float scale = SettingsRules.UiScale(w, h, size), wide = w / scale, tall = h / scale;
            float letter = SettingsRules.PromptScale(h, size) / scale * 24f; // MenuStyle.Prompt's, in the same units
            bool ok = true;
            foreach (float damage in new[] { 0f, 74f, 155f, (DamageWords.MostLines + 4) * 24f + 20f, (DamageWords.MostLines + 2) * 27.3f + 20f })
            foreach (bool strip in new[] { true, false })
            foreach (bool wasLeft in new[] { false, true }) // with more on the dashboard, a moment ago
            foreach (string words in texts)
            {
                var dash = new DashLayout(wide, tall, true, damage).all;
                bool isLeft = wasLeft;
                var at = HintRules.Place(wide, tall, Lines, strip ? Strip : 0f, dash, (across, letters) => Tall(words, across, letters), ref isLeft, out _);
                float across = wide, promptLeft = DashLayout.Beside(wide, ref across, 0.35f * wide), stunt = Lines, stuntLeft = DashLayout.Beside(wide, ref stunt, 420f);
                var clear = new (string what, Box box)[]
                {
                    ("dashboard", dash),
                    // From the side, at 60 degrees, the car is under half as wide as the screen is high.
                    ("own car", new Box(wide / 2f - 0.23f * tall, 0.3f * tall, 0.46f * tall, 0.5f * tall)),
                    ("route strip", new Box(0f, 0f, strip ? Strip : 0f, tall)),
                    ("connection box", new Box(10f, tall - 150f, 480f, 140f)),
                    ("run's lines", new Box((wide - Lines) / 2f, 8f, Lines, 0.3f * tall - 8f)),
                    ("ping note", new Box(0.05f * wide, 0.3f * tall - 1.19f * letter, 0.9f * wide, 2.38f * letter)),
                    ("prompts", new Box(promptLeft, 0.4f * tall, across, 0.6f * tall)),
                    ("stunts", new Box(stuntLeft, 0.62f * tall, stunt, 100f)),
                };
                bool inside = at.x >= 0f && at.y >= 0f && at.x + at.wide <= wide && at.y + at.tall <= tall;
                foreach (var (what, box) in clear)
                    if (at.Overlaps(box) || !inside) { ok = false; Check(false, $"{what} at {w}x{h}, {size:P0} text, {damage:0} of damage: \"{words}\" at {at.x:0},{at.y:0} {at.wide:0}x{at.tall:0}"); break; }
            }
            Check(ok, $"{w}x{h} at {size:P0} text: beside the car, the dashboard, the prompts and the rest, however much is damaged");
        }
        bool onLeft = false;
        var usual = HintRules.Place(1920f, 1080f, Lines, Strip, default, (_, _) => 100f, ref onLeft, out int size19);
        Check(usual.x == 1920f - 14f - 420f && usual.y == 14f && !onLeft && size19 == HintRules.Letters, "on a wide screen it is at the top right");
        var narrow = HintRules.Place(1152f, 720f, Lines, Strip, default, (_, _) => 150f, ref onLeft, out _);
        Check(narrow.x == 1152f - 14f - 260f && narrow.y > 0.3f * 720f && !onLeft, "on a narrow one it is under the run's lines");

        // Lines on the dashboard come and go while it is read.
        Box With(float lines) => HintRules.Place(1152f, 720f, Lines, Strip, lines < 0f ? default : new DashLayout(1152f, 720f, false, lines).all, (_, _) => 150f, ref onLeft, out _);
        var before = With(74f);
        bool wasRight = !onLeft;
        var full = With(260f);
        bool wentLeft = onLeft && full.x == Strip;
        bool stays = new[] { 74f, 260f, 0f, 155f, 260f }.All(lines => { var now = With(lines); return onLeft && now.x == full.x && now.y == full.y; });
        Check(wasRight && before.x == narrow.x && wentLeft && stays, "once on the left it stays there, however the dashboard changes");
        Check(With(-1f).x == narrow.x && !onLeft && With(74f).x == narrow.x, "until there is no dashboard any more");
        With(260f);
        onLeft = false; // as Hints does for another hint
        Check(With(74f).x == narrow.x, "or another hint comes");
    }

    /// <summary>About as high as Unity makes it: the game's font is 1.362 times as high as its size, and a letter 0.474 wide on average, with 10 round them.</summary>
    static float Tall(string words, float across, int letters)
    {
        int lines = 1, used = 0, most = (int)((across - 20f) / (0.474f * letters));
        foreach (string word in words.Split(' '))
        {
            if (used > 0 && used + 1 + word.Length > most) { lines++; used = 0; }
            used += (used > 0 ? 1 : 0) + word.Length;
        }
        return lines * 1.362f * letters + 20f;
    }

    static void Board()
    {
        Console.WriteLine("Which hint is up");
        var board = new HintBoard();
        Tick(board, Bit(Hint.Drive) | Bit(Hint.Tow), 0.1f);
        Check(board.Showing == Hint.Tow, "one at a time, the more urgent first");
        Check(!Tick(board, Bit(Hint.Tow), 2f) && !board.Seen.Any(), "glimpsed, it isn't seen yet");
        Check(Tick(board, Bit(Hint.Tow), 2.5f) && board.Seen.Contains(Hint.Tow) && board.Showing == Hint.Tow, "long enough to read, it is, and stays up a little");
        Tick(board, Bit(Hint.Tow) | Bit(Hint.Drive), 5f);
        Check(board.Showing == null, "then it goes, with a pause");
        Tick(board, Bit(Hint.Tow) | Bit(Hint.Drive), 3.5f);
        Check(board.Showing == Hint.Drive, "and the next one comes, not the same again");

        Check(board.Tick(0, Bit(Hint.Drive), 0.1f, false) && board.Showing == null && board.Seen.Contains(Hint.Drive), "doing it counts at once");
        Check(board.Tick(0, Bit(Hint.Camp), 0.1f, true) && board.Seen.Contains(Hint.Camp), "even before it was ever shown, or with a menu up");

        board = new HintBoard();
        Tick(board, Bit(Hint.Load), 1f);
        Tick(board, Bit(Hint.Load), 30f, hidden: true);
        Check(board.Showing == Hint.Load && !board.Seen.Any(), "no time passes while it can't be seen");
        Tick(board, Bit(Hint.Load) | Bit(Hint.Flip), 0.1f);
        Check(board.Showing == Hint.Flip && !board.Seen.Any(), "tipping over pushes a lesser hint aside, unread");
        Tick(board, Bit(Hint.Load), 2f);
        Check(board.Showing != Hint.Flip, "one that no longer matters goes");
        Tick(board, Bit(Hint.Load), 0.2f);
        Check(board.Showing == Hint.Load, "and an unread one comes back");
        Tick(board, Bit(Hint.Load), 4.5f);
        board.Forget();
        Check(board.Showing == null && !board.Seen.Any(), "asked for again, they are all new");
        Tick(board, Bit(Hint.Load), 0.2f);
        Check(board.Showing == Hint.Load, "and show again");
    }
}
