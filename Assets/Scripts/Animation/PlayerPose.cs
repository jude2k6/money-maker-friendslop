using System;

namespace Downhill.Animation
{
    /// <summary>
    /// Every way the player model can move. Angles are in degrees with the signs the model uses: a negative pitch
    /// swings an arm or leg forwards. "Out" is always away from the body; the animator mirrors it for the left side.
    /// </summary>
    public enum PlayerJoint
    {
        HipsHeight, HipsPitch, HipsRoll,
        ChestTurn, ChestPitch, ChestRoll,
        HeadTurn, HeadPitch, HeadRoll, Jaw,
        ArmLPitch, ArmLOut, ForearmL, HandL,
        ArmRPitch, ArmROut, ForearmR, HandR,
        LegLPitch, LegLOut, ShinL, FootL,
        LegRPitch, LegROut, ShinR, FootR,
        HipsTurn, // the whole lower body under the chest. Only on foot, and not a joint of the model's
        Count,
    }

    /// <summary>
    /// A pose for the player, and the sums that make them. Plain C#, so it is tested and can be drawn in Blender
    /// without Unity. Lengths are metres and match Tools/blender/characters.py.
    /// </summary>
    public partial class PlayerPose
    {
        public const float Thigh = 0.297f, Shin = 0.278f, UpperArm = 0.230f, Forearm = 0.270f; // forearm to the palm
        const float Leg = Thigh + Shin, Deg = 180f / (float)Math.PI;

        public readonly float[] values = new float[(int)PlayerJoint.Count];

        public float this[PlayerJoint j]
        {
            get => values[(int)j];
            set => values[(int)j] = value;
        }

        public void Clear() => Array.Clear(values, 0, values.Length);

        public void CopyFrom(PlayerPose other) => Array.Copy(other.values, values, values.Length);

        public void MoveTowards(PlayerPose target, float blend)
        {
            for (int i = 0; i < values.Length; i++) values[i] += (target.values[i] - values[i]) * blend;
        }

        void Arm(bool left, float pitch, float outward, float bend, float hand = 0f)
        {
            int i = (int)(left ? PlayerJoint.ArmLPitch : PlayerJoint.ArmRPitch);
            values[i] = pitch; values[i + 1] = outward; values[i + 2] = bend; values[i + 3] = hand;
        }

        void LegTo(bool left, float pitch, float outward, float bend, float foot)
        {
            int i = (int)(left ? PlayerJoint.LegLPitch : PlayerJoint.LegRPitch);
            values[i] = pitch; values[i + 1] = outward; values[i + 2] = bend; values[i + 3] = foot;
        }

        // ---------- On foot ----------

        /// <summary>Breathing, shifting weight and glancing about.</summary>
        public void Stand(float time)
        {
            Clear();
            float breath = Sin(time * 1.6f), shift = Sin(time * 0.45f);
            this[PlayerJoint.HipsRoll] = shift * 2f;
            this[PlayerJoint.ChestRoll] = -shift * 2.5f;
            this[PlayerJoint.ChestPitch] = 2f + breath * 1.2f;
            this[PlayerJoint.HeadTurn] = 25f * Sin(time * 0.7f) * Sin(time * 0.23f);
            this[PlayerJoint.HeadPitch] = -breath * 1.5f;
            Arm(true, 4f, 9f + breath, -14f);
            Arm(false, 4f, 9f + breath, -14f);
            LegTo(true, 0f, 3f - shift * 2f, 0f, 0f);
            LegTo(false, 0f, 3f + shift * 2f, 0f, 0f);
        }

        static float Running(float speed) => Smooth((speed - 1.8f) / 1.6f);
        static float Swing(float speed) => speed < 2f ? Mix(12f, 32f, speed / 2f) : Mix(32f, 44f, (speed - 2f) / 3f);
        /// <summary>Share of the cycle each foot is planted.</summary>
        public static float Duty(float speed) => Mix(0.6f, 0.38f, Running(speed));

        /// <summary>Walk cycles a second at a speed in m/s, so the feet don't slide.</summary>
        /// <param name="stride">Share of the usual length of a step. Shorter ones have to be quicker.</param>
        public static float StepRate(float speed, float stride = 1f) => speed < 0.05f ? 0f : speed * Duty(speed) / (2f * Leg * Sin(Swing(speed) * stride / Deg));

        /// <summary>One moment of a walk or run. Phase is 0 to 1, and the left foot lands at 0.</summary>
        /// <param name="aside">Which way the feet go, in degrees to the right of the way the hips point.</param>
        public void Walk(float phase, float speed, float stride = 1f, float aside = 0f)
        {
            Clear();
            float run = Running(speed), swing = Swing(speed) * stride, duty = Duty(speed);
            float ahead = Cos(aside / Deg), across = Sin(aside / Deg);
            float drop = -10f;
            for (int side = 0; side < 2; side++)
            {
                float p = Wrap(phase + side * 0.5f);
                float hip, knee, toe = 0f;
                if (p < duty)
                {
                    float u = p / duty;
                    hip = Deg * (float)Math.Asin(Mix(-1f, 1f, u) * Sin(swing / Deg));
                    knee = 4f;
                    toe = 25f * Smooth((u - 0.7f) / 0.3f); // pushing off
                }
                else
                {
                    float u = (p - duty) / (1f - duty);
                    hip = Mix(swing, -swing, Smooth(u));
                    knee = 4f + Sin(u * (float)Math.PI) * Mix(48f, 100f, run);
                    toe = 25f * (1f - Smooth(u * 2f));
                }
                // Sideways the legs can't cross far, so those steps are shorter.
                float sway = Clamp(hip * across, -MostSway, MostSway), outward = 2f + 9f * Math.Abs(across) + (side == 0 ? sway : -sway);
                hip *= ahead;
                drop = Math.Max(drop, Drop(hip, knee, outward)); // the lowest foot is on the ground
                LegTo(side == 0, hip, outward, knee, Clamp(toe - hip - knee, -45f, 45f));
                // Arms go with the other leg.
                Arm(side == 0, -hip * Mix(0.8f, 1.2f, run) - 6f * run, 8f + 6f * run, Mix(-18f, -85f, run));
            }
            float half = Wrap(phase * 2f) * 0.5f;
            if (half > duty)
            {
                // Except between running strides, when there's a hop.
                float f = (half - duty) / (0.5f - duty);
                drop += 4f * f * (1f - f) * 0.05f;
            }
            this[PlayerJoint.HipsHeight] = drop;
            this[PlayerJoint.HipsRoll] = Sin(phase * Tau) * Mix(4f, 2f, run);
            this[PlayerJoint.ChestTurn] = Cos(phase * Tau) * Mix(7f, 13f, run);
            this[PlayerJoint.ChestPitch] = Mix(3f, 14f, run);
            this[PlayerJoint.ChestRoll] = -Sin(phase * Tau) * 4f;
            this[PlayerJoint.HeadTurn] = -this[PlayerJoint.ChestTurn];
            this[PlayerJoint.HeadPitch] = -this[PlayerJoint.ChestPitch] * 0.8f + Sin(phase * 2f * Tau) * 2f;
        }

        const float MostSway = 20f;

        /// <summary>How far the hips sink for a planted leg at these angles to touch the ground.</summary>
        static float Drop(float hip, float knee, float outward = 0f)
        {
            // The outward turn is inside the forward one, so it shortens the thigh and the part of the shin in line with it.
            float along = (Thigh + Shin * Cos(knee / Deg)) * Cos(outward / Deg), behind = Shin * Sin(knee / Deg);
            return along * Cos(hip / Deg) - behind * Sin(hip / Deg) - Leg;
        }

        /// <summary>In the air and not happy about it.</summary>
        public void Fall(float time)
        {
            Clear();
            float a = time * 11f;
            this[PlayerJoint.ChestPitch] = -12f;
            this[PlayerJoint.ChestTurn] = Sin(a * 0.5f) * 14f;
            this[PlayerJoint.HeadPitch] = -14f;
            this[PlayerJoint.Jaw] = 24f;
            Arm(true, -150f + Sin(a) * 28f, 28f, -30f + Cos(a) * 20f);
            Arm(false, -150f + Sin(a + 2.4f) * 28f, 28f, -30f + Cos(a + 2.4f) * 20f);
            LegTo(true, -25f + Sin(a) * 32f, 12f, 55f + Cos(a) * 25f, 15f);
            LegTo(false, -25f - Sin(a) * 32f, 12f, 55f - Cos(a) * 25f, 15f);
        }

        /// <summary>A mouth that flaps while its owner talks.</summary>
        public void Talk(float time) => this[PlayerJoint.Jaw] = 9f + 6f * Sin(time * 19f) + 5f * Sin(time * 31f);

        // ---------- Reaching ----------

        /// <summary>
        /// Puts a palm or an ankle on a point. The point is measured from the shoulder or hip, in the chest's or
        /// hips' own directions: x to the right, y up, z forwards. Too far away and the limb just points at it.
        /// </summary>
        public void Reach(bool arm, bool left, float x, float y, float z)
        {
            float upper = arm ? UpperArm : Thigh, lower = arm ? Forearm : Shin;
            float outX = left ? -x : x;
            float distance = Clamp((float)Math.Sqrt(outX * outX + y * y + z * z), Math.Abs(upper - lower) + 0.02f, upper + lower - 0.001f);
            float bend = (float)(Math.PI - Math.Acos(Clamp((upper * upper + lower * lower - distance * distance) / (2f * upper * lower), -1f, 1f)));
            if (arm) bend = -bend; // elbows fold forwards, knees back
            // Where the end is before the shoulder turns.
            float endY = -upper - lower * Cos(bend), endZ = -lower * Sin(bend);
            float outward = (float)Math.Asin(Clamp(outX / Math.Max(0.01f, -endY), -0.9f, 0.9f));
            float pitch = (float)(Math.Atan2(z, y) - Math.Atan2(endZ, endY * Cos(outward))) * Deg;
            while (pitch > 90f) pitch -= 360f;
            while (pitch < -270f) pitch += 360f;
            if (arm) Arm(left, pitch, outward * Deg, bend * Deg);
            else LegTo(left, pitch, outward * Deg, bend * Deg, Clamp(-pitch - bend * Deg, -45f, 45f));
        }

        // ---------- Sums ----------

        const float Tau = 2f * (float)Math.PI;
        static float Sin(float a) => (float)Math.Sin(a);
        static float Cos(float a) => (float)Math.Cos(a);
        static float Clamp(float v, float low, float high) => Math.Max(low, Math.Min(high, v));
        static float Mix(float a, float b, float t) => a + (b - a) * Clamp(t, 0f, 1f);
        static float Smooth(float t) { t = Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }
        static float Wrap(float t) => t - (float)Math.Floor(t);
    }

    /// <summary>Leg angles for the goat, cow and pig, which share a skeleton.</summary>
    public static class AnimalGait
    {
        /// <summary>Legs in the model's order: FL, FR, RL, RR. Opposite corners move together, and the back pair bunches up at a gallop.</summary>
        public static void Leg(int leg, float phase, float swing, float gallop, out float hip, out float shin)
        {
            float trot = leg == 0 || leg == 3 ? 0f : 0.5f;
            float bound = leg < 2 ? leg * 0.12f : 0.5f + (leg - 2) * 0.12f;
            float p = phase + trot + (bound - trot) * gallop;
            p -= (float)Math.Floor(p);
            const float Down = 0.55f;
            float fold = 0f;
            if (p < Down) hip = swing * (2f * p / Down - 1f);
            else
            {
                float u = (p - Down) / (1f - Down);
                hip = swing * (1f - 2f * u * u * (3f - 2f * u));
                fold = (float)Math.Sin(u * Math.PI) * (25f + swing);
            }
            shin = leg < 2 ? fold : -fold; // front knees fold back, rear hocks fold forward
        }

        /// <summary>Cycles a second at a speed, for legs of this length, so the hooves don't slide.</summary>
        public static float StepRate(float speed, float legLength, float swing) =>
            speed < 0.05f ? 0f : speed * 0.55f / (2f * legLength * (float)Math.Sin(swing * Math.PI / 180));
    }
}
