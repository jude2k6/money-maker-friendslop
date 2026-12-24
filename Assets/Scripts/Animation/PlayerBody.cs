using System;
using System.Numerics;

namespace Downhill.Animation
{
    /// <summary>Where a part's pivot is and which way it is turned, in the model's own space: x right, y up, z forwards, from between the feet.</summary>
    public readonly struct BodyFrame
    {
        public readonly Vector3 at;
        public readonly Quaternion turn;

        public BodyFrame(Vector3 at, Quaternion turn)
        {
            this.at = at;
            this.turn = turn;
        }

        public Vector3 Out(Vector3 local) => at + Vector3.Transform(local, turn);
        public Vector3 In(Vector3 point) => Vector3.Transform(point - at, Quaternion.Conjugate(turn));
    }

    /// <summary>
    /// Works out where a pose puts the player model's parts, the way ModelJoint turns them. With it, hands can be put on
    /// a crate and feet kept on the ground without Unity, and tested. The numbers are those of
    /// Tools/blender/characters.py, and a test compares them with the model file.
    /// </summary>
    public static class PlayerBody
    {
        const float Size = 1.21f, Deg = 180f / (float)Math.PI;

        public static readonly Vector3 HipsAt = V(0f, .56f, 0f), ChestAt = V(0f, .64f, 0f), HeadAt = V(0f, .97f, 0f);
        // The right side. The left is its mirror image.
        public static readonly Vector3 Shoulder = V(.19f, .90f, 0f), Elbow = V(.205f, .71f, 0f), Wrist = V(.21f, .53f, 0f);
        public static readonly Vector3 Hip = V(.095f, .56f, 0f), Knee = V(.105f, .315f, .01f), Ankle = V(.11f, .085f, 0f);
        /// <summary>The middle of the palm, with the hand in line with the arm.</summary>
        static readonly Vector3 PalmAt = new Vector3(Wrist.X, Elbow.Y - PlayerPose.Forearm, 0f);

        /// <summary>How far each joint goes, in PlayerJoint order: degrees, and metres for the hips' height. "Out" is outwards on both sides.</summary>
        public static readonly (float low, float high)[] Limits =
        {
            (-.5f * Size, .3f * Size), (-100f, 100f), (-40f, 40f),
            (-50f, 50f), (-35f, 60f), (-25f, 25f),
            (-80f, 80f), (-50f, 45f), (-30f, 30f), (0f, 28f),
            (-190f, 70f), (-45f, 160f), (-145f, 0f), (-70f, 70f),
            (-190f, 70f), (-45f, 160f), (-145f, 0f), (-70f, 70f),
            (-125f, 65f), (-15f, 60f), (0f, 140f), (-50f, 50f),
            (-125f, 65f), (-15f, 60f), (0f, 140f), (-50f, 50f),
            (-MostTwist, MostTwist), // no joint of the model's: PlayerAnimator turns the hips itself
        };

        /// <summary>How far the hips can turn under the chest, degrees.</summary>
        public const float MostTwist = 70f;

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z) * Size;
        static Vector3 Side(Vector3 v, bool left) => left ? new Vector3(-v.X, v.Y, v.Z) : v;
        static Quaternion X(float a) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, a / Deg);
        static Quaternion Y(float a) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, a / Deg);
        static Quaternion Z(float a) => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, a / Deg);

        public static BodyFrame Hips(PlayerPose p) =>
            new BodyFrame(HipsAt + new Vector3(0f, p[PlayerJoint.HipsHeight], 0f), Y(p[PlayerJoint.HipsTurn]) * X(p[PlayerJoint.HipsPitch]) * Z(p[PlayerJoint.HipsRoll]));

        public static BodyFrame Chest(PlayerPose p)
        {
            var hips = Hips(p);
            return new BodyFrame(hips.Out(ChestAt - HipsAt), hips.turn * Y(p[PlayerJoint.ChestTurn]) * X(p[PlayerJoint.ChestPitch]) * Z(p[PlayerJoint.ChestRoll]));
        }

        /// <summary>An upper arm or thigh.</summary>
        public static BodyFrame Upper(PlayerPose p, bool arm, bool left)
        {
            var body = arm ? Chest(p) : Hips(p);
            int i = First(arm, left);
            return new BodyFrame(body.Out(Side(arm ? Shoulder - ChestAt : Hip - HipsAt, left)), body.turn * X(p.values[i]) * Z(left ? -p.values[i + 1] : p.values[i + 1]));
        }

        /// <summary>A forearm or shin.</summary>
        public static BodyFrame Lower(PlayerPose p, bool arm, bool left)
        {
            var upper = Upper(p, arm, left);
            return new BodyFrame(upper.Out(Side(arm ? Elbow - Shoulder : Knee - Hip, left)), upper.turn * X(p.values[First(arm, left) + 2]));
        }

        /// <summary>The middle of a palm, or an ankle.</summary>
        public static Vector3 End(PlayerPose p, bool arm, bool left) => Lower(p, arm, left).Out(Side(arm ? PalmAt - Elbow : Ankle - Knee, left));

        /// <summary>Where an arm or leg starts in the pose's values.</summary>
        public static int First(bool arm, bool left) => (int)(arm ? left ? PlayerJoint.ArmLPitch : PlayerJoint.ArmRPitch : left ? PlayerJoint.LegLPitch : PlayerJoint.LegRPitch);
    }
}
