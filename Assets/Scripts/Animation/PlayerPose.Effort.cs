using System.Numerics;

namespace Downhill.Animation
{
    // Pushing a car, and climbing a ledge. PlayerMove.Push starts the first. Placeholder numbers, never seen in play.
    public partial class PlayerPose
    {
        /// <summary>How long one call to push lasts, seconds. It looks the same all through, so it is started again until they stop.</summary>
        public const float PushSeconds = 0.6f;
        /// <summary>Where the right palm is while pushing, in the model's space: just in front of them, as wide as the shoulders.</summary>
        public static readonly Vector3 PushPalm = new Vector3(0.22f, 1.02f, 0.4f);

        /// <summary>Leaning into something heavy with both hands flat on it. Goes on top of Stand or Walk, whose legs it keeps.</summary>
        public void Push()
        {
            this[PlayerJoint.ChestTurn] *= 0.3f;
            this[PlayerJoint.ChestRoll] *= 0.3f;
            this[PlayerJoint.HeadTurn] *= 0.3f;
            this[PlayerJoint.ChestPitch] = 14f;
            this[PlayerJoint.HeadPitch] = 4f; // head down
            Lean(12f);
            Hold(true, new Vector3(-PushPalm.X, PushPalm.Y, PushPalm.Z), 1f);
            Hold(false, PushPalm, 1f);
        }
    }
}
