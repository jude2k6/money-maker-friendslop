// Tests for pings: their rules and the host's board (Rules/Run/PingRules.cs), the button (Menus/PingWheel.cs), and where
// their markers go and what they look like (Menus/MarkerMath.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Controls;
using Downhill.Menus;
using Downhill.OnFoot;
using Downhill.Rules.Economy;
using Downhill.Rules.Mountain;
using Downhill.Rules.Run;
using Downhill.Settings;

static class PingTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static readonly PingMeaning[] Meanings = (PingMeaning[])Enum.GetValues(typeof(PingMeaning));

    static void Rules()
    {
        PingMark Of(int player, PingMeaning meaning = PingMeaning.Look, PingOn on = PingOn.Place, int target = 0, float x = 1f) =>
            new PingMark { player = player, meaning = meaning, on = on, target = target, x = x, y = 2f, z = 3f };
        Check(Meanings.All(m => PingRules.IsValid(Of(0, m)) && PingRules.Words(m).Length > 0) && Meanings.Select(m => PingRules.Words(m)).Distinct().Count() == Meanings.Length, "every meaning has words of its own");
        Check(!PingRules.IsValid(Of(0, (PingMeaning)200)) && !PingRules.IsValid(Of(0, on: (PingOn)9)) && !PingRules.IsValid(Of(0, x: float.NaN)) && !PingRules.IsValid(Of(0, x: float.PositiveInfinity))
            && !PingRules.IsValid(Of(0, on: PingOn.Car, target: -1)) && !PingRules.IsValid(Of(0, on: PingOn.Player, target: 0)), "made-up numbers are refused, without an exception");

        var team = new TeamRun(RunMode.Endless, 42, new[] { 0, 1 });
        var state = team.state;
        var players = new Dictionary<ulong, int> { [10] = 0, [11] = 1 };
        int Who(ulong c) => players.TryGetValue(c, out int id) ? id : PlayerRoster.Nobody;
        bool there = true;
        bool Find(PingOn on, int target, out float x, out float y, out float z) { x = y = z = 50f; return there; }
        var board = new PingBoard();
        void Follow(double t, TeamRun run = null) => board.Follow(run ?? team, Who, Find, t);
        List<PingMark> Sent() { board.Write(out var w, out var p); return PingBoard.Read(w, p); }

        Follow(0);
        Check(PingRules.StopAhead(state) == PingRules.Nowhere && board.TryAdd(Of(0), 10, 0) == PingAnswer.NotNow, "there are none at the garage");
        team.TryStartMountain(new[] { 100.0, 100, 100 });
        Follow(1);
        Check(board.TryAdd(Of(0), 10, 1) == PingAnswer.Ok && board.TryAdd(Of(0), 10, 1.4) == PingAnswer.TooSoon && board.TryAdd(Of(1), 11, 1.4) == PingAnswer.Ok
            && board.TryAdd(Of(0), 10, 1.5) == PingAnswer.Ok, "each player waits half a second, and nobody for another");
        board.TryAdd(Of(0, PingMeaning.Avoid), 10, 3);
        board.TryAdd(Of(0, PingMeaning.Tow), 10, 4);
        Check(Sent().Count(p => p.player == 0) == 3 && Sent().Count(p => p.player == 1) == 1 && Sent().Where(p => p.player == 0).Select(p => p.serial).SequenceEqual(new[] { 3, 4, 5 }),
            "a fourth takes the place of their oldest, and of nobody else's");
        Check(board.TryAdd(Of(0, (PingMeaning)77), 10, 9) == PingAnswer.Refused && board.TryAdd(Of(-1), 12, 9) == PingAnswer.Refused, "the board refuses nonsense too");

        team.TryLeaveCamp();
        Follow(10);
        Check(board.Count == 4, "setting off keeps those placed from the start line");
        Follow(61.45);
        Check(board.Count == 3 && Sent().All(p => p.player == 0), "each goes after a minute");
        players.Remove(10);
        int before = board.Version;
        Follow(62);
        Check(board.Count == 0 && board.Version > before, "someone who leaves takes theirs with them");
        players[20] = 0;
        board.TryAdd(Of(0), 20, 63);
        players.Remove(20);
        players[21] = 0;
        Follow(63.2);
        Check(board.Count == 0, "even if they are back before anyone noticed");

        board.TryAdd(Of(1, PingMeaning.Tow, PingOn.Car, 0), 11, 64);
        before = board.Version;
        Follow(65);
        Check(board.Version == before && Sent()[0].on == PingOn.Car && Sent()[0].target == 0, "one on a car stays on it, and isn't sent again for moving");
        there = false;
        Follow(66);
        Check(board.Version > before && Sent()[0].on == PingOn.Place && Sent()[0].x == 50f, "once the car is gone it stays where that was last");

        team.TryArrive(0);
        Follow(67);
        Check(board.Count == 1, "it is there until the whole crew has arrived");
        team.TryArrive(1);
        Follow(68);
        Check(board.Count == 0, "and goes with the stage");
        board.TryAdd(Of(1), 11, 69);
        Follow(69.1, new TeamRun(RunMode.Endless, 1, new[] { 0, 1 }));
        Check(board.Count == 0, "and with the run");

        board.Write(out var none, out var nothing);
        Check(none.Length == 0 && nothing.Length == 0 && PingBoard.Read(null, null).Count == 0 && PingBoard.Read(new[] { 1, 0, 99, 0, 0 }, new float[3]).Count == 0
            && PingBoard.Read(new[] { 1, 0, 0, 0 }, new float[3]).Count == 0 && PingBoard.Read(new[] { 1, 0, 0, 0, 0, 2 }, new float[3]).Count == 1, "an empty or broken list is read without trouble");
        Check(PingRules.Words(PingAnswer.Ok) == null && new[] { PingAnswer.NothingThere, PingAnswer.NotNow, PingAnswer.TooFar, PingAnswer.OffStage }.All(a => PingRules.Words(a) != null), "whoever can do something about it is told why not");

        var layout = MountainGenerator.Build(5, 1);
        MapPoint In(int stop) => new MapPoint(layout.Camps[stop].X, (layout.Camps[stop].StartZ + layout.Camps[stop].EndZ) / 2);
        Check(PingRules.IsOnStage(layout, 2, In(1)) && PingRules.IsOnStage(layout, 2, In(2)) && !PingRules.IsOnStage(layout, 2, In(0)) && !PingRules.IsOnStage(layout, 2, In(3)),
            "the stage is from one camp to the next, both included");
        Check(!PingRules.IsOnStage(layout, 1, new MapPoint(-5, In(1).Z)) && !PingRules.IsOnStage(layout, 1, new MapPoint(double.NaN, double.NaN))
            && !PingRules.IsOnStage(layout, 0, In(0)) && !PingRules.IsOnStage(layout, 99, In(0)) && !PingRules.IsOnStage(layout, -1, In(0)), "and nothing off the mountain or on no stage");
        Check(SettingsRules.Callouts(0) == CalloutMode.On && SettingsRules.Callouts(1) == CalloutMode.NoSound && SettingsRules.Callouts(2) == CalloutMode.Off && SettingsRules.Callouts(-7) == CalloutMode.On && SettingsRules.Callouts(50) == CalloutMode.On,
            "the saved setting can be anything");
    }

    static readonly ButtonState Up = new ButtonState(), Press = new ButtonState { pressed = true, held = true }, Hold = new ButtonState { held = true },
        Release = new ButtonState { released = true }, Taken = new ButtonState { cancelled = true };

    static void Button()
    {
        var wheel = new PingWheel();
        bool aim;
        PingMeaning? T(ButtonState b, float dt = 0.05f, int number = 0, bool blocked = false) => wheel.Tick(b, number, blocked, dt, out aim);
        T(Press);
        bool aimed = aim;
        T(Hold);
        Check(aimed && !aim && !wheel.IsOpen && T(Release) == PingMeaning.Look && !wheel.Busy, "a press marks what was pointed at when it went down");
        Check(T(new ButtonState { pressed = true, released = true }) == PingMeaning.Look && T(Up) == null, "even one shorter than a frame, once");

        void OpenIt() { T(Press); T(Hold, PingWheel.HoldSeconds + 0.01f); }
        bool all = true;
        for (int i = 0; i < PingWheel.Choices.Length; i++)
        {
            double a = i * 2 * Math.PI / PingWheel.Choices.Length;
            OpenIt();
            all &= wheel.IsOpen;
            wheel.Point(0f, 0f, (float)Math.Sin(a), (float)Math.Cos(a));
            all &= T(Hold) == null && T(Release) == PingWheel.Choices[i] && !wheel.IsOpen;
            OpenIt();
            all &= T(Hold, number: i + 1) == PingWheel.Choices[i] && T(Hold) == null && T(Release) == null;
        }
        Check(all, "holding it opens the choice, and the stick and the number keys reach all of it, once");
        OpenIt();
        Check(T(Release) == PingMeaning.Look, "letting go without choosing is the same as a press");
        OpenIt();
        Check(ChoiceWheel.AnyOpen && ChoiceWheel.Dismiss() && T(Hold) == null && T(Release) == null && !wheel.Busy, "after Escape letting go does nothing");
        OpenIt();
        Check(T(Taken) == null && !wheel.IsOpen && T(Release) == null, "nor after a menu has taken the button");
        T(Press);
        Check(T(Hold, blocked: true) == null && T(Release) == null && T(Press, blocked: true) == null && !aim && T(Release) == null, "nor while something else has the controls");
    }

    static void Markers()
    {
        var area = new Box(92f, 110f, 1180f, 440f); // the smallest there is: 1280 x 720 with the biggest text
        const float width = 1280f, height = 720f;
        bool Inside(Box b) => b.x >= area.x && b.y >= area.y && b.x + b.wide <= area.x + area.wide + .01f && b.y + b.tall <= area.y + area.tall + .01f;
        Check(MarkerMath.Where(.5f, .5f, true, true) == OutOfView.No && MarkerMath.Where(.5f, .5f, false, true) == OutOfView.Right && MarkerMath.Where(.5f, .5f, false, false) == OutOfView.Left
            && MarkerMath.Where(1.2f, .5f, true, true) == OutOfView.Right && MarkerMath.Where(.5f, -1f, true, true) == OutOfView.Below && MarkerMath.Where(.5f, 3f, true, false) == OutOfView.Above,
            "what is out of view is to one side, and behind is wherever it is quicker to turn");
        bool ok = true;
        foreach (float x in new[] { -4f, 0f, .3f, 1f, 9f, float.NaN }) foreach (float y in new[] { -5f, 0f, .5f, 1f, 7f }) foreach (bool front in new[] { true, false })
        {
            var side = MarkerMath.Where(x, y, front, x > .5f);
            ok &= MarkerMath.Place(x, y, side, width, height, 200f, 46f, area, new Box[0], out var b) && Inside(b);
        }
        Check(ok, "a marker is always wholly on the screen, clear of the strip, the clock and the dashboard");

        var taken = new List<Box> { new Box(540f, 300f, 240f, 20f) }; // a teammate's tag
        int placed = 0;
        bool clear = true;
        for (int i = 0; i < 30; i++)
        {
            if (!MarkerMath.Place(.5f, .55f, OutOfView.No, width, height, 200f, 46f, area, taken, out var b)) continue;
            clear &= Inside(b) && !taken.Any(t => t.Overlaps(b));
            taken.Add(b);
            placed++;
        }
        Check(clear && placed >= 6 && placed < 30, $"those in one place are stacked clear of the tags and each other, until there is no room ({placed})");

        var labels = Meanings.Select(m => MarkerMath.Label(m, 120f, "Player 2", OutOfView.No)).ToList();
        Check(labels.All(l => l.Contains("120 m") && l.EndsWith("Player 2")) && labels.Distinct().Count() == Meanings.Length
            && ((OutOfView[])Enum.GetValues(typeof(OutOfView))).Select(s => MarkerMath.Label(PingMeaning.Look, 5f, "", s)).Distinct().Count() == 5, "it says what, how far, who and which way");

        const int size = 32;
        bool[] Shape(PingMeaning m) => Enumerable.Range(0, size * size).Select(i => MarkerMath.FromLines(m, (i % size + .5f) / size * 2 - 1, (i / size + .5f) / size * 2 - 1) < .13f).ToArray();
        var shapes = Meanings.Select(Shape).ToList();
        double least = 1;
        for (int i = 0; i < shapes.Count; i++) for (int k = 0; k < i; k++)
        {
            int both = shapes[i].Zip(shapes[k], (a, b) => a && b).Count(v => v), either = shapes[i].Zip(shapes[k], (a, b) => a || b).Count(v => v);
            least = Math.Min(least, 1 - both / (double)either);
        }
        bool within = shapes.All(s => Enumerable.Range(0, size).All(i => !s[i] && !s[(size - 1) * size + i] && !s[i * size] && !s[i * size + size - 1]) && s.Count(v => v) > 60);
        Check(least > .6 && within, $"the shapes can be told apart without colour ({least * 100:0}% differs at least) and aren't cut off");
    }

    public static int Run()
    {
        failures = 0;
        Console.WriteLine("Pings");
        Rules();
        Button();
        Markers();
        return failures;
    }
}
