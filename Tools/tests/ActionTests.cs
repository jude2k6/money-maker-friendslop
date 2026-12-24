// Tests for the one number that says what a player is doing (Assets/Scripts/OnFoot/ActionState.cs).
using System;
using Downhill.Animation;
using Downhill.OnFoot;

static class ActionTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        Console.WriteLine("What a player is seen to do");
        Check((byte)PlayerMove.GetUp == 1 && (byte)PlayerMove.Throw == 2 && (byte)PlayerMove.Push == 3 && (byte)PlayerMove.Mantle == 4 && (byte)PlayerMove.WindUp == 5 && (byte)PlayerMove.Help == 6 && (byte)PlayerMove.Helped == 7, "the moves keep their numbers, which are sent");
        var host = new ActionState();
        var client = new ActionState();
        Check(!client.Show(host.Packed) && !client.Show(host.Packed), "nothing done is nothing seen");
        host.Start(PlayerMove.Throw);
        Check(client.Show(host.Packed) && client.Current == PlayerMove.Throw && !client.Show(host.Packed), "a throw is seen once, however often it is heard");
        host.Start(PlayerMove.Throw);
        Check(client.Show(host.Packed), "and a second throw is seen as well");
        host.Start(PlayerMove.Push);
        host.Start(PlayerMove.None);
        Check(client.Show(host.Packed) && client.Current == PlayerMove.None, "stopping is passed on");

        host.Start(PlayerMove.Mantle);
        var late = new ActionState();
        Check(!late.Show(host.Packed) && late.Current == PlayerMove.Mantle, "someone who joins isn't shown what was done before");
        host.Start(PlayerMove.Mantle);
        Check(late.Show(host.Packed), "but is shown the next");
        bool all = true;
        for (int i = 0; i < 600; i++) { host.Start(PlayerMove.Throw); all &= late.Show(host.Packed); }
        Check(all, "and all the rest, when the number goes round");
        return failures;
    }
}
