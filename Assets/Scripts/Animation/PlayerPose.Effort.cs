using System.Numerics;
using Downhill.OnFoot;

namespace Downhill.Animation
{
    // Pushing a car, and climbing a ledge. PlayerMove.Push and PlayerMove.Mantle start them. Placeholder numbers, never seen in play.
    public partial class PlayerPose
    {
        /// <summary>Seconds before a push is all there. It looks the same all through, and lasts until something else is played.</summary>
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

        /// <summary>
        /// Up on both hands, a knee over the edge, and on to their feet. Their feet are where MantleMath has them, so the edge
        /// sinks past the body as it goes up. Goes on top of Stand.
        /// </summary>
        public void Mantle(float through)
        {
            float tuck = Smooth(through / 0.3f) * (1f - Smooth((through - 0.65f) / 0.35f));
            float hands = Smooth(through / 0.1f) * (1f - Smooth((through - 0.55f) / 0.25f));
            this[PlayerJoint.ChestPitch] += 22f * tuck;
            this[PlayerJoint.HeadPitch] -= 14f * tuck;
            void Leg(bool left, float hip, float knee)
            {
                int i = PlayerBody.First(false, left);
                values[i] += (hip - values[i]) * tuck;
                values[i + 2] += (knee - values[i + 2]) * tuck;
                values[i + 3] += (15f - values[i + 3]) * tuck;
            }
            Leg(false, -95f, 105f);
            Leg(true, -25f, 60f);
            var palm = new Vector3(0.24f, 1.05f - 0.75f * MantleMath.Up(through), 0.38f - 0.3f * MantleMath.Over(through));
            Hold(true, new Vector3(-palm.X, palm.Y, palm.Z), hands);
            Hold(false, palm, hands);
        }
    }
}
