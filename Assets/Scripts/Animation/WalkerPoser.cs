using System;
using System.Numerics;

namespace Downhill.Animation
{
    /// <summary>What someone on foot is up to besides moving. Known on every machine.</summary>
    public struct WalkerState
    {
        public bool carrying, stumbling;
        /// <summary>Fall whatever the motion says, for the model gallery.</summary>
        public bool falling;
        /// <summary>Someone looks out through this model's eyes, so its chest and arms must stay out of the way.</summary>
        public bool inside;
        /// <summary>What they carry, kg.</summary>
        public float kg;
        /// <summary>How much the hands are on something, 0 to 1, and where, in the model's space.</summary>
        public float grip;
        public Vector3 leftHand, rightHand;
        /// <summary>What they hold is on its way to or from the ground, so they bend to it.</summary>
        public bool reaching;
        /// <summary>An emote's pose, and how much of it to show.</summary>
        public PlayerPose emote;
        public float emoteShare;
    }

    /// <summary>
    /// Puts together the pose of someone on foot from how they move (WalkerMotion) and what they are doing, and moves
    /// smoothly from one to the next. Plain C#, so it is tested. Later wins: legs, then body, then emotes, then what they
    /// hold, because hands must stay on that whatever else goes on.
    /// </summary>
    public sealed class WalkerPoser
    {
        const float PushOffSeconds = 0.08f, GripSeconds = 0.14f;
        /// <summary>Degrees they lean at the most when seen from inside. Upright, the scarf would be right under the eyes and in the picture.</summary>
        const float MostLeanInside = -15f;
        const float LeastStoop = 0.2f; // even to something tall

        readonly PlayerPose pose = new PlayerPose(), target = new PlayerPose();
        /// <summary>What to show.</summary>
        public PlayerPose Shown { get; } = new PlayerPose();
        public PlayerMove Move { get; private set; }

        float moveTime, moveKg, grip, stoop, stumble, sprint, stepping;
        bool fresh = true;

        /// <summary>How long a move takes, seconds.</summary>
        public static float Seconds(PlayerMove move) => move switch
        {
            PlayerMove.GetUp => 0.6f,
            PlayerMove.Throw => 0.5f,
            PlayerMove.WindUp => 0.35f,
            PlayerMove.Push => PlayerPose.PushSeconds,
            PlayerMove.Mantle => OnFoot.MantleMath.Seconds,
            PlayerMove.Help => PlayerPose.HelpSeconds,
            PlayerMove.Helped => PlayerPose.HelpSeconds,
            _ => 0f,
        };
        /// <summary>How far through the move they are, 0 to 1.</summary>
        public float Through => Seconds(Move) <= 0f ? 1f : Math.Min(1f, moveTime / Seconds(Move));

        /// <summary>It stays as it is at its end until something else is played, which can be None.</summary>
        public static bool Holds(PlayerMove move) => move == PlayerMove.Push || move == PlayerMove.WindUp || move == PlayerMove.Help || move == PlayerMove.Helped;
        /// <summary>They are on their way up something, which is neither a jump nor a landing.</summary>
        public bool Climbing => Move == PlayerMove.Mantle || Move == PlayerMove.Helped;

        /// <summary>The next pose is shown at once, and nothing carries on from before.</summary>
        public void Reset()
        {
            fresh = true;
            Move = PlayerMove.None;
            grip = stoop = stumble = sprint = stepping = 0f;
        }

        /// <summary>Goes on from another pose, such as sitting.</summary>
        public void StartFrom(PlayerPose from)
        {
            Reset();
            pose.CopyFrom(from);
            Array.Copy(from.values, (int)PlayerJoint.ArmLPitch, arms, 0, arms.Length);
            fresh = false;
        }

        /// <param name="kg">For a throw, what they hold or have just let go of.</param>
        public void Play(PlayerMove move, float kg = 0f)
        {
            Move = move;
            moveKg = kg;
            moveTime = 0f;
        }

        /// <param name="clock">Seconds, for breathing and wobbling.</param>
        public void Tick(float dt, float clock, WalkerMotion m, in WalkerState s)
        {
            bool emoting = s.emoteShare > 0f;
            Legs(clock, m, s);
            Body(dt, clock, m, s);
            if (emoting) target.MoveTowards(s.emote, s.emoteShare);
            RunMove(dt, m, s.grip > 0f);
            if (s.inside) KeepClear(target);

            // Slow enough to blend one move into the next, and then quick enough that planted feet don't slide.
            stepping = m.Walking && (Move == PlayerMove.None || Move == PlayerMove.Push) ? Math.Min(1f, stepping + dt * 4f) : 0f;
            float rate = m.Flailing || s.falling ? 10f : m.Airborne || emoting && !m.Walking ? 18f : 25f + 75f * stepping;
            pose.MoveTowards(target, fresh ? 1f : 1f - (float)Math.Exp(-rate * dt));

            // The rest follows something exactly, so it isn't smoothed again.
            Shown.CopyFrom(pose);
            float low = Move == PlayerMove.GetUp ? PlayerPose.GetUpDepth(Through) : Move == PlayerMove.WindUp && !m.Airborne ? PlayerPose.WindUpDepth(Through, moveKg) : Move == PlayerMove.Help ? PlayerPose.HelpDepth(Through) : 0f;
            Shown.Sink(Math.Min(0.3f, m.Dip + low + 0.03f * Math.Min(1f, s.carrying ? s.kg / 250f : 0f)));
            Hands(dt, s);
            HurryArms(dt);
            Shown.Limit();
            fresh = false;
        }

        void Legs(float clock, WalkerMotion m, in WalkerState s)
        {
            if (s.falling || m.Flailing) target.Fall(clock);
            else if (m.Airborne)
            {
                target.Air(m.AirTime, m.Climb, m.Jumped ? m.JumpSize : 1f);
                if (m.Jumped && m.AirShown < PushOffSeconds) target.PushOff(m.JumpSize * (1f - m.AirShown / PushOffSeconds * 0.5f));
            }
            else if (m.Walking) target.Walk(m.Phase, m.Pace, s.carrying ? PlayerPose.Stride(s.kg) : 1f, m.Aside);
            else target.Stand(clock);
            if (m.Step >= 0f) target.StepRound(m.Step, m.Twist < 0f);
        }

        void Body(float dt, float clock, WalkerMotion m, in WalkerState s)
        {
            stumble = Towards(stumble, s.stumbling && !m.Airborne ? 1f : 0f, dt * 8f);
            float fast = m.Airborne || s.carrying ? 0f : Clamp((m.Forward - 5f) / 1.6f, 0f, 1f);
            sprint += (fast - sprint) * (1f - (float)Math.Exp(-8f * dt));
            if (!m.Airborne && !s.falling)
            {
                target.Turn(m.Twist, s.carrying);
                // Into the start of a run and back from the end of one.
                if (!s.inside) target.Lean(12f * sprint + (s.carrying ? 0f : Clamp(m.Surge * 2.5f, -8f, 8f)));
                float brace = Math.Max(m.Skid, m.Glide);
                if (brace > 0.01f) target.Brace(s.carrying ? brace * 0.5f : brace);
            }
            if (s.carrying) target.Carry(s.kg, clock);
            if (m.Slip > 0.01f) target.Wobble(clock, m.Slip * (s.carrying ? 0.6f : 1f));
            if (stumble > 0f) target.Stumble(clock, s.carrying ? stumble * 0.5f : stumble);
        }

        void RunMove(float dt, WalkerMotion m, bool handsFull)
        {
            if (Move == PlayerMove.None) return;
            // They can already walk off after a fall, and then there's no time to be graceful.
            moveTime += dt * (Move == PlayerMove.GetUp && (m.Airborne || m.Pace > 1f) ? 2.5f : 1f);
            if (moveTime >= Seconds(Move) && !Holds(Move)) Move = PlayerMove.None;
            else if (!handsFull || Move == PlayerMove.WindUp || Move == PlayerMove.Mantle) target.Perform(Move, Through, moveKg);
        }

        void Hands(float dt, in WalkerState s)
        {
            // Something that is just there, such as for someone who has only now joined, is simply held.
            grip = s.grip <= 0f ? 0f : s.reaching && !fresh ? Towards(grip, 1f, dt / GripSeconds) : 1f;
            float bend = s.reaching && s.grip > 0f ? Math.Max(LeastStoop, Shown.StoopFor(s.leftHand, s.rightHand, s.inside)) * s.grip : 0f;
            stoop = fresh ? bend : stoop + (bend - stoop) * (1f - (float)Math.Exp(-22f * dt));
            if (stoop > 0.01f) Shown.Stoop(stoop, s.inside);
            float share = grip * Math.Min(1f, s.grip);
            if (share <= 0f) return;
            Shown.Hold(true, s.leftHand, share);
            Shown.Hold(false, s.rightHand, share);
        }

        /// <summary>
        /// Arms take a moment to get anywhere. Close to the shoulder, a hand that moves a little can take a very different arm,
        /// and that mustn't show as a twitch while something is being picked up.
        /// </summary>
        void HurryArms(float dt)
        {
            const float quickest = 1100f; // degrees a second
            for (int i = 0; i < arms.Length; i++)
            {
                int at = (int)PlayerJoint.ArmLPitch + i;
                arms[i] = fresh ? Shown.values[at] : Towards(arms[i], Shown.values[at], quickest * dt);
                Shown.values[at] = arms[i];
            }
        }
        readonly float[] arms = new float[8]; // ArmLPitch to HandR

        static void KeepClear(PlayerPose p)
        {
            float lean = p[PlayerJoint.HipsPitch] + p[PlayerJoint.ChestPitch];
            if (lean > MostLeanInside) p[PlayerJoint.ChestPitch] -= lean - MostLeanInside;
            p[PlayerJoint.HipsRoll] *= 0.5f;
            p[PlayerJoint.ChestRoll] *= 0.5f;
        }

        static float Towards(float from, float to, float step) => from < to ? Math.Min(to, from + step) : Math.Max(to, from - step);
        static float Clamp(float v, float low, float high) => Math.Max(low, Math.Min(high, v));
    }
}
