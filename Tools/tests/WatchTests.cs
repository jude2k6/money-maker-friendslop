// Tests for watching teammates from camp (CameraRig/WatchRules.cs).
using System;
using System.Linq;
using Downhill.CameraRig;
using Downhill.Rules.Economy;
using Downhill.Rules.Run;

static class WatchTests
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
        Console.WriteLine("Watching teammates");
        var team = new TeamRun(RunMode.Endless, 42, new[] { 0, 1, 2 });
        var state = team.state;
        bool Sees(params int[] ids) => WatchRules.Watchable(state, 0).SequenceEqual(ids);

        Check(Sees() && WatchRules.Watchable(null, 0).Count == 0, "there is nobody to watch from the garage, or without a run");
        team.TryStartMountain(new[] { 100.0, 100, 100 });
        Check(Sees(), "nor at the start line");
        team.TryLeaveCamp();
        Check(Sees(), "nor by someone still on the road");
        team.TryArrive(0);
        Check(Sees(1, 2) && !WatchRules.CanWatch(state, 0, 0), "from camp they can watch everyone still on the way, but not themselves");
        Check(!WatchRules.CanWatch(state, 1, 0) && !WatchRules.CanWatch(state, 1, 2), "those on the way can't watch anyone");
        Check(!WatchRules.CanWatch(state, 0, 9) && !WatchRules.CanWatch(state, 9, 1), "nor is there any watching of or by players who don't exist");
        team.TryDisconnect(1);
        Check(Sees(2), "it ends when the one they watch leaves");
        team.TryArrive(2);
        Check(state.phase == RunPhase.AtCamp && Sees(), "and when they arrive");
        team.TryLeaveCamp();
        Check(Sees(), "and when the crew sets off again");

        Check(!WatchRules.Moves(0f, 0.1f, false, false), "a stick that isn't quite centred doesn't end it");
        Check(WatchRules.Moves(0f, 1f, false, false) && WatchRules.Moves(-0.5f, 0f, false, false) && WatchRules.Moves(0f, 0f, true, false) && WatchRules.Moves(0f, 0f, false, true),
            "walking, jumping and getting out do");
        return failures;
    }
}
