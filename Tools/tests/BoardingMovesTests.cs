// Tests for how getting in and out of a car looks (Assets/Scripts/Animation/BoardingMoves.cs).
using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using Downhill.Animation;
using Downhill.Cars;
using Downhill.EditorTools.Checks;
using Downhill.Rules.Garage;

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

    /// <summary>The door that opens for someone seen at these places in turn, as CarEntrance asks: until there is a door, or there can't be one.</summary>
    static int Opens(float half, float up, params Vector3[] places)
    {
        foreach (var at in places)
        {
            int side = BoardingMoves.DoorSide(at.X, at.Y, at.Z, half, up, out bool elsewhere);
            if (side != 0 || elsewhere) return side;
        }
        return 0;
    }

    /// <summary>As a client sees someone who is moved: over a few frames.</summary>
    static Vector3[] Slide(params Vector3[] by) =>
        by.Zip(by.Skip(1), (a, b) => Enumerable.Range(0, 11).Select(i => Vector3.Lerp(a, b, i / 10f))).SelectMany(p => p).ToArray();

    static void Doors()
    {
        const float Exit = 1.5f; // CarBoarding.FreeSpot's
        var garage = new GarageConfig();
        var builds = new[] { Wheelbase.Short, Wheelbase.Medium, Wheelbase.Long }.Select(w => new CarBuild { Wheelbase = w })
            .Concat(((LoanerBody[])Enum.GetValues(typeof(LoanerBody))).Select(CarBuild.Of));
        foreach (var build in builds)
        {
            var shape = BodyShape.Of(build);
            var stock = new CarBuildStats();
            StretchMap map = build.Loaner != null ? default : new StretchMap(shape.frontAxle, shape.rearAxle, garage.Stats(build, stock).wheelbase / stock.wheelbase, shape.cabinEnd);
            var model = FbxFile.Read(File.ReadAllBytes(Path.Combine(Folder(), shape.model + ".fbx"))).Find("DriverSeat");
            // Places are from the seat along the car, which moves with the wheelbase. Where they get out doesn't.
            float half = shape.boxes[0].width / 2f, seatX = (float)Math.Abs(model.x), seatZ = map.Map((float)model.z), beside = shape.seat - seatZ;
            float behind = map.Map(shape.boxes[0].Back) - 0.75f - seatZ, ahead = map.Map(shape.boxes[0].Front) + 0.85f - seatZ;
            var seat = new Vector3(seatX, 0f, 0f);
            bool normal = true, not = true;
            foreach (int side in new[] { 1, -1 })
            {
                foreach (float lean in new[] { 0f, 20f, -20f }) // standing on level ground beside a car that leans
                {
                    float a = lean * MathF.PI / 180f;
                    var to = new Vector3(side * Exit * MathF.Cos(a), -side * Exit * MathF.Sin(a), beside);
                    normal &= Opens(half, MathF.Cos(a), to) == side && Opens(half, MathF.Cos(a), Slide(seat, to)) == side;
                }
                foreach (var put in new[] { new Vector3(0f, 0f, behind), new Vector3(0f, 0f, ahead), new Vector3(0f, 2.2f, -seatZ) })
                {
                    var off = new Vector3(side * 1.6f, 0f, 0f); // a few steps to beside the door, or down from the roof
                    not &= Opens(half, 1f, Slide(put, new Vector3(off.X, put.Y, put.Z), off)) == 0 && Opens(half, 1f, Slide(seat, put, new Vector3(off.X, put.Y, put.Z), off)) == 0;
                }
                not &= Opens(half, 0.05f, new Vector3(side * 0.95f, 1.4f, beside)) == 0;
            }
            string name = build.Loaner?.ToString() ?? build.Wheelbase + " car";
            Check(normal, $"{name}: out on either side opens that door, on the host and as a client sees it ({beside:0.00} m from the seat along the car)");
            Check(not, "  but none for someone put behind it, in front or on the roof who then walks to the side, nor with the car on its side");
        }
        Check(Opens(.9f, 1f, new Vector3(.36f, 0f, 0f), new Vector3(-.7f, 0f, 0f)) == 0 && Opens(.9f, 1f, new Vector3(float.NaN, 0f, 0f)) == 0, "still on their way out, it is neither yet");
    }

    static string Folder([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here), "../../Assets/Art/Models/Vehicles");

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

        Doors();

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
