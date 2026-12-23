using System;
using Downhill.CameraRig;
using Downhill.Rules.Run;
using UnityEngine;

namespace Downhill.Settings
{
    /// <summary>This player's own settings and records, saved in PlayerPrefs. The quality preset is in GraphicsQuality.</summary>
    public static class GameSettings
    {
        const string TagsPref = "TeammateTags", DailyPref = "DailyBest", ViewPref = "FirstPerson", FieldPref = "FirstPersonField";

        public static bool TeammateTags
        {
            get => PlayerPrefs.GetInt(TagsPref, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(TagsPref, value ? 1 : 0);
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
