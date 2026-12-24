using System;
using System.Numerics;

namespace Downhill.Animation
{
    /// <summary>
    /// Something done once, for a moment, or for as long as it takes (WalkerPoser.Holds). Machines start GetUp for
    /// themselves from what they see. Things a player chooses to do are started on the host with PlayerWalker.Act, which
    /// tells everyone (ActionState). To add one: put it at the end, as the numbers are sent, and give it a length in
    /// WalkerPoser.Seconds and a pose in PlayerPose.Perform.
    /// </summary>
    public enum PlayerMove : byte { None, GetUp, Throw, Push, Mantle, WindUp, Help, Helped }

    // What the body does when someone on foot jumps, lands, carries, slips and so on. WalkerPoser decides when.
    public partial class PlayerPose
    {
        /// <summary>Length of a step while carrying this much, as a share of the usual.</summary>
        public static float Stride(float kg) => 1f - 0.35f * Heavy(kg);

        /// <summary>From 0 for nothing to 1 for a piano.</summary>
        static float Heavy(float kg) => kg > 0f ? Math.Min(1f, kg / 250f) : 0f;

        /// <summary>One moment of a move, from 0 to 1 of the way through it. Goes on top of Stand or Walk.</summary>
        /// <param name="kg">What they hold, or have just let go of.</param>
        public void Perform(PlayerMove move, float through, float kg = 0f)
        {
            switch (move)
            {
                case PlayerMove.GetUp: GetUp(through); break;
                case PlayerMove.WindUp: WindUp(through, kg); break;
                case PlayerMove.Throw: Throw(through, kg); break;
                case PlayerMove.Push: Push(); break;
                case PlayerMove.Mantle: Mantle(through); break;
                case PlayerMove.Help: Help(through); break;
                case PlayerMove.Helped: Helped(through); break;
            }
        }

        // ---------- In the air ----------

        /// <summary>
        /// Up with the knees tucked, over the top, and down with the arms out. The push off is separate: see PushOff.
        /// </summary>
        /// <param name="climb">How fast they go up, m/s.</param>
        /// <param name="size">1 for a full jump, less for a hop.</param>
        public void Air(float time, float climb, float size)
        {
            Clear();
            float down = Smooth((1.5f - climb) / 3f), flap = Sin(time * 9f) * 6f * down;
            this[PlayerJoint.ChestPitch] = Mix(8f, 5f, down);
            this[PlayerJoint.HeadPitch] = Mix(-10f, 14f, down) * size;
            Arm(true, Mix(-95f, -25f, down) * size, 10f + Mix(12f, 62f, down) * size + flap, Mix(-50f, -22f, down));
            Arm(false, Mix(-95f, -25f, down) * size, 10f + Mix(12f, 62f, down) * size - flap, Mix(-50f, -22f, down));
            LegTo(true, Mix(-62f, -20f, down) * size, 5f + 5f * down, Mix(92f, 30f, down) * size, 12f);
            LegTo(false, Mix(-34f, 2f, down) * size, 5f + 5f * down, Mix(70f, 20f, down) * size, 18f);
        }

        /// <summary>The moment of a jump when the legs push, from 0 to 1. Goes on top of Air.</summary>
        public void PushOff(float share)
        {
            void To(PlayerJoint j, float value) => this[j] += (value - this[j]) * share;
            To(PlayerJoint.ChestPitch, 20f);
            To(PlayerJoint.HeadPitch, -14f);
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                int arm = PlayerBody.First(true, left), leg = PlayerBody.First(false, left);
                values[arm] += (38f - values[arm]) * share;
                values[arm + 2] += (-25f - values[arm + 2]) * share;
                values[leg] += (-46f - values[leg]) * share;
                values[leg + 2] += (88f - values[leg + 2]) * share;
                values[leg + 3] += (-35f - values[leg + 3]) * share;
            }
        }

        // ---------- On the ground ----------

        /// <summary>Points the lower body somewhere else than the chest, which with the head keeps looking ahead.</summary>
        /// <param name="twist">Degrees to the right.</param>
        /// <param name="square">The chest has to face straight ahead, as it carries something.</param>
        public void Turn(float twist, bool square)
        {
            float swing = this[PlayerJoint.ChestTurn] * (square ? 0.3f : 1f - 0.5f * Math.Min(1f, Math.Abs(twist) / 45f)), glance = this[PlayerJoint.HeadTurn] + this[PlayerJoint.ChestTurn];
            this[PlayerJoint.HipsTurn] = twist;
            this[PlayerJoint.ChestTurn] = Clamp(swing - twist, -50f, 50f);
            this[PlayerJoint.HeadTurn] = Clamp(glance - twist - this[PlayerJoint.ChestTurn], -80f, 80f);
        }

        /// <summary>Picks up one foot and then the other, to stand another way round.</summary>
        /// <param name="toRight">Which foot goes first.</param>
        public void StepRound(float through, bool toRight)
        {
            for (int side = 0; side < 2; side++)
            {
                bool first = side == 0 != toRight;
                float lift = Sin(Clamp(first ? through * 2f : through * 2f - 1f, 0f, 1f) * (float)Math.PI);
                int leg = PlayerBody.First(false, side == 0);
                values[leg] -= 24f * lift;
                values[leg + 2] += 46f * lift;
                values[leg + 3] -= 14f * lift;
            }
        }

        /// <summary>Leans the whole body from the hips, forwards if positive, and keeps the legs under it.</summary>
        public void Lean(float degrees)
        {
            this[PlayerJoint.HipsPitch] += degrees;
            this[PlayerJoint.LegLPitch] -= degrees;
            this[PlayerJoint.LegRPitch] -= degrees;
            this[PlayerJoint.HeadPitch] -= degrees * 0.8f;
        }

        /// <summary>Heels in, one foot ahead, leaning back: stopping after a run, or sliding along.</summary>
        public void Brace(float share)
        {
            braced.Clear();
            braced[PlayerJoint.HipsPitch] = -9f;
            braced[PlayerJoint.ChestPitch] = 9f;
            braced[PlayerJoint.HeadPitch] = 2f;
            braced.LegTo(true, -30f, 7f, 22f, 6f);
            braced.LegTo(false, 6f, 9f, 34f, -31f);
            braced.Arm(true, -38f, 34f, -45f);
            braced.Arm(false, -30f, 40f, -40f);
            braced[PlayerJoint.HipsTurn] = this[PlayerJoint.HipsTurn];
            braced[PlayerJoint.ChestTurn] = this[PlayerJoint.ChestTurn];
            braced[PlayerJoint.HeadTurn] = this[PlayerJoint.HeadTurn];
            braced.StandOnFeet();
            MoveTowards(braced, Clamp(share, 0f, 1f));
        }
        static readonly PlayerPose braced = new PlayerPose(); // only for sums, on the one thread there is

        /// <summary>Feet going everywhere and arms trying to make up for it. Goes on top of anything.</summary>
        public void Wobble(float time, float share)
        {
            float a = Sin(time * 8.3f), b = Sin(time * 11.9f + 1f);
            this[PlayerJoint.HipsRoll] += 7f * a * share;
            this[PlayerJoint.ChestRoll] -= 12f * a * share;
            this[PlayerJoint.ChestPitch] += 7f * b * share;
            this[PlayerJoint.HeadRoll] += 6f * a * share;
            this[PlayerJoint.LegLOut] += (5f + 5f * b) * share;
            this[PlayerJoint.LegROut] += (5f - 5f * b) * share;
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                int arm = PlayerBody.First(true, left);
                float wave = left ? a : -a;
                values[arm] += (-30f + 45f * wave - values[arm]) * share;
                values[arm + 1] += (70f + 25f * (left ? b : -b) - values[arm + 1]) * share;
                values[arm + 2] += (-25f - values[arm + 2]) * share;
            }
        }

        /// <summary>Nearly over: pitched forwards with the arms thrown out.</summary>
        public void Stumble(float time, float share)
        {
            Lean(8f * share);
            this[PlayerJoint.ChestPitch] += 16f * share;
            this[PlayerJoint.HeadPitch] -= 14f * share;
            Wobble(time * 1.3f, 0.7f * share);
        }

        /// <summary>On hands and haunches, and up from there.</summary>
        void GetUp(float through)
        {
            float low = 1f - Smooth((through - 0.35f) / 0.65f);
            this[PlayerJoint.ChestPitch] += 34f * low;
            this[PlayerJoint.HeadPitch] -= 22f * low;
            this[PlayerJoint.ChestRoll] -= 8f * low;
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                int arm = PlayerBody.First(true, left);
                values[arm] += ((left ? -62f : -38f) - values[arm]) * low;
                values[arm + 1] += (16f - values[arm + 1]) * low;
                values[arm + 2] += ((left ? -12f : -60f) - values[arm + 2]) * low;
            }
        }
        /// <summary>How far down the hips are at a moment of getting up, metres. For Sink.</summary>
        public static float GetUpDepth(float through) => 0.28f * (1f - Smooth((through - 0.35f) / 0.65f));

        // ---------- Throwing ----------

        /// <summary>Leaning back to throw. The hands stay on the item, so only the body moves. Further with something light.</summary>
        void WindUp(float through, float kg)
        {
            float back = Smooth(through) * (9f - 5f * Heavy(kg));
            Lean(-back);
            this[PlayerJoint.ChestPitch] -= back * 0.4f;
        }
        /// <summary>How far down the hips are, metres. For Sink. Something heavy has to come from the legs.</summary>
        public static float WindUpDepth(float through, float kg) => Smooth(through) * (0.03f + 0.09f * Heavy(kg));

        /// <summary>Arms flung out after it, and back to where they were. With something heavy it is a shove, and it takes the body along.</summary>
        void Throw(float through, float kg)
        {
            const float outUntil = 0.35f;
            float share = 1f - Smooth((through - outUntil) / (1f - outUntil)), heavy = Heavy(kg);
            Lean(Mix(7f, 13f, heavy) * share);
            this[PlayerJoint.ChestPitch] += Mix(12f, 22f, heavy) * share;
            this[PlayerJoint.HeadPitch] -= Mix(8f, 14f, heavy) * share;
            for (int side = 0; side < 2; side++)
            {
                int arm = PlayerBody.First(true, side == 0);
                values[arm] += (Mix(-108f, -84f, heavy) - values[arm]) * share;
                values[arm + 1] += (9f - values[arm + 1]) * share;
                values[arm + 2] += (-9f - values[arm + 2]) * share;
                values[arm + 3] += (0f - values[arm + 3]) * share;
            }
        }

        // ---------- Carrying ----------

        /// <summary>Arms round something, leaning back against its weight. Goes on top of whatever the legs do. Hold then puts the hands right on it.</summary>
        public void Carry(float kg, float time)
        {
            float heavy = Heavy(kg);
            this[PlayerJoint.ChestPitch] = -12f * heavy;
            this[PlayerJoint.ChestRoll] *= 1f - 0.5f * heavy;
            this[PlayerJoint.HeadPitch] = 6f + 6f * heavy;
            Arm(true, -52f, 4f, -42f, 0f);
            Arm(false, -52f, 4f, -42f, 0f);
            if (kg <= 100f) return;
            // Straining.
            float shake = 0.35f + 0.65f * Clamp((kg - 100f) / 150f, 0f, 1f);
            this[PlayerJoint.ChestRoll] += Sin(time * 47f) * 0.8f * shake;
            this[PlayerJoint.ChestPitch] += Sin(time * 61f) * 0.7f * shake;
            this[PlayerJoint.HeadPitch] += Sin(time * 53f) * 1.3f * shake;
            this[PlayerJoint.HeadRoll] += Sin(time * 39f) * 1.3f * shake;
            this[PlayerJoint.Jaw] = 5f * shake;
        }

        /// <summary>
        /// Where the right palm goes on something held this way round: measured from the middle of its underside, x to
        /// the right, y up and z away from the holder. Round the sides if arms can, and otherwise on the near face.
        /// </summary>
        /// <param name="bottom">How high its underside is held.</param>
        public static Vector3 Grip(float width, float height, float depth, float bottom)
        {
            float y = Clamp(0.93f - bottom, 0.04f, Math.Max(0.05f, height - 0.07f));
            return width <= 0.68f ? new Vector3(width * 0.5f + 0.02f, y, -depth * 0.5f + Math.Min(0.05f, depth * 0.5f)) : new Vector3(0.27f, y, -depth * 0.5f - 0.02f);
        }

        /// <summary>Puts a palm on a point in the model's space, this much of the way from where it is now. False if it can't reach that far.</summary>
        public bool Hold(bool left, Vector3 point, float share)
        {
            int arm = PlayerBody.First(true, left);
            float a = values[arm], b = values[arm + 1], c = values[arm + 2], d = values[arm + 3];
            float miss = Aim(true, left, point);
            values[arm + 3] = 0f;
            values[arm] = a + (values[arm] - a) * share;
            values[arm + 1] = b + (values[arm + 1] - b) * share;
            values[arm + 2] = c + (values[arm + 2] - c) * share;
            values[arm + 3] = d * (1f - share);
            return miss < 0.02f;
        }

        /// <summary>Bends down, from 0 to 1, with the feet where they are.</summary>
        /// <param name="upright">Only with the knees: someone looking through their own eyes would have their chest in the way.</param>
        public void Stoop(float share, bool upright)
        {
            if (share <= 0f) return;
            FootAt(true, out var left, out float leftSole);
            FootAt(false, out var right, out float rightSole);
            this[PlayerJoint.HipsHeight] -= 0.28f * share;
            if (!upright)
            {
                this[PlayerJoint.HipsPitch] += 26f * share;
                this[PlayerJoint.ChestPitch] += 34f * share;
                this[PlayerJoint.HeadPitch] -= 26f * share;
            }
            StandAt(true, left, leftSole);
            StandAt(false, right, rightSole);
        }

        /// <summary>How far they have to stoop, 0 to 1, for both palms to get to these points, or as near as they can.</summary>
        public float StoopFor(Vector3 left, Vector3 right, bool upright)
        {
            float best = 0f, least = float.MaxValue;
            for (int i = 0; i <= 10; i++)
            {
                stooped.CopyFrom(this);
                stooped.Stoop(i * 0.1f, upright);
                float away = Math.Max(Vector3.Distance(PlayerBody.Upper(stooped, true, true).at, left), Vector3.Distance(PlayerBody.Upper(stooped, true, false).at, right)) - (UpperArm + Forearm - 0.03f);
                if (away <= 0f) return i * 0.1f;
                if (away >= least - 0.001f) continue;
                least = away;
                best = i * 0.1f;
            }
            return best;
        }
        static readonly PlayerPose stooped = new PlayerPose();

        // ---------- Feet ----------

        /// <summary>Lowers the hips by this much and bends the knees, so that the feet stay where they are.</summary>
        public void Sink(float metres)
        {
            if (metres <= 0f) return;
            FootAt(true, out var left, out float leftSole);
            FootAt(false, out var right, out float rightSole);
            this[PlayerJoint.HipsHeight] -= metres;
            StandAt(true, left, leftSole);
            StandAt(false, right, rightSole);
        }

        /// <summary>Raises or lowers the hips until the lowest foot is on the ground.</summary>
        public void StandOnFeet() =>
            this[PlayerJoint.HipsHeight] += PlayerBody.Ankle.Y - Math.Min(PlayerBody.End(this, false, true).Y, PlayerBody.End(this, false, false).Y);

        /// <summary>An ankle, and how far its sole is tipped, in degrees.</summary>
        void FootAt(bool left, out Vector3 ankle, out float sole)
        {
            int leg = PlayerBody.First(false, left);
            ankle = PlayerBody.End(this, false, left);
            sole = this[PlayerJoint.HipsPitch] + values[leg] + values[leg + 2] + values[leg + 3];
        }

        void StandAt(bool left, Vector3 ankle, float sole)
        {
            int leg = PlayerBody.First(false, left);
            Aim(false, left, ankle);
            values[leg + 3] = Clamp(sole - this[PlayerJoint.HipsPitch] - values[leg] - values[leg + 2], -50f, 50f);
        }

        /// <summary>Points a limb so that its end is at a point in the model's space, within what its joints can do. Gives how far off it still is.</summary>
        float Aim(bool arm, bool left, Vector3 point)
        {
            Vector3 aim = point;
            float miss = 0f;
            // Reach takes limbs to be straight and the model's aren't quite, so look where it ended up and correct for that.
            for (int i = 0; i < 4; i++)
            {
                var body = arm ? PlayerBody.Chest(this) : PlayerBody.Hips(this);
                Vector3 p = body.In(aim) - body.In(PlayerBody.Upper(this, arm, left).at);
                Reach(arm, left, p.X, p.Y, p.Z);
                Limit(PlayerBody.First(arm, left), 4);
                Vector3 off = point - PlayerBody.End(this, arm, left);
                miss = off.Length();
                if (miss < 0.002f) break;
                aim += off;
                if ((aim - point).Length() > 0.1f) break; // out of reach
            }
            return miss;
        }

        // ---------- Limits ----------

        /// <summary>Keeps every joint within what the model can do.</summary>
        public void Limit() => Limit(0, values.Length);

        void Limit(int from, int count)
        {
            for (int i = from; i < from + count; i++) values[i] = Clamp(values[i], PlayerBody.Limits[i].low, PlayerBody.Limits[i].high);
        }
    }
}
