// Tests for how getting in and out of a car looks (Assets/Scripts/Animation/BoardingMoves.cs).
using System;
using System.Numerics;
using Downhill.Animation;

static class BoardingMovesTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static readonly BoardingWay[] Ways = { BoardingWay.Door, BoardingWay.Roof, BoardingWay.Slide };

    static bool Rises(Func<float, float> share)
    {
        if (share(0) != 0 || Math.Abs(share(1) - 1) > 1e-5f) return false;
        for (float t = 0; t < 1; t += .01f) if (share(t + .01f) < share(t) - 1e-5f) return false;
        return true;
    }

    /// <summary>Someone gets into the junk car's seat through a door, posed as PlayerAnimator does it, with the car at the origin. The worst a joint moves in a frame.</summary>
    static (float twitch, float below) GetIn(BoardingWay way, float side, Vector3 seat, float yaw)
    {
        var pose = new PlayerPose();
        var before = new PlayerPose();
        float hip = PlayerBody.HipsAt.Y, twitch = 0, below = 0;
        Vector3 from = new Vector3(side * 1.35f, 0, seat.Z), to = seat - new Vector3(0, hip, 0);
        for (int frame = 1; frame <= 40; frame++)
        {
            float t = Math.Min(1f, frame / 60f / BoardingMoves.Seconds), over = BoardingMoves.Over(way, t), up = BoardingMoves.Up(way, t);
            var root = new Vector3(from.X + (to.X - from.X) * over, from.Y + (to.Y - from.Y) * up, from.Z + (to.Z - from.Z) * over);
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * (1 - BoardingMoves.Turn(t)));
            pose.Clear();
            pose[PlayerJoint.ChestPitch] = 4 + BoardingMoves.DuckChest * BoardingMoves.Duck(way, t);
            void Limb(bool arm, bool left, Vector3 world)
            {
                Vector3 p = Vector3.Transform(world - root, Quaternion.Conjugate(turn));
                var body = arm ? PlayerBody.Chest(pose) : PlayerBody.Hips(pose);
                p = body.In(p) - body.In(PlayerBody.Upper(pose, arm, left).at);
                pose.Reach(arm, left, p.X, p.Y, p.Z);
            }
            foreach (bool left in new[] { true, false })
            {
                float s = left ? -1 : 1;
                bool first = left != side < 0;
                var stand = from + Vector3.Transform(new Vector3(s * PlayerBody.Ankle.X, PlayerBody.Ankle.Y, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
                var pedal = seat + new Vector3(s * .11f, -.2f, .5f);
                Limb(false, left, Vector3.Lerp(stand, pedal, BoardingMoves.Foot(first, t)) + Vector3.UnitY * BoardingMoves.Lift(first, t));
                var palm = root + Vector3.Transform(new Vector3(s * .26f, .58f, .06f), turn);
                if (way == BoardingWay.Door && left == side < 0) palm = Vector3.Lerp(palm, new Vector3(side * .9f, .86f, seat.Z), BoardingMoves.Touch(t));
                Limb(true, left, Vector3.Lerp(palm, seat + new Vector3(s * .15f, .25f, .35f), BoardingMoves.Hands(way, t)));
                below = Math.Min(below, root.Y + Vector3.Transform(PlayerBody.End(pose, false, left), turn).Y);
            }
            pose.Limit(); // as the model's joints do
            if (frame > 1)
                for (int j = 0; j < pose.values.Length; j++)
                {
                    twitch = Math.Max(twitch, Math.Abs(pose.values[j] - before.values[j]));
                    if (float.IsNaN(pose.values[j])) twitch = 1000;
                }
            before.CopyFrom(pose);
        }
        return (twitch, below);
    }

    public static int Run()
    {
        Console.WriteLine("Getting in and out of cars");
        failures = 0;
        bool all = true;
        foreach (var way in Ways) all &= Rises(t => BoardingMoves.Over(way, t)) && Rises(t => BoardingMoves.Up(way, t));
        Check(all, "every way in starts beside the car and ends in the seat, without going back");
        Check(Rises(BoardingMoves.Turn) && Rises(BoardingMoves.Settle) && Rises(t => BoardingMoves.Hands(BoardingWay.Door, t)) && Rises(BoardingMoves.Touch) && Rises(t => BoardingMoves.Foot(true, t)) && Rises(t => BoardingMoves.Foot(false, t)), "so do the turn, the hands and both feet");
        all = true;
        foreach (var way in Ways) all &= BoardingMoves.Duck(way, 0) == 0 && Math.Abs(BoardingMoves.Duck(way, 1)) < 1e-5f;
        Check(all && BoardingMoves.Duck(BoardingWay.Door, .5f) > .9f && BoardingMoves.Duck(BoardingWay.Slide, .5f) == 0, "they duck half way through the door, and are upright at both ends");
        Check(BoardingMoves.Touch(.16f) > .99f && BoardingMoves.Over(BoardingWay.Door, .16f) < .02f, "the hand is on the door before the body moves");
        all = true;
        for (float t = 0; t <= 1; t += .01f) all &= BoardingMoves.Over(BoardingWay.Roof, t) < .05f || BoardingMoves.Up(BoardingWay.Roof, t) > .85f;
        Check(all, "on to the roof they go up before they go across, and off it the other way round");
        Check(BoardingMoves.Door(0) == 0 && BoardingMoves.Door(BoardingMoves.DoorSeconds) < 1e-5f && BoardingMoves.Door(.15f) > .99f && BoardingMoves.Door(BoardingMoves.Seconds * .9f) > .9f, "the door is open for all of it, and shut at the end");
        Check(BoardingMoves.Lift(true, 0) == 0 && Math.Abs(BoardingMoves.Lift(false, 1)) < 1e-5f, "both feet end up down");

        foreach (var (way, side, seat, yaw, what) in new[]
        {
            (BoardingWay.Door, -1f, new Vector3(-.36f, .55f, -.1f), 1.57f, "the driver's side, facing the car"),
            (BoardingWay.Door, -1f, new Vector3(-.36f, .55f, -.1f), 0f, "facing ahead"),
            (BoardingWay.Door, 1f, new Vector3(.36f, .55f, -.1f), -1.57f, "the passenger's side"),
            (BoardingWay.Roof, 1f, new Vector3(0, 1.8f, -.3f), -1.57f, "the roof"),
        })
        {
            var (twitch, below) = GetIn(way, side, seat, yaw);
            Check(twitch < 45, $"{what}: no limb flips over ({twitch:0} degrees in a frame at the most)");
            Check(below > -.02f, $"  and no foot goes into the ground ({below:0.00} m)");
        }
        return failures;
    }
}
