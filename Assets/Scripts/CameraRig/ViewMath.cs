using System;

namespace Downhill.CameraRig
{
    /// <summary>The sums behind the first person view. Distances are metres and angles degrees. Plain C#, so they are tested.</summary>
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
}
