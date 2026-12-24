using Downhill.Settings;
using UnityEngine;

namespace Downhill.Radio
{
    /// <summary>This player's voice settings, saved in PlayerPrefs. Changed in the settings screen.</summary>
    public static class VoiceSettings
    {
        const string OpenMicPref = "VoiceOpenMic", ThresholdPref = "VoiceThreshold", VolumePref = "VoiceVolume", DevicePref = "VoiceDevice";

        /// <summary>Send whenever they speak, instead of only while the talk button is down.</summary>
        public static bool OpenMic
        {
            get => PlayerPrefs.GetInt(OpenMicPref, 0) == 1;
            set => PlayerPrefs.SetInt(OpenMicPref, value ? 1 : 0);
        }

        /// <summary>With an open mic, anything quieter than this isn't speech.</summary>
        public static float Threshold
        {
            get => SettingsRules.Clamp(PlayerPrefs.GetFloat(ThresholdPref, 0.02f), 0.002f, 0.2f, 0.02f);
            set => PlayerPrefs.SetFloat(ThresholdPref, value);
        }

        /// <summary>How loud people nearby are. The CB has its own volume.</summary>
        public static float Volume
        {
            get => SettingsRules.Volume(PlayerPrefs.GetFloat(VolumePref, 1f), 1f);
            set => PlayerPrefs.SetFloat(VolumePref, SettingsRules.Volume(value, 1f));
        }

        /// <summary>The microphone to use, by name. Empty for the system's default, which also stands in while it is unplugged.</summary>
        public static string Device
        {
            get => PlayerPrefs.GetString(DevicePref, "");
            set => PlayerPrefs.SetString(DevicePref, value ?? "");
        }
    }
}
