using System;

namespace Downhill.Animation
{
    /// <summary>What someone on foot did since the last frame, as far as any machine can see. Metres, degrees and seconds.</summary>
    public struct MotionSample
    {
        public float dt;
        /// <summary>How far they moved, seen from what they stand on, in the directions they face.</summary>
        public float right, up, forward;
        /// <summary>How far they turned, to the right.</summary>
        public float turned;
        /// <summary>From their feet down to the ground. Infinity for nothing in sight.</summary>
        public float gap;
        /// <summary>The ground below is too steep to stand on.</summary>
        public bool steep;
        /// <summary>They stand on something that moves, and the two may not quite keep up with each other online.</summary>
        public bool shaky;
        public bool ice;
        /// <summary>They are pulling themselves up on to something, which is neither a jump nor a landing.</summary>
        public bool climbing;
        public bool carrying;
        /// <summary>What they carry, kg.</summary>
        public float kg;
        /// <summary>Of the knock they can take with empty arms, from CarryHandling. Less makes the same landing look harder.</summary>
        public float balance;
    }

    /// <summary>
    /// Works out what someone on foot is doing from how they move: jumping, falling, landing, stepping sideways, turning on the
    /// spot, skidding. Every machine does this for everyone, so nothing is synced. The movement of other people's players
    /// comes over the network, late and in uneven steps, so small corrections must not look like any of these. Heights and
    /// speeds are therefore taken from how far someone has gone rather than from how fast one frame was. Plain C#, so it is tested.
    /// <para>The numbers are placeholders, never seen in play.</para>
    /// </summary>
    public sealed class WalkerMotion
    {
        const float Gravity = 9.81f;
        const float Touching = 0.06f, LeftGround = 0.1f, OverEdge = 0.3f; // gaps under the feet, metres
        const float JumpAfter = 0.04f, FallAfter = 0.12f;                 // seconds off the ground before it counts
        const float Teleport = 3f, TooFast = 20f;                         // metres in a frame, and m/s along the ground
        const float SetsOff = 0.08f;                                      // metres before someone standing is walking
        const float LateTwist = 35f, RestTwist = 12f, RestTime = 0.5f;    // degrees the body turns before the feet follow
        const float SkidFrom = 3.2f;                                      // m/s
        /// <summary>How long a step round takes, and a skid at the most.</summary>
        public const float TurnSeconds = 0.28f, SkidSeconds = 0.35f;
        /// <summary>Falling for this long, and past where they jumped from, is a long way down.</summary>
        public const float FlailAfter = 0.9f;

        /// <summary>Smoothed, m/s, along the ground.</summary>
        public float Forward { get; private set; }
        public float Right { get; private set; }
        public float Pace { get; private set; }
        /// <summary>Smoothed, m/s, up from the ground they left or stand on.</summary>
        public float Climb { get; private set; }

        public bool Walking { get; private set; }
        /// <summary>Of the walk cycle, 0 to 1.</summary>
        public float Phase { get; private set; }
        /// <summary>Which way the feet go, in degrees to the right of the way the hips point.</summary>
        public float Aside { get; private set; }
        /// <summary>How far the hips are turned to the right of the way the walker faces, in degrees.</summary>
        public float Twist { get; private set; }
        /// <summary>How far through a step round on the spot, 0 to 1. Below 0 if they aren't taking one.</summary>
        public float Step { get; private set; } = -1f;

        public bool Airborne { get; private set; }
        /// <summary>Since they left the ground, seconds.</summary>
        public float AirTime { get; private set; }
        /// <summary>Since it showed, seconds. A little less than AirTime.</summary>
        public float AirShown { get; private set; }
        /// <summary>They left the ground upwards, rather than over an edge.</summary>
        public bool Jumped { get; private set; }
        /// <summary>From 0.3 for a hop with a piano to 1.</summary>
        public float JumpSize { get; private set; }
        public bool Flailing => Airborne && AirTime > FlailAfter && risen < -0.3f;

        /// <summary>How many jumps and landings there have been, for anything else that has to agree with the pose, such as sounds.</summary>
        public int Jumps { get; private set; }
        public int Landings { get; private set; }
        /// <summary>How fast they came down the last time, m/s. Not made worse by what they carry.</summary>
        public float LandedAt { get; private set; }
        /// <summary>How fast they would land now, m/s. Still there once a fall has knocked them over, until they are back on their feet.</summary>
        public float FallSpeed => Airborne ? (float)Math.Sqrt(2f * Gravity * Math.Max(0f, peak - risen)) : 0f;

        /// <summary>How far the knees give after a landing, metres, and for how long.</summary>
        public float DipDepth { get; private set; }
        public float DipSeconds { get; private set; }
        float dipTime;
        /// <summary>How far down they are now from a landing, metres.</summary>
        public float Dip => DipDepth * Bounce(dipTime / Math.Max(0.01f, DipSeconds));

        /// <summary>0 to 1.</summary>
        public float Skid => skidSize * Bounce(skidTime / SkidSeconds);
        /// <summary>Losing their footing, on ice or on ground that is too steep. 0 to 1.</summary>
        public float Slip { get; private set; }
        /// <summary>Sliding along without walking, 0 to 1.</summary>
        public float Glide { get; private set; }
        /// <summary>How hard they get going or slow down, m/s, roughly.</summary>
        public float Surge => Clamp(Forward - slowForward, -4f, 4f);

        float offTime, risen, peak, biggest, groundClimb, wanderRight, wanderForward, slowForward, still, brisk, slowFor, skidTime = 1f, skidSize;
        bool backwards, fresh = true;
        float climbed = float.PositiveInfinity; // seconds since they stopped climbing, until their feet are down
        const float ClimbLinger = 0.4f; // over the network the movement comes a little later than the news of the climb
        Median rightNow, forwardNow, upNow;

        /// <summary>They are somewhere else or have just been doing something else. What came before must not show.</summary>
        public void Reset()
        {
            Forward = Right = Pace = Climb = Aside = Twist = AirTime = AirShown = JumpSize = 0f;
            DipDepth = DipSeconds = dipTime = Slip = Glide = 0f;
            Step = -1f;
            Walking = Airborne = Jumped = backwards = false;
            offTime = risen = peak = biggest = groundClimb = wanderRight = wanderForward = slowForward = still = brisk = slowFor = skidSize = 0f;
            skidTime = 1f;
            rightNow = forwardNow = upNow = default;
            fresh = true;
            climbed = float.PositiveInfinity;
        }

        public void Tick(in MotionSample s)
        {
            float dt = s.dt;
            if (dt <= 0f) return;
            if (s.right * s.right + s.up * s.up + s.forward * s.forward > Teleport * Teleport) Reset();
            if (fresh)
            {
                fresh = false;
                // Already in the air when first seen. How they got there is anyone's guess, so only the fall shows.
                if (s.gap > OverEdge && !s.steep) { Airborne = true; AirTime = AirShown = 0.3f; }
                return;
            }

            float right = rightNow.Next(s.right / dt), forward = forwardNow.Next(s.forward / dt), up = upNow.Next(s.up / dt);
            float share = 1f - (float)Math.Exp(-12f * dt), raw = Length(right, forward);
            if (raw <= TooFast)
            {
                Right += (right - Right) * share;
                Forward += (forward - Forward) * share;
                slowForward += (forward - slowForward) * (1f - (float)Math.Exp(-4f * dt));
            }
            Climb += (up - Climb) * (1f - (float)Math.Exp(-20f * dt));
            Pace = Length(Right, Forward);

            dipTime += dt;
            skidTime += dt;
            if (Climbing(s)) return;
            LeaveOrLand(s);
            Walk(s);
            Turn(s);
            Slide(s, raw);
        }

        /// <summary>Whatever goes on until they are up there doesn't count. If they fall off instead, that begins afterwards.</summary>
        bool Climbing(in MotionSample s)
        {
            if (s.climbing) climbed = 0f;
            else if (climbed < ClimbLinger && s.gap > Touching) climbed += s.dt;
            else climbed = float.PositiveInfinity;
            if (climbed > ClimbLinger) return false;
            Airborne = Jumped = Walking = false;
            offTime = risen = peak = biggest = groundClimb = AirTime = AirShown = wanderRight = wanderForward = brisk = slowFor = 0f;
            Aside = Slip = Glide = 0f;
            Twist *= (float)Math.Exp(-6f * s.dt);
            Step = -1f;
            return true;
        }

        void LeaveOrLand(in MotionSample s)
        {
            bool touching = s.gap <= (s.shaky ? 2f * Touching : Touching);
            if (Airborne)
            {
                AirTime += s.dt;
                AirShown += s.dt;
                risen += s.up;
                peak = Math.Max(peak, risen);
                if (touching) Land(s.balance);
                return;
            }
            if (touching)
            {
                offTime = risen = biggest = 0f;
                groundClimb += (Climb - groundClimb) * (1f - (float)Math.Exp(-10f * s.dt));
                return;
            }
            offTime += s.dt;
            risen += s.up;
            biggest = Math.Max(biggest, s.up);
            // Going up faster than the ground did, as running over the top of a rise isn't a jump. And over more than one
            // frame, as being put a little higher isn't either.
            bool jumped = biggest < 0.8f * risen && s.gap > (s.shaky ? 2f * LeftGround : LeftGround) && offTime >= JumpAfter && risen / offTime - groundClimb > 0.5f;
            if (!jumped && (s.gap <= OverEdge || offTime < FallAfter)) return;
            Airborne = true;
            Jumped = jumped;
            if (jumped) Jumps++;
            JumpSize = Clamp(risen / offTime / 3.4f, 0.3f, 1f);
            AirTime = offTime;
            AirShown = 0f;
            peak = Math.Max(0f, risen);
            Step = -1f;
        }

        void Land(float balance)
        {
            // From how far they fell, because a late message can make the last few frames any speed at all.
            float speed = FallSpeed;
            // Falling that far takes a while. If it didn't, they were put there.
            if (AirTime < 0.6f * speed / Gravity) speed = 0f;
            else
            {
                Landings++;
                LandedAt = speed;
            }
            Airborne = Jumped = false;
            offTime = risen = peak = AirTime = AirShown = groundClimb = 0f;
            Landing(speed / Math.Max(0.2f, balance <= 0f ? 1f : balance), out float depth, out float seconds);
            if (depth < 0.004f) return;
            (DipDepth, DipSeconds, dipTime) = (depth, seconds, 0f);
        }

        /// <summary>How far the knees give after coming down at this speed, and for how long.</summary>
        public static void Landing(float speed, out float depth, out float seconds)
        {
            float hard = Clamp((speed - 3.5f) / 3.5f, 0f, 1f);
            depth = speed < 3.5f ? 0.05f * Clamp((speed - 1.5f) / 2f, 0f, 1f) : 0.05f + 0.2f * hard;
            seconds = 0.15f + 0.2f * hard;
        }

        void Walk(in MotionSample s)
        {
            if (Airborne) { Walking = false; wanderRight = wanderForward = 0f; return; }
            if (!Walking)
            {
                // Being put right by a few centimetres isn't a step.
                float fade = (float)Math.Exp(-2f * s.dt);
                wanderRight = (wanderRight + s.right) * fade;
                wanderForward = (wanderForward + s.forward) * fade;
                if (Pace > 0.15f && Length(wanderRight, wanderForward) > SetsOff) Walking = true;
            }
            else if (Pace < 0.15f) { Walking = false; wanderRight = wanderForward = 0f; }
            if (!Walking) return;

            if (Pace > 0.3f)
            {
                float way = (float)(Math.Atan2(Right, Forward) * 180 / Math.PI);
                backwards = Math.Abs(way) > (backwards ? 85f : 110f);
                if (backwards) way -= way > 0f ? 180f : -180f; // they step back with their hips the other way round
                // The chest has to stay with the load, and can't turn as far.
                float most = s.carrying ? 45f : PlayerBody.MostTwist, wanted = Clamp(way, -most, most);
                Twist += (wanted - Twist) * (1f - (float)Math.Exp(-12f * s.dt));
                Aside = Clamp(way - Twist, -90f, 90f);
            }
            float next = Phase + PlayerPose.StepRate(Pace, PlayerPose.Stride(s.kg)) * (backwards ? -s.dt : s.dt);
            Phase = next - (float)Math.Floor(next);
        }

        /// <summary>Standing, the feet stay where they are until the body has turned too far for that. Then they step round.</summary>
        void Turn(in MotionSample s)
        {
            if (Walking || Airborne)
            {
                Step = -1f;
                still = 0f;
                if (Airborne) Twist *= (float)Math.Exp(-6f * s.dt);
                return;
            }
            Aside = 0f;
            Twist = Clamp(Twist - s.turned, -45f, 45f);
            still = Math.Abs(s.turned) > 30f * s.dt ? 0f : still + s.dt;
            if (Step < 0f && (Math.Abs(Twist) > LateTwist || Math.Abs(Twist) > RestTwist && still > RestTime)) Step = 0f;
            if (Step < 0f) return;
            float left = Math.Max(s.dt, (1f - Step) * TurnSeconds);
            Twist -= Twist * Math.Min(1f, s.dt / left);
            Step += s.dt / TurnSeconds;
            if (Step >= 1f) Step = -1f;
        }

        void Slide(in MotionSample s, float raw)
        {
            // Stopping dead after a run. With no news of them they also seem to, so it has to last a moment.
            brisk = Math.Max(raw <= TooFast ? Math.Min(raw, Pace + 1f) : 0f, brisk - 6f * s.dt);
            slowFor = raw < 0.35f * brisk ? slowFor + s.dt : 0f;
            if (Airborne) brisk = slowFor = 0f;
            else if (brisk > SkidFrom && slowFor >= 0.05f && !s.ice)
            {
                skidSize = Clamp((brisk - 2f) / 4f, 0.3f, 1f);
                skidTime = brisk = slowFor = 0f;
            }
            if (Airborne || raw > 1.5f && skidTime > 0.1f) skidSize *= (float)Math.Exp(-15f * s.dt); // off again

            float slip = Airborne ? 0f : s.steep ? 1f : s.ice ? Clamp((Pace - 0.3f) / 2.5f, 0f, 1f) : 0f;
            // On ice, slowing down is what sliding looks like.
            float slowing = Pace > 0.4f ? (Length(0f, slowForward) - Math.Abs(Forward)) : 0f;
            float glide = Airborne ? 0f : s.steep ? 1f : s.ice ? Clamp((slowing - 0.2f) / 0.4f, 0f, 1f) : 0f;
            float share = 1f - (float)Math.Exp(-8f * s.dt);
            Slip += (slip - Slip) * share;
            Glide += (glide - Glide) * share;
        }

        /// <summary>Quickly there and more slowly back.</summary>
        public static float Bounce(float t) => t <= 0f || t >= 1f ? 0f : t < 0.3f ? Smooth(t / 0.3f) : 1f - Smooth((t - 0.3f) / 0.7f);

        static float Smooth(float t) => t * t * (3f - 2f * t);
        static float Length(float a, float b) => (float)Math.Sqrt(a * a + b * b);
        static float Clamp(float v, float low, float high) => Math.Max(low, Math.Min(high, v));

        /// <summary>The middle one of the last three, so that one odd frame counts for nothing.</summary>
        struct Median
        {
            float a, b;
            public float Next(float c)
            {
                float middle = Math.Max(Math.Min(a, b), Math.Min(Math.Max(a, b), c));
                (a, b) = (b, c);
                return middle;
            }
        }
    }
}
