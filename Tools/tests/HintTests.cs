// Tests for the first-time hints (Assets/Scripts/Menus/HintRules.cs).
using System;
using System.Linq;
using Downhill.Menus;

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
