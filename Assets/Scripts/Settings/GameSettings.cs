using System;
using Downhill.Rules.Run;
using UnityEngine;

namespace Downhill.Settings
{
    /// <summary>This player's own settings and records, saved in PlayerPrefs. The quality preset is in GraphicsQuality.</summary>
    public static class GameSettings
    {
        const string TagsPref = "TeammateTags", DailyPref = "DailyBest";

        public static bool TeammateTags
        {
            get => PlayerPrefs.GetInt(TagsPref, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(TagsPref, value ? 1 : 0);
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
