using System;
using System.Globalization;

namespace Downhill.Settings
{
    /// <summary>What this player gets of the crew's pings and quick chat. The numbers are saved, so they don't change.</summary>
    public enum CalloutMode { On, NoSound, Off }

    /// <summary>
    /// What the player's settings may be, and the sums that go with them. Anything read from a file goes through
    /// here, as someone may have typed it. Placeholder numbers. Free of Unity, so tested.
    /// </summary>
    public static class SettingsRules
    {
        public const float LeastSensitivity = 0.25f, MostSensitivity = 3f, SensitivityStep = 0.25f;
        public const int LeastThirdPersonFov = 55, MostThirdPersonFov = 90, UsualThirdPersonFov = 65, FovStep = 5;
        public const float UsualRecentreDelay = 3f, VolumeStep = 0.1f;

        /// <summary>Seconds without looking round before the view swings back. 0 never does.</summary>
        public static readonly float[] RecentreDelays = { 0f, 1.5f, 3f, 6f };
        public static readonly float[] TextScales = { 1f, 1.25f, 1.5f };
        /// <summary>How loud an open mic has to hear something before it is sent.</summary>
        public static readonly float[] Thresholds = { 0.002f, 0.005f, 0.01f, 0.02f, 0.03f, 0.05f, 0.08f, 0.12f, 0.2f };

        /// <param name="usual">For something that is not a number at all.</param>
        public static float Clamp(float value, float least, float most, float usual) =>
            float.IsNaN(value) ? usual : Math.Max(least, Math.Min(most, value));

        public static float Sensitivity(float value) => Clamp(value, LeastSensitivity, MostSensitivity, 1f);
        public static int ThirdPersonFov(int degrees) => Math.Max(LeastThirdPersonFov, Math.Min(MostThirdPersonFov, degrees));
        public static float Volume(float value, float usual) => Clamp(value, 0f, 1f, usual);

        /// <summary>The next step up or down, on a grid that starts at 0.</summary>
        public static float Step(float value, int by, float step, float least, float most) =>
            Clamp((float)Math.Round(((float)Math.Round(value / step) + by) * step, 3), least, most, least);

        /// <summary>The place in the list of the nearest choice. For something that is not a number, of the usual one.</summary>
        public static int Nearest(float[] choices, float value, float usual)
        {
            if (float.IsNaN(value)) value = usual;
            int best = 0;
            for (int i = 1; i < choices.Length; i++)
                if (Math.Abs(choices[i] - value) < Math.Abs(choices[best] - value)) best = i;
            return best;
        }

        public static float RecentreDelay(float seconds) => RecentreDelays[Nearest(RecentreDelays, seconds, UsualRecentreDelay)];
        public static float TextScale(float scale) => TextScales[Nearest(TextScales, scale, 1f)];

        /// <summary>For a saved number, which may be anything.</summary>
        public static CalloutMode Callouts(int saved) => saved == (int)CalloutMode.NoSound || saved == (int)CalloutMode.Off ? (CalloutMode)saved : CalloutMode.On;

        /// <summary>Whether it is time for a view to swing back.</summary>
        /// <param name="sinceLook">Seconds since they last looked round.</param>
        public static bool Recentres(float delay, float sinceLook) => delay > 0f && sinceLook >= delay;

        /// <summary>A speed in words, such as "72 km/h" or "45 mph".</summary>
        public static string Speed(float metresPerSecond, bool mph) => SpeedNumber(metresPerSecond, mph) + " " + SpeedUnit(mph);

        public static string SpeedUnit(bool mph) => mph ? "mph" : "km/h";

        /// <summary>Only the number of it. Never negative.</summary>
        public static string SpeedNumber(float metresPerSecond, bool mph)
        {
            float shown = Math.Abs(metresPerSecond) * (mph ? 2.236936f : 3.6f);
            return float.IsNaN(shown) ? "0" : Math.Round(shown).ToString("0", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// How much the prompts in the world are magnified. Sizes are for 1080 lines, and unlike the menus they are never
        /// made smaller than three quarters of that.
        /// </summary>
        public static float PromptScale(float screenHeight, float textScale) => Math.Max(0.75f, screenHeight / 1080f) * TextScale(textScale);

        /// <summary>
        /// How much the menus are magnified. Sizes are for 1080 lines. Bigger text makes everything bigger with it,
        /// but not so big that a menu no longer fits across the screen.
        /// </summary>
        public static float UiScale(float screenWidth, float screenHeight, float textScale)
        {
            const float Smallest = 0.6f, LeastAcross = 1060f; // any smaller can't be read; the widest menu is 1040
            float usual = Math.Max(Smallest, screenHeight / 1080f);
            return Math.Max(usual, Math.Min(usual * TextScale(textScale), screenWidth / LeastAcross));
        }

        /// <summary>How full a microphone's level bar is, from 0 to 1, for a peak sample. Quiet sounds get the most room.</summary>
        public static float Meter(float peak) => (float)Math.Sqrt(Clamp(peak / 0.5f, 0f, 1f, 0f));
    }
}
