using System;

namespace Downhill.Animation
{
    /// <summary>Something a player on foot does to be seen. Sent over the network as its number, so only add to the end.</summary>
    public enum Emote : byte { None, Wave, Point, Cheer, Dance, Facepalm, Payday }

    // The emotes' poses. Palms are placed with Reach, measured from the shoulder: x to the right, y up, z forwards.
    public partial class PlayerPose
    {
        /// <summary>One moment of an emote, this many seconds in. Goes on top of Stand.</summary>
        public void Perform(Emote emote, float t)
        {
            switch (emote)
            {
                case Emote.Wave: Wave(t); break;
                case Emote.Point: Point(t); break;
                case Emote.Cheer: Cheer(t); break;
                case Emote.Dance: Dance(t); break;
                case Emote.Facepalm: Facepalm(t); break;
                case Emote.Payday: Payday(t); break;
            }
        }

        /// <summary>Sitting down: an emote's body and head, on top of however they lean.</summary>
        public void AddBody(PlayerPose emote, float share)
        {
            for (int i = (int)PlayerJoint.ChestTurn; i <= (int)PlayerJoint.Jaw; i++) values[i] += emote.values[i] * share;
        }

        /// <summary>Sitting down: the arms an emote needs. The other stays where it holds on.</summary>
        public void TakeArms(PlayerPose from, Emote emote, float share)
        {
            for (int i = (int)(emote == Emote.Cheer ? PlayerJoint.ArmLPitch : PlayerJoint.ArmRPitch); i <= (int)PlayerJoint.HandR; i++)
                values[i] += (from.values[i] - values[i]) * share;
        }

        void Wave(float t)
        {
            float a = Sin(t * 10f);
            Reach(true, false, 0.24f + 0.13f * a, 0.34f, 0.12f);
            this[PlayerJoint.HandR] = 0f;
            this[PlayerJoint.ChestRoll] = -4f - 2f * a;
            this[PlayerJoint.HeadRoll] = 8f;
            this[PlayerJoint.HeadTurn] = 0f;
            this[PlayerJoint.Jaw] = 8f;
        }

        void Point(float t)
        {
            float jab = Math.Max(0f, Sin(t * 9f)) * Clamp(1.5f - t, 0f, 1f); // twice, then held
            this[PlayerJoint.ChestTurn] = -10f;
            this[PlayerJoint.ChestPitch] = 6f + 4f * jab;
            this[PlayerJoint.HeadTurn] = 8f;
            this[PlayerJoint.HeadPitch] = -4f;
            Reach(true, false, 0.08f, 0.06f, 0.6f);
            Reach(true, true, -0.07f, -0.33f, 0.04f); // fist on the hip
        }

        void Cheer(float t)
        {
            float beat = Math.Abs(Sin(t * 7f));
            Bounce(10f + 45f * (1f - beat));
            this[PlayerJoint.ChestPitch] = -8f;
            this[PlayerJoint.HeadPitch] = -16f;
            this[PlayerJoint.Jaw] = 20f;
            Arm(true, -168f, 26f + 8f * beat, -55f + 45f * beat);
            Arm(false, -168f, 26f + 8f * beat, -55f + 45f * beat);
        }

        /// <summary>Two beats to a bar: hips one way, arms the other. It joins up after DanceSeconds.</summary>
        public const float DanceSeconds = 1.25f;

        void Dance(float t)
        {
            float bar = t / DanceSeconds * Tau, sway = Sin(bar), beat = Cos(bar * 2f);
            Bounce(24f + 18f * beat);
            this[PlayerJoint.HipsRoll] = 12f * sway;
            this[PlayerJoint.ChestRoll] = -16f * sway;
            this[PlayerJoint.ChestTurn] = 24f * Cos(bar);
            this[PlayerJoint.ChestPitch] = 5f + 4f * beat;
            this[PlayerJoint.HeadTurn] = -18f * Cos(bar);
            this[PlayerJoint.HeadRoll] = 10f * sway;
            this[PlayerJoint.HeadPitch] = 6f * beat;
            Reach(true, false, 0.14f, 0.05f + 0.26f * sway, 0.24f);
            Reach(true, true, -0.14f, 0.05f - 0.26f * sway, 0.24f);
        }

        void Facepalm(float t)
        {
            float shake = Sin(t * 5f) * Smooth((t - 1f) * 2f);
            this[PlayerJoint.ChestPitch] = 10f;
            this[PlayerJoint.ChestRoll] = 0f;
            this[PlayerJoint.HeadPitch] = 20f;
            this[PlayerJoint.HeadRoll] = 0f;
            this[PlayerJoint.HeadTurn] = 9f * shake;
            Reach(true, false, -0.17f, 0.2f, 0.25f);
            this[PlayerJoint.HandR] = -30f;
            Arm(true, 8f, 5f, -6f);
        }

        // Making it rain, with a hop on every other throw.
        void Payday(float t)
        {
            float hop = Math.Max(0f, Sin(t * 8f)), crouch = Math.Max(0f, -Sin(t * 8f));
            Bounce(8f + 55f * crouch);
            this[PlayerJoint.HipsHeight] += 0.11f * hop;
            this[PlayerJoint.ChestPitch] = -6f + 8f * crouch;
            this[PlayerJoint.ChestTurn] = 16f * Sin(t * 4f);
            this[PlayerJoint.HeadPitch] = -14f;
            this[PlayerJoint.HeadTurn] = 0f;
            this[PlayerJoint.Jaw] = 14f + 10f * hop;
            float left = 0.5f + 0.5f * Sin(t * 8f), right = 1f - left;
            Reach(true, true, -0.08f - 0.16f * left, -0.08f + 0.44f * left, 0.3f - 0.16f * left);
            Reach(true, false, 0.08f + 0.16f * right, -0.08f + 0.44f * right, 0.3f - 0.16f * right);
        }

        /// <summary>Bends both knees this far, sinking the hips so that the feet stay on the ground.</summary>
        void Bounce(float knees)
        {
            float hip = -knees * 0.5f;
            LegTo(true, hip, 6f, knees, -hip - knees);
            LegTo(false, hip, 6f, knees, -hip - knees);
            this[PlayerJoint.HipsHeight] = Drop(hip, knees);
        }
    }
}
