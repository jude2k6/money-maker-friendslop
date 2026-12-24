// Tests for the ready check (Rules/Run/ReadyCheck.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Economy;
using Downhill.Rules.Run;

static class ReadyTests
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
        Console.WriteLine("The ready check");
        var team = new TeamRun(RunMode.Endless, 42, new[] { 0, 1, 2 });
        var state = team.state;
        var players = new Dictionary<ulong, int> { [10] = 0, [11] = 1, [12] = 2 }; // by connection
        int Of(ulong c) => players.TryGetValue(c, out int id) ? id : PlayerRoster.Nobody;
        var check = new ReadyCheck();
        bool Follow() => check.Follow(team, Of);
        bool Say(int id, bool on = true) => check.Say(id, players.First(p => p.Value == id).Key, on, ReadyCheck.PlaceOf(state));
        bool Is(params int[] ids) => check.Ready.SequenceEqual(ids);

        Check(!check.Say(0, 10, true, ReadyCheck.PlaceOf(state)), "nobody is ready before the host has looked at the run");
        Follow();
        Check(Say(1) && Say(0) && Is(0, 1) && !Say(1) && !Follow(), "at the garage each player says so once");
        Check(ReadyCheck.NotYet(state, id => check.Ready.Contains(id)).SequenceEqual(new[] { 2 }), "and the others are listed");
        Check(Say(1, false) && Is(0) && !Say(1, false), "they can take it back");

        int garage = ReadyCheck.PlaceOf(state);
        Check(team.TryStartMountain(new[] { 100.0, 100, 100 }), "the host can set off while some aren't ready");
        Check(Follow() && Is(), "at the start line everyone starts again");
        Check(!check.Say(1, 11, true, garage) && Is(), "a press from before they set off doesn't count for the next stop");
        Say(0); Say(1); Say(2);
        Check(ReadyCheck.NotYet(state, id => check.Ready.Contains(id)).Count == 0, "all three are ready");

        team.TryLeaveCamp();
        Follow();
        Check(Is() && !Say(0), "nobody can be ready while still on the road");
        team.TryArrive(0);
        Check(Say(0) && ReadyCheck.NotYet(state, id => false).SequenceEqual(new[] { 0 }), "whoever is in camp can, and only they are asked");
        team.TryArrive(1);
        team.TryArrive(2);
        Check(state.phase == RunPhase.AtCamp && !Follow() && Is(0), "and still is once the others get there");

        Say(1);
        team.TryDisconnect(1);
        players.Remove(11);
        Check(Follow() && Is(0) && ReadyCheck.NotYet(state, id => check.Ready.Contains(id)).SequenceEqual(new[] { 2 }), "someone who leaves no longer counts, either way");
        team.TryConnect(1);
        players[21] = 1;
        Check(!Follow() && Is(0), "and isn't ready when they come back");
        Say(1);
        players.Remove(21);
        players[22] = 1;
        Check(Follow() && Is(0), "not even if they are back before the host had missed them");
        team.TryDisconnect(1);
        players.Remove(22);
        team.TryConnect(3);
        players[13] = 3;
        Follow();
        Check(Is(0) && ReadyCheck.NotYet(state, id => check.Ready.Contains(id)).Contains(3), "a late joiner starts as not ready");

        team.TryLeaveCamp();
        foreach (int id in new[] { 0, 2, 3 }) team.TryArrive(id);
        Follow();
        Check(Is() && state.stop == 2, "it starts again at the next camp");
        Say(0);
        var other = new TeamRun(RunMode.Endless, 42, new[] { 0, 2, 3 });
        check.Follow(other, Of);
        Check(Is(), "and in a new run");

        var before = new TeamRun(RunMode.Season, 1, new[] { 0, 1 });
        var restored = new TeamRun(RunMode.Season, 2, new[] { 0, 1 });
        var ids = new Dictionary<ulong, int> { [10] = 0, [11] = 1 };
        var swap = new ReadyCheck();
        swap.Follow(before, c => ids[c]);
        swap.Say(0, 10, true, ReadyCheck.PlaceOf(before.state));
        (ids[10], ids[11]) = (1, 0);
        swap.Follow(restored, c => ids[c]);
        Check(swap.Ready.Length == 0 && swap.Say(1, 10, true, ReadyCheck.PlaceOf(restored.state)) && swap.Ready.SequenceEqual(new[] { 1 }),
            "nor does anyone stay ready when a saved season gives the players other ids");

        team.TryLeaveCamp();
        team.TryArrive(0);
        Check(ReadyCheck.PlaceOf(state) == ReadyCheck.Nowhere && !ReadyCheck.CanSay(state, 0), "there is nowhere to set off for from the base before the quota is checked");

        var alone = new TeamRun(RunMode.Season, 1, new[] { 0 });
        bool asked = ReadyCheck.IsAsked(alone.state);
        alone.TryStartMountain(new[] { 100.0, 100, 100 });
        Check(!asked && !ReadyCheck.IsAsked(alone.state) && alone.TryLeaveCamp(), "someone alone is never asked, and sets off as before");
        return failures;
    }
}
