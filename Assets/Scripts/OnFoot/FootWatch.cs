using System;

namespace Downhill.OnFoot
{
    /// <summary>What somebody's feet have just done.</summary>
    public struct FootNews
    {
        public bool stepped, jumped, landed;
        /// <summary>How fast they came down, m/s. 0 unless they landed.</summary>
        public float landedAt;
    }

    /// <summary>
    /// Works out steps, jumps and landings from nothing but where somebody is and how far it is to the ground, so it gives the
    /// same answer on the host and on a client that is only shown where they are. Being moved by a late
    /// correction doesn't count as a fall: a fall has to take as long as falling does.
    /// Free of Unity, so it is tested. Tick it once a frame. Placeholder numbers, never playtested.
    /// </summary>
    public sealed class FootWatch
    {
        /// <summary>Further from the ground than this is off it, metres. A moving car's roof isn't where it was when they were last placed on it.</summary>
        public const float Off = 0.08f, OffMoving = 0.3f;
        /// <summary>A shorter fall than this makes no sound of its own, metres and seconds.</summary>
        public const float LeastFall = 0.15f, LeastAir = 0.12f;
        const float FallShare = 0.6f; // of the time that a fall takes, for one to be believed
        const float JumpDecided = 0.045f; // seconds off the ground
        const float Touching = 0.045f, LongestLift = 0.1f; // metres and seconds: a jump gets from touching the ground to well off it in no time
        const float SlowestJump = 0.9f, FastestJump = 6.5f; // m/s. With a piano it is about 1.8, and faster is being thrown
        const float StepPace = 0.5f, QuietAfterLanding = 0.15f;
        const float Fastest = 60f, Slack = 1f; // m/s and metres. Beyond it they were put somewhere else
        const float NearGround = 1f; // knocked down lower than this, it was the landing that did it
        const float Gravity = 9.81f;

        bool placed, settled, undecided;
        float x, y, z, climb, leftFrom, sinceTouch, apex, highest, gapNow, sinceLanding;
        int foot;

        /// <summary>Off the ground, whether by jumping, falling or being thrown.</summary>
        public bool Airborne { get; private set; }
        /// <summary>They jumped, rather than fell, and haven't landed yet.</summary>
        public bool Jumping { get; private set; }
        /// <summary>Seconds since they left the ground. 0 on it.</summary>
        public float AirTime { get; private set; }

        /// <summary>Starts again, without any news until they have stood on something.</summary>
        public void Reset()
        {
            placed = settled = false;
            Ground();
        }

        void Ground()
        {
            Airborne = Jumping = undecided = false;
            AirTime = 0f;
        }

        /// <param name="gap">From their feet down to the ground, metres. Infinity if there is none.</param>
        /// <param name="moving">What is under them can move, so heights are measured from it.</param>
        /// <param name="phase">Through the walk, 0 to 1, as PlayerPose.Walk has it: a foot lands at 0 and at a half.</param>
        /// <param name="pace">Metres a second, over whatever they stand on.</param>
        public FootNews Tick(float dt, float atX, float atY, float atZ, float gap, bool moving, float phase, float pace)
        {
            var news = new FootNews();
            if (!(dt > 0f)) return news;
            float dx = atX - x, dy = atY - y, dz = atZ - z, most = Fastest * dt + Slack;
            if (!placed || !(dx * dx + dy * dy + dz * dz < most * most))
            {
                Reset();
                dy = 0f;
                climb = 0f;
            }
            (x, y, z, placed) = (atX, atY, atZ, true);
            int now = phase - (float)Math.Floor(phase) < 0.5f ? 0 : 1;
            bool swapped = now != foot;
            foot = now;
            sinceLanding += dt;
            sinceTouch += dt;
            gapNow = gap;

            if (gap <= (moving ? OffMoving : Off))
            {
                if (Airborne && settled) Land(moving, ref news);
                Ground();
                settled = true;
                if (moving || gap <= Touching)
                {
                    climb += (dy / dt - climb) * (1f - (float)Math.Exp(-dt / 0.15f));
                    (leftFrom, sinceTouch) = (y, 0f);
                }
                if (swapped && pace > StepPace && sinceLanding > QuietAfterLanding) news.stepped = true;
                return news;
            }
            if (!settled) return news;

            if (!Airborne)
            {
                Airborne = true;
                undecided = sinceTouch - dt < LongestLift;
                apex = y;
                highest = 0f;
            }
            AirTime += dt;
            apex = Math.Max(apex, y);
            if (!float.IsInfinity(gap)) highest = Math.Max(highest, gap);
            if (undecided && AirTime >= JumpDecided)
            {
                undecided = false;
                // How fast they must have gone up, over and above the hill they were running up.
                float up = (y - leftFrom) / sinceTouch - climb + Gravity * sinceTouch / 2f;
                news.jumped = Jumping = up > SlowestJump && up < FastestJump && y > leftFrom;
            }
            return news;
        }

        /// <summary>They have gone limp, so their feet are done. Hitting the ground that hard is what usually does it, and still makes a landing.</summary>
        public FootNews GoLimp()
        {
            var news = new FootNews();
            if (Airborne && settled && gapNow < NearGround) Land(false, ref news);
            Reset();
            return news;
        }

        void Land(bool moving, ref FootNews news)
        {
            float fell = moving ? highest : apex - y;
            if (!(fell >= LeastFall) || AirTime < LeastAir || AirTime < FallShare * (float)Math.Sqrt(2f * fell / Gravity)) return;
            news.landed = true;
            news.landedAt = (float)Math.Sqrt(2f * Gravity * fell);
            sinceLanding = 0f;
        }
    }
}
