// Tests for getting about a menu without a mouse (Assets/Scripts/Menus/MenuFocus.cs).
using System;
using Downhill.Menus;

static class MenuTests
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
        Console.WriteLine("Menus without a mouse");
        // Three tabs, two rows with buttons on the right, a row of three pledges, and Close at the far right.
        var page = new[]
        {
            new MenuSpot(0, 0, 100, 30), new MenuSpot(110, 0, 100, 30), new MenuSpot(220, 0, 100, 30),
            new MenuSpot(800, 100, 100, 30), new MenuSpot(850, 140, 50, 30),
            new MenuSpot(0, 180, 100, 30), new MenuSpot(110, 180, 100, 30), new MenuSpot(220, 180, 100, 30),
            new MenuSpot(800, 100000, 100, 30),
        };
        int Go(int from, int dx, int dy) => MenuFocus.Move(page, from, dx, dy);
        Check(Go(0, 1, 0) == 1 && Go(1, 1, 0) == 2 && Go(2, -1, 0) == 1, "left and right go along the row");
        Check(Go(2, 1, 0) == 2 && Go(0, -1, 0) == 0 && Go(0, 0, -1) == 0 && Go(8, 0, 1) == 8, "and stop at the ends");
        Check(Go(0, 0, 1) == 3 && Go(3, 0, 1) == 4 && Go(4, 0, 1) == 7, "down goes to the next row, however far across, and then to the nearest in it");
        Check(Go(5, 0, 1) == 8 && Go(8, 0, -1) == 7 && Go(6, 0, -1) == 4, "nothing is skipped on the way");
        bool all = true;
        for (int start = 0; start < page.Length; start++)
        {
            int at = start;
            for (int i = 0; i < page.Length; i++) at = Go(at, 0, 1);
            all &= at == 8;
        }
        Check(all, "the bottom can be reached from anywhere");
        Check(MenuFocus.Move(new MenuSpot[0], 3, 1, 0) == 3 && MenuFocus.Move(page, 99, 0, 1) == 0, "an empty page or a lost place is no trouble");

        var labels = new[] { "Buy", "Fit", "Sell" };
        Check(MenuFocus.Keep(labels, "Sell", 1) == 2 && MenuFocus.Keep(labels, "Fit", 1) == 1, "the focus follows its button when the list changes");
        Check(MenuFocus.Keep(labels, "Gone", 1) == 1 && MenuFocus.Keep(labels, "Gone", 9) == 2 && MenuFocus.Keep(new string[0], "Gone", 4) == 0, "and stays put when that button goes");

        Check(MenuFocus.Reveal(0, 100, 150, 30) == 80 && MenuFocus.Reveal(200, 100, 150, 30) == 150 && MenuFocus.Reveal(100, 100, 120, 30) == 100, "scrolling goes just far enough");

        var repeat = new MenuRepeat();
        Check(repeat.Step(1, 0f) == 1 && repeat.Step(1, 0.1f) == 0 && repeat.Step(1, 0.41f) == 1 && repeat.Step(1, 0.45f) == 0 && repeat.Step(1, 0.6f) == 1, "holding a direction repeats after a pause");
        Check(repeat.Step(0, 0.61f) == 0 && repeat.Step(1, 0.62f) == 1 && repeat.Step(-1, 0.63f) == -1, "letting go or turning round starts again");

        var gate = new MenuGate();
        Check(gate.IsOpen(false) && gate.IsOpen(true), "a menu listens while its buttons are held, or nothing could be pressed");
        gate.Shut();
        Check(!gate.IsOpen(true) && !gate.IsOpen(true) && !gate.IsOpen(false) && gate.IsOpen(false) && gate.IsOpen(true), "but not to the press that opened it, until that is let go");
        gate.Shut();
        Check(!gate.IsOpen(false) && gate.IsOpen(false), "or to one that is over within a frame");

        // The Controls screen: each row has bindings one above the other, a clear button beside each, and one reset.
        var controls = new[]
        {
            new MenuSpot(230, 0, 240, 30), new MenuSpot(480, 0, 40, 30), new MenuSpot(530, 0, 240, 30), new MenuSpot(780, 0, 40, 30), new MenuSpot(830, 0, 80, 30),
            new MenuSpot(230, 34, 240, 30), new MenuSpot(480, 34, 40, 30),
            new MenuSpot(230, 80, 240, 30), new MenuSpot(480, 80, 40, 30), new MenuSpot(530, 80, 240, 30), new MenuSpot(780, 80, 40, 30), new MenuSpot(830, 80, 80, 30),
        };
        int Walk(int from, int dx, int dy) => MenuFocus.Move(controls, from, dx, dy);
        Check(Walk(0, 1, 0) == 1 && Walk(1, 1, 0) == 2 && Walk(3, 1, 0) == 4 && Walk(5, 1, 0) == 6, "every binding, clear and reset button is along its row");
        Check(Walk(0, 0, 1) == 5 && Walk(5, 0, 1) == 7 && Walk(7, 0, -1) == 5 && Walk(6, 0, 1) == 8, "and up and down go through a second binding");
        var finishes = new[] { "Roof/finish", "Boot/finish" };
        Check(MenuFocus.Keep(finishes, "Boot/finish", 1) == 1, "a button whose label changes keeps the focus, as it goes by its key");
        return failures;
    }
}
