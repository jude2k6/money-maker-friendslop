using System;
using Downhill.Rules.Mountain;

namespace Downhill.Sound
{
    /// <summary>What feet sound like: which sound, how loud and how deep. Kept low, as people talk while they walk. Free of Unity, so it is tested. Placeholders, never listened to.</summary>
    public static class FootNoise
    {
        /// <summary>Where each can't be heard any more, metres.</summary>
        public const float StepFar = 25f, LandFar = 40f;
        /// <summary>The loudest a step and a landing can be. A knock on a car goes up to 1.</summary>
        public const float MostStep = 0.2f, MostLanding = 0.5f;
        /// <summary>Coming down slower than this makes no thud, m/s. A hop with a piano is just above it, and a rough patch of ground below.</summary>
        public const float LeastLanding = 1.4f;

        /// <param name="hard">A car, a rock or anything else that isn't the ground itself.</param>
        /// <param name="surface">Null off the mountain, which is a dirt slope.</param>
        public static SoundId Step(Surface? surface, bool hard, bool icy)
        {
            if (hard) return SoundId.StepHard;
            if (surface == null) return SoundId.StepDirt;
            if (icy) return SoundId.StepIce;
            switch (surface.Value)
            {
                case Surface.Grass:
                case Surface.Trees: return SoundId.StepGrass;
                case Surface.Scree: return SoundId.StepScree;
                case Surface.Cliff: return SoundId.StepHard;
                default: return SoundId.StepDirt;
            }
        }

        /// <param name="pace">Metres a second.</param>
        public static float StepLoudness(float pace, float kg) => Math.Min(MostStep, (0.05f + 0.012f * Clamp(pace, 0f, 8f)) * Heavier(kg));

        /// <param name="speed">How fast they came down, m/s.</param>
        public static float LandLoudness(float speed, float kg) => Math.Min(MostLanding, 0.055f * Clamp(speed, 0f, 20f) * Heavier(kg));

        /// <summary>1 with empty arms, and deeper the more they carry.</summary>
        public static float Pitch(float kg) => 1f - 0.3f * Load(kg);

        static float Heavier(float kg) => 1f + 0.5f * Load(kg);
        static float Load(float kg) => kg > 0f ? kg / (kg + 120f) : 0f;
        static float Clamp(float v, float least, float most) => v > least ? Math.Min(v, most) : least; // NaN too
    }
}
