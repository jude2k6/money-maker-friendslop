using System.Numerics;
using Downhill.OnFoot;

namespace Downhill.Animation
{
    // Pushing a car, climbing a ledge, and giving a teammate a hand. PlayerMove.Push, Mantle, Help and Helped start them. Placeholder numbers, never seen in play.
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

        /// <summary>Seconds until a hand is all the way out. It stays there until something else is played.</summary>
        public const float HelpSeconds = 0.35f;

        /// <summary>Reaching down to someone, bent over with one hand on a knee. Goes on top of Stand.</summary>
        public void Help(float through)
        {
            float share = Smooth(through);
            this[PlayerJoint.ChestTurn] += (-14f - this[PlayerJoint.ChestTurn]) * share; // the right shoulder goes ahead
            this[PlayerJoint.ChestPitch] += (30f - this[PlayerJoint.ChestPitch]) * share;
            this[PlayerJoint.HeadTurn] *= 1f - share;
            this[PlayerJoint.HeadPitch] += 8f * share;
            Lean(26f * share);
            Hold(false, new Vector3(0.1f, 0.42f, 0.72f), share);
            Hold(true, new Vector3(-0.2f, 0.42f, 0.24f), share);
        }
        /// <summary>How far down the hips are, metres. For Sink.</summary>
        public static float HelpDepth(float through) => 0.14f * Smooth(through);

        /// <summary>One arm up to whoever pulls, the other hand on the bank and a knee against it. Their feet are where the host has them.</summary>
        public void Helped(float through)
        {
            float share = Smooth(through);
            this[PlayerJoint.ChestPitch] += (6f - this[PlayerJoint.ChestPitch]) * share;
            this[PlayerJoint.ChestRoll] += 8f * share;
            this[PlayerJoint.HeadTurn] *= 1f - share;
            this[PlayerJoint.HeadPitch] += (-24f - this[PlayerJoint.HeadPitch]) * share; // looking up
            int knee = PlayerBody.First(false, true);
            values[knee] += (-46f - values[knee]) * share;
            values[knee + 2] += (62f - values[knee + 2]) * share;
            values[knee + 3] += (-10f - values[knee + 3]) * share;
            Hold(false, new Vector3(0.16f, 1.5f, 0.24f), share);
            Hold(true, new Vector3(-0.24f, 0.95f, 0.36f), share);
        }
    }
}
