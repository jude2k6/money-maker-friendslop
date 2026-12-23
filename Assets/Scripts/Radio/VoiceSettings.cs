using UnityEngine;

namespace Downhill.Radio
{
    /// <summary>This player's voice settings, saved in PlayerPrefs. Changed in the F10 panel.</summary>
    public static class VoiceSettings
    {
        const string OpenMicPref = "VoiceOpenMic", ThresholdPref = "VoiceThreshold", VolumePref = "VoiceVolume";

        /// <summary>Send whenever they speak, instead of only while the talk button is down.</summary>
        public static bool OpenMic
        {
            get => PlayerPrefs.GetInt(OpenMicPref, 0) == 1;
            set => PlayerPrefs.SetInt(OpenMicPref, value ? 1 : 0);
        }

        /// <summary>With an open mic, anything quieter than this isn't speech.</summary>
        public static float Threshold
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(ThresholdPref, 0.02f), 0.002f, 0.2f);
            set => PlayerPrefs.SetFloat(ThresholdPref, value);
        }

        /// <summary>How loud people nearby are. The CB has its own volume.</summary>
        public static float Volume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumePref, 1f));
            set => PlayerPrefs.SetFloat(VolumePref, Mathf.Clamp01(value));
        }
    }
}
