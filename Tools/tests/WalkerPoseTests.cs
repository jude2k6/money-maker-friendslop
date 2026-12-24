// Tests for how someone on foot looks: what WalkerMotion makes of their movement, and the poses WalkerPoser puts together
// from it (Assets/Scripts/Animation), with the hands on what they carry (Cargo/HandOver.cs).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using Downhill.Animation;
using Downhill.CameraRig;
using Downhill.Cargo;
using Downhill.EditorTools.Checks;
using Downhill.OnFoot;
using Downhill.Rules.Economy;

static class WalkerPoseTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    public static int Run()
    {
        Body();
        Air();
        Lag();
        Ground();
        Hands();
        Limits();
        Eyes();
        return failures;
    }

    // ---------- Someone to move about ----------

    /// <summary>Plays someone's movement to the same code every machine runs, and looks at them after each frame.</summary>
    sealed class Actor
    {
        public readonly WalkerMotion motion = new WalkerMotion();
        public readonly WalkerPoser poser = new WalkerPoser();
        public WalkerState state;
        public float dt = 1 / 60f, height, ground, clock;
        public bool ice, steep, shaky;
        public Action<Actor> each;
        public int jumps, landings, steps, skids;
        bool wasUp, wasStepping;
        float wasSkid, lastDip;

        public Actor() => Frame(0f, 0f, 0f, 0f);

        /// <summary>Metres and degrees moved in one frame.</summary>
        public void Frame(float right, float up, float forward, float turned)
        {
            height += up;
            clock += dt;
            motion.Tick(new MotionSample
            {
                dt = dt, right = right, up = up, forward = forward, turned = turned, gap = Math.Max(0f, height - ground), ice = ice, steep = steep, shaky = shaky,
                carrying = state.carrying, kg = state.kg, balance = CarryMath.Handling(state.kg).balance,
            });
            poser.Tick(dt, clock, motion, state);
            if (motion.Airborne && !wasUp) jumps++;
            if (motion.Dip > 0f && lastDip == 0f) landings++;
            if (motion.Step >= 0f && !wasStepping) steps++;
            if (motion.Skid > 0f && wasSkid == 0f) skids++;
            (wasUp, wasStepping, wasSkid, lastDip) = (motion.Airborne, motion.Step >= 0f, motion.Skid, motion.Dip);
            each?.Invoke(this);
        }

        public void Go(float seconds, float right = 0f, float forward = 0f, float turn = 0f)
        {
            for (float t = 0f; t < seconds; t += dt) Frame(right * dt, 0f, forward * dt, turn * dt);
        }

        /// <summary>Off the ground at this speed until back on it, or falling from where they are with 0.</summary>
        public void Jump(float speed, float forward = 0f)
        {
            float from = height, t = 0f;
            do
            {
                t += dt;
                float to = Math.Max(ground, from + speed * t - 4.905f * t * t);
                Frame(0f, to - height, forward * dt, 0f);
            }
            while (height > ground);
        }

        public void Carry(CargoType type, bool sideways = false)
        {
            var size = Size(type);
            if (sideways) size = new Vector3(size.Z, size.Y, size.X);
            state.carrying = true;
            state.kg = type.weightKg;
            state.grip = 1f;
            HoldAt(size, new Vector3(0f, CarryMath.HoldHeight(size.Y), 0.25f + size.Z * 0.5f));
        }

        public void HoldAt(Vector3 size, Vector3 foot)
        {
            var palm = PlayerPose.Grip(size.X, size.Y, size.Z, CarryMath.HoldHeight(size.Y));
            state.rightHand = foot + palm;
            state.leftHand = foot + new Vector3(-palm.X, palm.Y, palm.Z);
        }

        public float Miss => Math.Max(Vector3.Distance(PlayerBody.End(poser.Shown, true, true), state.leftHand), Vector3.Distance(PlayerBody.End(poser.Shown, true, false), state.rightHand));
        public float LowestFoot => Math.Min(PlayerBody.End(poser.Shown, false, true).Y, PlayerBody.End(poser.Shown, false, false).Y) - PlayerBody.Ankle.Y;
    }

    static string Models([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here), "../../Assets/Art/Models");
    static FbxFile Model(string name) => FbxFile.Read(File.ReadAllBytes(Path.Combine(Models(), name + ".fbx")));

    static readonly Dictionary<string, string> CargoModels = new Dictionary<string, string>
    {
        { "crate", "Crate" }, { "china", "China" }, { "fridge", "Fridge" }, { "wedding_cake", "WeddingCake" }, { "piano", "Piano" }, { "pig", "PigCrate" },
    };
    static IEnumerable<CargoType> Carried => CargoCatalogue.All.Where(t => !t.twoCar);

    static Vector3 Size(CargoType type)
    {
        Model("Cargo/" + CargoModels[type.id]).Bounds(out var low, out var high);
        return new Vector3((float)(high[0] - low[0]), (float)(high[1] - low[1]), (float)(high[2] - low[2]));
    }

    // ---------- The model ----------

    static void Body()
    {
        Console.WriteLine("The player's body");
        var file = Model("Characters/Player");
        var rest = new PlayerPose();
        double worst = 0;
        void At(string part, Vector3 where)
        {
            var p = file.Find(part);
            worst = Math.Max(worst, Vector3.Distance(where, new Vector3((float)p.x, (float)p.y, (float)p.z)));
        }
        At("Hips", PlayerBody.Hips(rest).at); At("Chest", PlayerBody.Chest(rest).at);
        At("Head", PlayerBody.HeadAt);
        foreach (bool left in new[] { true, false })
        {
            string s = left ? "_L" : "_R";
            At("Arm" + s, PlayerBody.Upper(rest, true, left).at); At("Forearm" + s, PlayerBody.Lower(rest, true, left).at);
            At("Leg" + s, PlayerBody.Upper(rest, false, left).at); At("Shin" + s, PlayerBody.Lower(rest, false, left).at);
            At("Foot" + s, PlayerBody.End(rest, false, left));
        }
        Check(worst < .002, $"the sums have every part where the model has it (within {worst * 1000:0.0} mm)");

        // In PlayerJoint order, as PlayerAnimator has them.
        var slots = new[] { "Hips", "Hips", "Hips", "Chest", "Chest", "Chest", "Head", "Head", "Head", "Jaw", "Arm_L", "Arm_L", "Forearm_L", "Hand_L", "Arm_R", "Arm_R", "Forearm_R", "Hand_R", "Leg_L", "Leg_L", "Shin_L", "Foot_L", "Leg_R", "Leg_R", "Shin_R", "Foot_R" };
        bool same = slots.Length == (int)PlayerJoint.HipsTurn && PlayerBody.Limits.Length == (int)PlayerJoint.Count;
        for (int i = 0; i < slots.Length; i++)
        {
            int axis = 0;
            while (i - axis - 1 >= 0 && slots[i - axis - 1] == slots[i]) axis++;
            var w = file.Find(slots[i]).joint.Split(';')[axis].Trim().Split(' ');
            float low = float.Parse(w[4], CultureInfo.InvariantCulture), high = float.Parse(w[5], CultureInfo.InvariantCulture);
            if (slots[i].EndsWith("_L") && axis == 1) (low, high) = (-high, -low); // "out" is mirrored
            var limit = PlayerBody.Limits[i];
            if (Math.Abs(limit.low - low) < .01f && Math.Abs(limit.high - high) < .01f) continue;
            same = false;
            Console.WriteLine($"        {slots[i]} axis {axis}: {low} to {high}, not {limit.low} to {limit.high}");
        }
        Check(same, "and knows how far each joint goes");
    }

    // ---------- In the air ----------

    const float JumpSpeed = 4.2f;

    static void Air()
    {
        Console.WriteLine("Jumping and landing");
        bool once = true, soft = true;
        string dips = "";
        foreach (float rate in new[] { 30f, 60f, 144f })
            foreach (var type in Carried.Prepend(null))
            {
                var a = new Actor { dt = 1f / rate };
                if (type != null) a.Carry(type);
                a.Go(.5f);
                a.Jump(JumpSpeed * CarryMath.Handling(a.state.kg).jump);
                a.Go(.01f);
                once &= a.jumps == 1 && !a.motion.Airborne;
                soft &= a.motion.DipDepth > .02f && a.motion.DipDepth < .11f;
                if (rate == 60f) dips += $" {(type == null ? "nothing" : type.id)} {a.motion.DipDepth * 100:0} cm;";
            }
        Check(once, "every jump on flat ground is seen as one jump, with any load and at any frame rate");
        Check(soft, "and ends in a small dip:" + dips);

        WalkerMotion.Landing(3.5f, out float little, out float quick);
        WalkerMotion.Landing(7f, out float most, out float slow);
        WalkerMotion.Landing(1f, out float none, out _);
        WalkerMotion.Landing(50f, out float capped, out _);
        Check(Math.Abs(little - .05f) < .001f && Math.Abs(most - .25f) < .001f && quick == .15f && Math.Abs(slow - .35f) < .001f && none == 0f && capped == most, "a harder landing goes deeper and takes longer, up to a point");

        var b = new Actor();
        b.Go(.5f);
        var knees = new List<float>(); var arms = new List<float>(); bool flailed = false; float push = 0f;
        b.each = x =>
        {
            if (!x.motion.Airborne) return;
            if (x.motion.AirShown < .05f) push = Math.Max(push, x.poser.Shown[PlayerJoint.ArmLPitch]);
            if (x.motion.Climb > 1.5f) knees.Add(x.poser.Shown[PlayerJoint.ShinL]);
            if (x.motion.Climb < -2f) arms.Add(x.poser.Shown[PlayerJoint.ArmLOut]);
            flailed |= x.motion.Flailing;
        };
        b.Jump(JumpSpeed);
        Check(push > 5f && knees.Max() > 55f && arms.Max() > 45f && !flailed, $"it pushes off, tucks the knees ({knees.Max():0} degrees), and comes down with the arms out ({arms.Max():0}), without flailing");
        b.ground = -12f;
        b.Jump(0f);
        Check(flailed && b.motion.DipDepth == most, "a long way down is worth flailing about, and lands as hard as it gets");

        var c = new Actor { ground = -1.2f }; // walked off a ledge
        c.each = x => flailed = x.motion.Airborne && x.motion.Jumped;
        flailed = false;
        c.Jump(0f, 3f);
        Check(c.jumps == 1 && !flailed && c.motion.DipDepth > .05f, "going over an edge is falling, not jumping");

        var late = new Actor();
        late.motion.Reset(); late.poser.Reset();
        (late.jumps, late.landings, late.height) = (0, 0, .9f);
        late.Frame(0f, 0f, 0f, 0f);
        Check(late.motion.Airborne && !late.motion.Jumped && late.motion.Dip == 0f, "someone first seen in mid-air is falling, and nothing from before is shown");
        late.Frame(0f, -40f, 0f, 0f);
        late.ground = late.height;
        late.Go(.3f);
        Check(late.landings == 0 && !late.motion.Airborne, "being put somewhere else is no landing");
    }

    // ---------- Over the network ----------

    static void Lag()
    {
        Console.WriteLine("Seen over the network");
        var random = new Random(7);
        // Standing still, and put right by up to 6 cm every so often, at once or over a few frames, with a little noise.
        var a = new Actor();
        float mostWalk = 0f, facing = 0f;
        a.each = x => mostWalk = Math.Max(mostWalk, x.motion.Walking ? 1f : 0f);
        for (int i = 0; i < 400; i++)
        {
            float x = (float)random.NextDouble() * .05f, up = (float)random.NextDouble() * .06f - a.height, yaw = (float)random.NextDouble() * 6f - 3f - facing;
            facing += yaw;
            int over = i % 2 == 0 ? 1 : 4;
            if (i % 4 > 1) x = -x;
            for (int f = 0; f < over; f++) a.Frame(x / over, up / over, 0f, yaw / over);
            for (int f = 0; f < 6; f++) a.Frame(0f, ((float)random.NextDouble() - .5f) * .004f, 0f, 0f);
        }
        Check(a.jumps == 0 && a.landings == 0 && a.skids == 0, $"small corrections aren't jumps, landings or skids ({a.jumps}, {a.landings}, {a.skids})");
        Check(a.steps == 0 && mostWalk == 0f, $"nor steps ({a.steps})");

        // Running over bumps, with what is under them a few centimetres out.
        var run = new Actor();
        for (int i = 0; i < 1200; i++)
        {
            float bump = .035f + .03f * (float)Math.Sin(i * .9f);
            run.Frame(0f, bump - run.height, 7f * run.dt * (1f + .3f * ((float)random.NextDouble() - .5f)), 0f);
        }
        Check(run.jumps == 0 && run.skids == 0, "running over rough ground is only running");

        var put = new Actor();
        for (int i = 0; i < 100; i++) { put.Frame(0f, .2f, 0f, 0f); put.Go(.05f); put.Frame(0f, -.2f, 0f, 0f); put.Go(.3f); }
        put.Frame(0f, 1.5f, 0f, 0f); put.Go(.15f); put.Frame(0f, -1.5f, 0f, 0f); put.Go(.1f);
        Check(put.motion.Jumps == 0 && put.landings == 0, "being put 20 cm higher for a moment isn't a jump, and being put 1.5 m lower isn't a hard landing");

        // A jump that arrives in uneven steps, or stops half-way for a fifth of a second and then catches up.
        bool same = true;
        string seen = "";
        foreach (int stall in new[] { 0, 6, 12, 18 })
            foreach (float share in new[] { .3f, .5f, .8f })
            {
                var j = new Actor();
                j.Go(.3f);
                float length = 2f * JumpSpeed / 9.81f, at = 0f; int held = 0;
                while (at < length)
                {
                    at += j.dt * (float)(.5 + random.NextDouble());
                    if (at > length * share && held < stall) { held++; at -= j.dt; j.Frame(0f, 0f, 0f, 0f); continue; }
                    float t = Math.Min(at, length);
                    j.Frame(0f, Math.Max(0f, JumpSpeed * t - 4.905f * t * t) - j.height, 0f, 0f);
                }
                j.Go(.5f);
                same &= j.jumps == 1 && j.landings == 1 && Math.Abs(j.motion.DipDepth - .09f) < .02f;
                seen += $" {j.motion.DipDepth * 100:0}";
            }
        Check(same, $"a jump that comes in fits and starts is still one jump and one landing, as hard as it was (cm:{seen})");

        // A car's roof bobbing under someone, a little out of step with them.
        var roof = new Actor { shaky = true };
        for (int i = 0; i < 900; i++) roof.Frame(0f, .08f + .07f * (float)Math.Sin(i * .5f) - roof.height, 0f, 0f);
        Check(roof.jumps == 0, "standing on a car that bounces along isn't jumping");
        roof.Go(.1f);
        roof.height = 0f;
        roof.Jump(JumpSpeed);
        Check(roof.jumps == 1, "but jumping on it is");
    }

    // ---------- On the ground ----------

    static void Ground()
    {
        Console.WriteLine("Moving about on foot");
        // Which way the planted foot moves under them, against which way they go.
        foreach (var (right, forward, what) in new[] { (0f, 3f, "ahead"), (3f, 0f, "to the right"), (-3f, 0f, "to the left"), (2f, 2f, "at an angle"), (0f, -2f, "backwards"), (-1.5f, -1.5f, "back and to the left"), (0f, 7f, "at a sprint") })
        {
            var a = new Actor();
            a.Go(1.5f, right, forward);
            Vector3 lastLeft = default, lastRight = default, sum = default; int count = 0; bool ready = false;
            a.each = x =>
            {
                Vector3 l = PlayerBody.End(x.poser.Shown, false, true), r = PlayerBody.End(x.poser.Shown, false, false);
                bool leftDown = x.motion.Phase < PlayerPose.Duty(x.motion.Pace) - .06f && x.motion.Phase > .06f;
                float other = x.motion.Phase >= .5f ? x.motion.Phase - .5f : x.motion.Phase + .5f;
                bool rightDown = other < PlayerPose.Duty(x.motion.Pace) - .06f && other > .06f;
                if (ready && leftDown) { sum -= (l - lastLeft) / x.dt; count++; }
                if (ready && rightDown) { sum -= (r - lastRight) / x.dt; count++; }
                (lastLeft, lastRight, ready) = (l, r, true);
            };
            a.Go(2f, right, forward);
            Vector3 foot = sum / count, go = new Vector3(right, 0f, forward);
            float along = Vector3.Dot(foot, go) / go.LengthSquared(), off = (foot - go * along) is var o ? new Vector2(o.X, o.Z).Length() / go.Length() : 0f;
            Check(along > .75f && along < 1.15f && off < .2f, $"{what}, a planted foot goes back at {along:P0} of their speed and {off:P0} sideways");
        }

        var turn = new Actor();
        turn.Go(1f);
        turn.Go(.2f, turn: 100f);
        int early = turn.steps;
        turn.Go(1f);
        Check(early == 0 && turn.steps == 1 && Math.Abs(turn.motion.Twist) < 2f, "turning a little, the feet follow once they are done");
        turn.steps = 0;
        float most = 0f;
        turn.each = x => most = Math.Max(most, Math.Abs(x.motion.Twist));
        turn.Go(2f, turn: 180f);
        Check(turn.steps >= 4 && most <= 45f, $"turning right round they step round ({turn.steps} steps, never more than {most:0} degrees behind)");
        turn.Go(1f);
        Check(turn.motion.Step < 0f && Math.Abs(turn.motion.Twist) < 2f, "and end up straight");

        var stop = new Actor();
        float lean = 0f, back = 0f;
        stop.each = x => { lean = Math.Max(lean, Lean(x)); back = Math.Min(back, x.poser.Shown[PlayerJoint.HipsPitch]); };
        stop.Go(2f, forward: 7f);
        Check(lean > 24f && lean < 36f && Math.Abs(stop.poser.Shown[PlayerJoint.HipsPitch] - 12f) < 1f, $"a sprint leans forwards ({Lean(stop):0} degrees, {lean:0} when setting off)");
        stop.Go(1f);
        Check(stop.skids == 1 && back < -4f, $"and stopping leans back and skids ({back:0} degrees)");
        stop.skids = 0;
        stop.Go(2f, forward: 2f); stop.Go(1f);
        Check(stop.skids == 0, "stopping from a walk doesn't");

        var ice = new Actor { ice = true };
        ice.Go(1.5f, forward: 4.8f);
        float wobble = ice.motion.Slip;
        for (float v = 4.8f; v > 0f; v -= 4.5f * ice.dt) { ice.Frame(0f, 0f, v * ice.dt, 0f); if (v < 3f && v > 2.9f) back = ice.motion.Glide; }
        ice.Go(1f);
        Check(wobble > .9f && back > .5f && ice.skids == 0 && ice.motion.Slip < .05f, $"on ice they wobble, and slide instead of walking as they slow down ({back:0.0})");

        var stand = new Actor();
        float worst = 0f;
        stand.Go(.5f);
        stand.each = x => worst = Math.Max(worst, Math.Abs(x.LowestFoot));
        stand.Go(.2f); stand.Frame(0f, 3f, 0f, 0f); // over the limit for being put somewhere else, so it starts afresh
        stand.height = 0f; stand.Go(.2f); worst = 0f;
        stand.Go(3f);
        Check(worst < .012f, $"standing, the feet are on the ground ({worst * 1000:0} mm)");
        stand.each = null; stand.Jump(6.8f);
        stand.each = x => worst = Math.Max(worst, -x.LowestFoot);
        float deepest = 0f;
        stand.each += x => deepest = Math.Min(deepest, x.poser.Shown[PlayerJoint.HipsHeight]);
        stand.Go(.5f);
        Check(deepest < -.2f && worst < .05f, $"landing hard, the hips go down {-deepest * 100:0} cm and the feet stay out of the ground ({worst * 1000:0} mm)");
    }

    static float Lean(Actor a) => a.poser.Shown[PlayerJoint.HipsPitch] + a.poser.Shown[PlayerJoint.ChestPitch];

    // ---------- Carrying ----------

    static void Hands()
    {
        Console.WriteLine("Hands on what they carry");
        foreach (var (type, sideways) in Carried.SelectMany(t => new[] { (t, false), (t, true) }))
        {
            var a = new Actor();
            a.Carry(type, sideways);
            a.Go(.3f);
            float worst = 0f; string when = "", now = "standing";
            a.each = x => { if (x.Miss > worst) (worst, when) = (x.Miss, now); };
            float speed = 4.8f * CarryMath.Handling(type.weightKg).speed;
            a.Go(1f);
            float back = Lean(a);
            now = "walking"; a.Go(1.5f, forward: speed);
            now = "going sideways"; a.Go(1f, right: speed);
            now = "going back"; a.Go(1f, forward: -speed);
            now = "turning"; a.Go(1.5f, turn: 200f);
            now = "jumping"; a.Jump(JumpSpeed * CarryMath.Handling(type.weightKg).jump); a.Go(.5f);
            now = "falling a long way"; a.ground = a.height - 6f; a.Jump(0f); a.Go(.6f);
            now = "stumbling"; a.state.stumbling = true; a.Go(.5f); a.state.stumbling = false;
            now = "on ice"; a.ice = true; a.Go(1f, forward: speed); a.ice = false;
            now = "about to throw"; a.poser.Play(PlayerMove.WindUp, type.weightKg); a.Go(.6f); a.Go(.6f, forward: speed); a.poser.Play(PlayerMove.None);
            Check(worst < .02f, $"{type.id}{(sideways ? " sideways" : "")}, {type.weightKg} kg: never more than {worst * 1000:0} mm off ({when}), leaning back {-back:0} degrees");
        }
        Check(Carried.All(t => CargoPlaces.TakesDepth(Size(t).Z, false)), "and all of it goes on a car's roof as it is");
        Check(CargoPlaces.TakesDepth(Size(CargoCatalogue.Get("crate")).X, false) && !CargoPlaces.TakesDepth(Size(CargoCatalogue.Get("piano")).X, false), "a crate sideways too, but not a piano");
        float inside = 0f; string whose = "";
        foreach (var type in Carried)
        {
            var a = new Actor();
            a.Carry(type);
            a.state.inside = true;
            a.Go(.3f);
            a.each = x => { if (x.Miss > inside) (inside, whose) = (x.Miss, type.id); };
            Play(a, new Random(5));
        }
        Check(inside < .03f, $"nor in first person, whatever they do (at most {inside * 1000:0} mm, {whose})");
        var light = new Actor(); light.Carry(CargoCatalogue.Get("china")); light.Go(1f);
        var heavy = new Actor(); heavy.Carry(CargoCatalogue.Get("piano"));
        float low = 99f, high = -99f;
        heavy.Go(1f);
        heavy.each = x => { low = Math.Min(low, Lean(x)); high = Math.Max(high, Lean(x)); };
        heavy.Go(1f);
        Check(Lean(light) > -3f && (low + high) / 2f < -11f && (low + high) / 2f > -13f, $"china hardly makes them lean, and a piano does ({(low + high) / 2f:0.0} degrees)");
        Check(high - low > .5f && high - low < 4f, $"and shake ({high - low:0.0} degrees)");
        Check(PlayerPose.Stride(250f) < .7f && PlayerPose.Stride(0f) == 1f && PlayerPose.StepRate(1.4f, .65f) > PlayerPose.StepRate(1.4f), "with shorter, quicker steps");

        Console.WriteLine("Throwing");
        foreach (var type in new[] { CargoCatalogue.Get("china"), CargoCatalogue.Get("piano") })
        {
            var a = new Actor();
            a.Carry(type);
            a.Go(1f);
            float straight = Lean(a);
            a.poser.Play(PlayerMove.WindUp, type.weightKg);
            a.Go(1.5f);
            float back = straight - Lean(a), feet = a.LowestFoot;
            Check(back > 2f && a.poser.Move == PlayerMove.WindUp && Math.Abs(feet) < .03f, $"{type.id}: they lean back {back:0} degrees and stay like that until they let go, feet on the ground");
            a.state.carrying = false; a.state.kg = a.state.grip = 0f;
            a.poser.Play(PlayerMove.Throw, type.weightKg);
            float reach = 0f, bend = 0f;
            a.each = x => { reach = Math.Max(reach, PlayerBody.End(x.poser.Shown, true, true).Z); bend = Math.Max(bend, Lean(x)); };
            a.Go(.5f);
            a.each = null;
            a.Go(1f);
            float after = Lean(a);
            Check(reach > .5f && bend > 10f && Math.Abs(after) < 6f && a.poser.Move == PlayerMove.None, $"then the arms go out {reach * 100:0} cm, the body follows {bend:0} degrees, and they stand up again");
        }

        Console.WriteLine("Picking up and putting down");
        foreach (var type in Carried)
        {
            var size = Size(type);
            Vector3 held = new Vector3(0f, CarryMath.HoldHeight(size.Y), .25f + size.Z * .5f), down = new Vector3(.1f, 0f, .4f + size.Z * .5f);
            foreach (bool up in new[] { true, false })
            {
                var a = new Actor();
                if (!up) { a.Carry(type); a.Go(1f); }
                else a.Go(1f);
                float bend = 0f, jump = 0f, miss = 0f; PlayerPose before = null; string joint = "";
                a.each = x =>
                {
                    bend = Math.Max(bend, Lean(x));
                    if (before != null)
                        for (int i = 0; i < x.poser.Shown.values.Length; i++)
                            if (Math.Abs(x.poser.Shown.values[i] - before.values[i]) is var d && d > jump) (jump, joint) = (d, ((PlayerJoint)i).ToString());
                    before = new PlayerPose(); before.CopyFrom(x.poser.Shown);
                };
                a.state.carrying = up; a.state.kg = up ? type.weightKg : 0f; a.state.reaching = true;
                for (float t = a.dt; t < HandOver.Seconds; t += a.dt)
                {
                    float share = HandOver.Share(t);
                    a.HoldAt(size, Vector3.Lerp(up ? down : held, up ? held : down, share));
                    a.state.grip = up ? 1f : HandOver.LettingGo(share);
                    a.Frame(0f, 0f, 0f, 0f);
                    if (up ? t > .2f : share < .5f) miss = Math.Max(miss, a.Miss);
                }
                a.state.reaching = false;
                if (up) a.Carry(type); else a.state.grip = 0f;
                a.Go(.5f);
                bend -= Lean(a);
                Check(bend > 6f && miss < .06f && jump < 30f, $"{type.id} {(up ? "up" : "down")}: bends {bend:0} degrees, hands within {miss * 1000:0} mm, and nothing jerks ({joint} {jump:0} degrees in a frame)");
            }
        }

        Check(HandOver.Share(0f) == 0f && HandOver.Share(1f) == 1f && HandOver.LettingGo(0f) == 1f && HandOver.LettingGo(1f) == 0f, "an item starts where it was, ends where it is, and is let go of at the end");
        float nearest = 9f;
        for (float t = 0f; t <= 1f; t += .02f)
        {
            HandOver.Between(.1f, 0f, -.9f, 0f, .6f, .7f, t, out float x, out _, out float z);
            nearest = Math.Min(nearest, (float)Math.Sqrt(x * x + z * z));
        }
        HandOver.Between(.1f, 0f, -.9f, 0f, .6f, .7f, 1f, out float ex, out float ey, out float ez);
        Check(nearest > .69f && Math.Abs(ex) < 1e-4f && Math.Abs(ey - .6f) < 1e-4f && Math.Abs(ez - .7f) < 1e-4f, "something picked up from behind comes round them, not through");
        HandOver.Between(0f, 1f, 0f, 0f, .6f, .7f, .5f, out ex, out ey, out ez);
        Check(!float.IsNaN(ex) && Math.Abs(ez - .35f) < 1e-4f, "and from right on top of them it simply moves");
    }

    // ---------- Everything ----------

    /// <summary>All sorts of goings on, one after the other, with and without something to carry.</summary>
    static void Play(Actor a, Random random)
    {
        for (int i = 0; i < 60; i++)
        {
            float speed = (float)random.NextDouble() * 7f, way = (float)(random.NextDouble() * 2 * Math.PI), length = .1f + (float)random.NextDouble() * .6f;
            a.ice = random.Next(5) == 0; a.steep = random.Next(9) == 0; a.state.stumbling = random.Next(5) == 0;
            if (random.Next(12) == 0 && !a.state.carrying) a.poser.Play(PlayerMove.GetUp);
            if (random.Next(6) == 0) a.poser.Play(a.state.carrying ? random.Next(2) == 0 ? PlayerMove.None : PlayerMove.WindUp : PlayerMove.Throw, a.state.carrying ? a.state.kg : (float)random.NextDouble() * 250f);
            switch (random.Next(5))
            {
                case 0: a.Jump(1.8f + (float)random.NextDouble() * 4f, speed); break;
                case 1: a.Go(length, turn: (float)random.NextDouble() * 1400f - 700f); break;
                case 2: a.ground -= (float)random.NextDouble() * 9f; a.Jump(0f, speed); break;
                default: a.Go(length, speed * (float)Math.Sin(way), speed * (float)Math.Cos(way), (float)random.NextDouble() * 200f - 100f); break;
            }
        }
    }

    static void Limits()
    {
        Console.WriteLine("Whatever they do");
        var random = new Random(3);
        bool within = true, real = true; float knees = 0f, twist = 0f, under = 0f;
        foreach (var type in Carried.Prepend(null))
        {
            var a = new Actor();
            if (type != null) a.Carry(type);
            a.each = x =>
            {
                for (int i = 0; i < x.poser.Shown.values.Length; i++)
                {
                    float v = x.poser.Shown.values[i];
                    real &= !float.IsNaN(v);
                    within &= v >= PlayerBody.Limits[i].low - .001f && v <= PlayerBody.Limits[i].high + .001f;
                }
                knees = Math.Max(knees, x.poser.Shown[PlayerJoint.ShinL]);
                twist = Math.Max(twist, Math.Abs(x.poser.Shown[PlayerJoint.HipsTurn] + x.poser.Shown[PlayerJoint.ChestTurn]));
                if (!x.motion.Airborne && x.motion.AirTime == 0f) under = Math.Max(under, -x.LowestFoot);
            };
            Play(a, random);
        }
        Check(real && within, "every joint stays within what the model can do");
        Check(under < .14f, $"no foot goes far into the ground ({under * 100:0} cm at worst)");
    }

    /// <summary>In first person the camera stays where it is while the body moves, so nothing may move into it.</summary>
    static void Eyes()
    {
        var file = Model("Characters/Player");
        var random = new Random(11);
        var eye = new Vector3(0f, ViewMath.EyesAboveFeet, ViewMath.EyesAhead);
        var parts = new (string name, Func<PlayerPose, BodyFrame> frame, float[] mesh)[]
        {
            Part("Chest", PlayerBody.Chest), Part("Hips", PlayerBody.Hips),
            Part("Arm_L", p => PlayerBody.Upper(p, true, true)), Part("Arm_R", p => PlayerBody.Upper(p, true, false)),
            Part("Forearm_L", p => PlayerBody.Lower(p, true, true)), Part("Forearm_R", p => PlayerBody.Lower(p, true, false)),
            Part("Leg_L", p => PlayerBody.Upper(p, false, true)), Part("Leg_R", p => PlayerBody.Upper(p, false, false)),
        };
        (string, Func<PlayerPose, BodyFrame>, float[]) Part(string name, Func<PlayerPose, BodyFrame> frame)
        {
            var p = file.Find(name);
            var own = new float[p.vertices.Length];
            for (int i = 0; i < own.Length; i++) own[i] = (float)(p.vertices[i] - (i % 3 == 0 ? p.x : i % 3 == 1 ? p.y : p.z));
            return (name, frame, own);
        }
        float nearest = 9f; string which = "";
        foreach (var type in Carried.Prepend(null))
        {
            var a = new Actor { dt = 1 / 30f };
            if (type != null) a.Carry(type);
            a.state.inside = true;
            a.Go(.3f);
            a.each = x =>
            {
                foreach (var (name, frame, mesh) in parts)
                {
                    var f = frame(x.poser.Shown);
                    Vector3 from = f.In(eye);
                    for (int i = 0; i < mesh.Length; i += 3)
                    {
                        float d = Vector3.Distance(from, new Vector3(mesh[i], mesh[i + 1], mesh[i + 2]));
                        if (d < nearest) (nearest, which) = (d, $"{name}, carrying {(type == null ? "nothing" : type.id)}, {(x.motion.Flailing ? "flailing" : x.motion.Airborne ? "in the air" : x.motion.Walking ? $"at {x.motion.Pace:0.0} m/s" : "standing")}, {x.poser.Move}, stumbling {x.state.stumbling}, slip {x.motion.Slip:0.0}");
                    }
                }
            };
            Play(a, random);
            // And down to the ground and back.
            a.Go(1f);
            a.state.reaching = true; a.state.grip = 1f;
            a.HoldAt(new Vector3(.5f, .5f, .5f), new Vector3(.1f, 0f, .6f));
            a.Go(.4f);
        }
        Check(nearest > ViewMath.NearClip, $"in first person nothing comes nearer to the eyes than {nearest * 1000:0} mm ({which})");
    }
}
