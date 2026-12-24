using System;
using Downhill.CameraRig;
using Downhill.Controls;
using Downhill.Rules.Run;
using UnityEngine;

namespace Downhill.Settings
{
    /// <summary>This player's own settings and records, saved in PlayerPrefs. The quality preset is in GraphicsQuality.</summary>
    public static class GameSettings
    {
        const string TagsPref = "TeammateTags", DailyPref = "DailyBest", ViewPref = "FirstPerson", FieldPref = "FirstPersonField";
        const string MousePref = "MouseSensitivity", StickPref = "StickSensitivity", MouseYPref = "InvertMouseY", StickYPref = "InvertStickY";
        const string ThirdFovPref = "ThirdPersonFov", RecentrePref = "RecentreDelay", SpeedFovPref = "FovWidensWithSpeed";
        const string MphPref = "SpeedInMph", TextPref = "TextScale", RoutePref = "RouteStrip", SprintPref = "SprintMode", CalloutsPref = "Callouts";
        const string HintsPref = "Hints", HintsSeenPref = "HintsSeen";

        /// <summary>For Check Everything: the settings that are numbers, whether they are saved as whole ones, and what is made of them.</summary>
        public static readonly (string key, bool whole, Func<float> used)[] Numbers =
        {
            (MousePref, false, () => MouseSensitivity), (StickPref, false, () => StickSensitivity), (RecentrePref, false, () => RecentreDelay), (TextPref, false, () => TextScale),
            (ThirdFovPref, true, () => ThirdPersonFov), (FieldPref, true, () => FirstPersonField),
            (SprintPref, true, () => (int)SprintMode),
            (CalloutsPref, true, () => (int)Callouts),
        };

        /// <summary>How fast the mouse looks round, times the usual.</summary>
        public static float MouseSensitivity
        {
            get => SettingsRules.Sensitivity(PlayerPrefs.GetFloat(MousePref, 1f));
            set => Put(MousePref, SettingsRules.Sensitivity(value));
        }

        /// <summary>The same for the right stick.</summary>
        public static float StickSensitivity
        {
            get => SettingsRules.Sensitivity(PlayerPrefs.GetFloat(StickPref, 1f));
            set => Put(StickPref, SettingsRules.Sensitivity(value));
        }

        public static bool InvertMouseY
        {
            get => PlayerPrefs.GetInt(MouseYPref, 0) == 1;
            set => Put(MouseYPref, value);
        }

        public static bool InvertStickY
        {
            get => PlayerPrefs.GetInt(StickYPref, 0) == 1;
            set => Put(StickYPref, value);
        }

        /// <summary>Field of view from behind, in degrees from top to bottom. The scenes' cameras are made with the usual one.</summary>
        public static int ThirdPersonFov
        {
            get => SettingsRules.ThirdPersonFov(PlayerPrefs.GetInt(ThirdFovPref, SettingsRules.UsualThirdPersonFov));
            set => Put(ThirdFovPref, SettingsRules.ThirdPersonFov(value));
        }

        /// <summary>Seconds without looking round before the view swings back. 0 is off. One of SettingsRules.RecentreDelays.</summary>
        public static float RecentreDelay
        {
            get => SettingsRules.RecentreDelay(PlayerPrefs.GetFloat(RecentrePref, SettingsRules.UsualRecentreDelay));
            set => Put(RecentrePref, SettingsRules.RecentreDelay(value));
        }

        /// <summary>Off unless picked, as it has always been, until it is decided how the camera should look.</summary>
        public static bool FovWidensWithSpeed
        {
            get => PlayerPrefs.GetInt(SpeedFovPref, 0) == 1;
            set => Put(SpeedFovPref, value);
        }

        /// <summary>How the sprint button works on foot.</summary>
        public static SprintMode SprintMode
        {
            get
            {
                int saved = PlayerPrefs.GetInt(SprintPref, 0);
                return saved == (int)SprintMode.Hold || saved == (int)SprintMode.Toggle ? (SprintMode)saved : SprintMode.Usual;
            }
            set => Put(SprintPref, (int)value);
        }

        public static bool SpeedInMph
        {
            get => PlayerPrefs.GetInt(MphPref, 0) == 1;
            set => Put(MphPref, value);
        }

        /// <summary>How much bigger than usual the menus and their text are. One of SettingsRules.TextScales.</summary>
        public static float TextScale
        {
            get => SettingsRules.TextScale(PlayerPrefs.GetFloat(TextPref, 1f));
            set => Put(TextPref, SettingsRules.TextScale(value));
        }

        static void Put(string key, float value)
        {
            PlayerPrefs.SetFloat(key, value);
            PlayerPrefs.Save();
        }

        static void Put(string key, int value)
        {
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
        }

        static void Put(string key, bool value) => Put(key, value ? 1 : 0);

        public static bool TeammateTags
        {
            get => PlayerPrefs.GetInt(TagsPref, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(TagsPref, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>The bar down the side with the camps, the storm and the crew.</summary>
        public static bool RouteStrip
        {
            get => PlayerPrefs.GetInt(RoutePref, 1) == 1;
            set => Put(RoutePref, value);
        }

        /// <summary>Whether this player sees and hears the crew's pings and quick chat, and can use their own.</summary>
        public static CalloutMode Callouts
        {
            get => SettingsRules.Callouts(PlayerPrefs.GetInt(CalloutsPref, 0));
            set => Put(CalloutsPref, (int)SettingsRules.Callouts((int)value));
        }

        /// <summary>Advice the first time something matters. See Menus.Hints.</summary>
        public static bool Hints
        {
            get => PlayerPrefs.GetInt(HintsPref, 1) == 1;
            set => Put(HintsPref, value);
        }

        /// <summary>The ones already seen, as HintRules writes them.</summary>
        public static string HintsSeen
        {
            get => PlayerPrefs.GetString(HintsSeenPref, "");
            set
            {
                PlayerPrefs.SetString(HintsSeenPref, value);
                PlayerPrefs.Save();
            }
        }

        /// <summary>See through their own eyes, rather than from behind.</summary>
        public static bool FirstPerson
        {
            get => PlayerPrefs.GetInt(ViewPref, 0) == 1;
            set
            {
                PlayerPrefs.SetInt(ViewPref, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>Field of view in first person, in degrees from top to bottom. One of ViewMath.FieldsOfView.</summary>
        public static int FirstPersonField
        {
            get => ViewMath.FieldsOfView[ViewMath.NearestField(PlayerPrefs.GetInt(FieldPref, ViewMath.UsualFieldOfView))];
            set
            {
                PlayerPrefs.SetInt(FieldPref, value);
                PlayerPrefs.Save();
            }
        }

        public static DailyBest DailyRecord => DailyBest.Read(PlayerPrefs.GetString(DailyPref));

        public static void RecordDaily(int date, int takings)
        {
            var record = DailyRecord;
            if (!record.Offer(date, takings)) return;
            PlayerPrefs.SetString(DailyPref, record.Write());
            PlayerPrefs.Save();
        }
    }
}
