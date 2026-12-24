using System;

namespace Downhill.CameraRig
{
    /// <summary>The sums behind the first person view and the driving camera. Distances are metres and angles degrees. Plain C#, so they are tested.</summary>
    public static class ViewMath
    {
        /// <summary>From the player model's hips and feet to its eyes, and how far they are in front of its middle.</summary>
        public const float EyesAboveHips = 0.595f, EyesAboveFeet = 1.155f, EyesAhead = 0.125f;
        /// <summary>Small enough for a steering wheel or a held crate not to be cut open.</summary>
        public const float NearClip = 0.05f;
        /// <summary>Fields of view to pick from, top to bottom.</summary>
        public static readonly int[] FieldsOfView = { 55, 60, 65, 70, 75, 80, 90 };
        public const int UsualFieldOfView = 70;

        const float MostTurnInSeat = 120f, MostUpInSeat = 60f, MostDownInSeat = 65f, MostOnFoot = 80f;

        /// <summary>Turns the view of someone in a car. They can look over a shoulder, but not right round and out of the other side.</summary>
        /// <param name="yaw">How far they already look from straight ahead.</param>
        public static float SeatYaw(float yaw, float turn) => Math.Max(-MostTurnInSeat, Math.Min(MostTurnInSeat, Wrap(yaw) + turn));

        /// <summary>Positive looks down.</summary>
        public static float SeatPitch(float pitch) => Math.Max(-MostUpInSeat, Math.Min(MostDownInSeat, pitch));
        public static float FootPitch(float pitch) => Math.Max(-MostOnFoot, Math.Min(MostOnFoot, pitch));

        /// <summary>The same angle between -180 and 180.</summary>
        public static float Wrap(float angle) => angle - 360f * (float)Math.Floor((angle + 180f) / 360f);

        /// <summary>How high over the car the driving camera can be looked round to, and how low, in degrees.</summary>
        const float MostOver = 50f, MostUnder = -10f;
        /// <summary>How much speed widens the view, in degrees, and between which speeds, m/s.</summary>
        const float MostWidening = 8f, WidensFrom = 8f, WidestAt = 30f;

        /// <summary>
        /// The driving camera's angle over the car once its driver has looked up or down. Left alone it can be anywhere,
        /// such as high above a car that is falling, and only looking round is limited.
        /// </summary>
        /// <param name="usual">The angle it would have by itself.</param>
        /// <param name="tip">How far they have moved it, up being positive.</param>
        public static float Elevate(float usual, float tip) => tip > 0f ? Math.Min(usual + tip, Math.Max(usual, MostOver))
            : tip < 0f ? Math.Max(usual + tip, Math.Min(usual, MostUnder)) : usual;

        /// <summary>Keeps how far they have moved it within what Elevate will do, or it would take a while to come back.</summary>
        public static float ChaseTip(float tip, float usual) => Math.Max(MostUnder - usual, Math.Min(MostOver - usual, tip));

        /// <summary>Degrees to add to the field of view at this speed.</summary>
        public static float Widening(float speed) => speed > WidensFrom ? MostWidening * Math.Min(1f, (speed - WidensFrom) / (WidestAt - WidensFrom)) : 0f;

        /// <summary>Moves a value part of the way, faster going up than coming down, or the other way round.</summary>
        public static float Ease(float from, float to, float up, float down, float dt) => from + (to - from) * (1f - (float)Math.Exp(-(to > from ? up : down) * dt));

        /// <summary>How much higher to look from so as to see over what they carry.</summary>
        /// <param name="top">Height of its top above their feet.</param>
        public static float OverLoad(float top) => Math.Max(0f, Math.Min(0.8f, top + 0.12f - EyesAboveFeet));

        /// <summary>The nearest field of view there is to pick, as a place in the list.</summary>
        public static int NearestField(int degrees)
        {
            int best = 0;
            for (int i = 1; i < FieldsOfView.Length; i++)
                if (Math.Abs(FieldsOfView[i] - degrees) < Math.Abs(FieldsOfView[best] - degrees)) best = i;
            return best;
        }
    }

    /// <summary>
    /// Takes the shake out of a height without falling behind on a hill, as it also follows how fast the height
    /// changes. Never further than a set distance from the real one.
    /// </summary>
    public sealed class SteadyHeight
    {
        const float Quickness = 9f, Teleport = 3f;
        float height, speed;
        bool started;

        public void Reset() => started = false;

        public float Tick(float real, float most, float dt)
        {
            if (!started || Math.Abs(real - height) > Teleport)
            {
                (height, speed, started) = (real, 0f, true);
                return height;
            }
            if (dt <= 0f) return height;
            float share = 1f - (float)Math.Exp(-Quickness * dt);
            height += speed * dt;
            float gap = real - height;
            height += gap * share * (2f - share);
            speed += gap * share * share / dt;
            height = Math.Max(real - most, Math.Min(real + most, height));
            return height;
        }
    }

    /// <summary>
    /// How far from the car the driving camera is when something is in the way. It comes in quickly and goes out slowly, after
    /// a moment, so that trees passing behind the car don't make it pump in and out.
    /// </summary>
    public sealed class CameraRoom
    {
        const float InQuickness = 18f, OutSpeed = 5f, OutWait = 0.3f;
        float room, wait;
        bool fresh = true;

        /// <summary>Something is in the way, or was a moment ago.</summary>
        public bool Blocked { get; private set; }

        /// <summary>The view starts somewhere new, so it is as near as it has to be at once.</summary>
        public void Reset() => (Blocked, fresh) = (false, true);

        /// <param name="wanted">How far away it would be with nothing in the way.</param>
        /// <param name="free">How far there is room for. The same or more if nothing is.</param>
        public float Tick(float wanted, float free, float dt)
        {
            bool first = fresh;
            fresh = false;
            if (!Blocked)
            {
                if (free >= wanted) return wanted;
                Blocked = true;
                room = first ? free : wanted;
                if (first) wait = OutWait;
            }
            if (free < room)
            {
                room += (free - room) * (1f - (float)Math.Exp(-InQuickness * dt));
                wait = OutWait;
            }
            else if (wait > 0f) wait -= dt;
            else room = Math.Min(free, room + OutSpeed * dt);
            if (room < wanted) return room;
            Blocked = false;
            return wanted;
        }
    }

    /// <summary>
    /// Tells being put somewhere else, by the host, from having got there: it is further than could have been travelled.
    /// Driving fast, falling, a slow frame and catching up after a lost connection are all travelling.
    /// </summary>
    public sealed class JumpWatch
    {
        /// <summary>Always allowed, metres, for shoves and small corrections. A shorter move isn't worth a cut.</summary>
        public const float Slack = 4f;
        /// <summary>This far is a jump whatever the speed.</summary>
        public const float Always = 50f;
        const float SpeedShare = 1.5f, Spare = 20f; // how much faster than before it may be, times and m/s
        const float Still = 0.3f; // m/s
        const float LongestSilence = 1f; // seconds without moving before it has really stopped

        float speed, silent;

        public void Reset() => speed = silent = 0f;

        /// <param name="moved">Since the last frame, metres.</param>
        /// <param name="dt">Real seconds since then.</param>
        public bool Tick(float moved, float dt)
        {
            dt = Math.Max(dt, 1e-4f);
            // With no news of a moving car it stands still, and then makes up for all of that time.
            if (moved > Always || moved > Slack + speed * SpeedShare * (dt + silent) + Spare * dt) { Reset(); return true; }
            if (moved < Still * dt)
            {
                silent += dt;
                if (silent > LongestSilence) Reset();
                return false;
            }
            speed += (moved / (dt + silent) - speed) * (1f - (float)Math.Exp(-10f * (dt + silent)));
            silent = 0f;
            return false;
        }
    }
}
