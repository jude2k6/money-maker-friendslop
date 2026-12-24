using Downhill.Settings;
using UnityEngine;

namespace Downhill.Sound
{
    /// <summary>Which of the player's volume settings a sound goes by. World applies to all of them.</summary>
    public enum SoundBus { World, Engines, Horns }

    /// <summary>This player's volumes, saved in PlayerPrefs. Voices have their own in VoiceSettings and RadioSpeaker.</summary>
    public static class SoundSettings
    {
        const string MasterPref = "SoundMaster", WorldPref = "SoundVolume", EnginesPref = "SoundEngines", HornsPref = "SoundHorns";

        /// <summary>Everything that is heard, voices and the CB included.</summary>
        public static float Master
        {
            get => Read(MasterPref, 1f);
            set
            {
                Write(MasterPref, value);
                AudioListener.volume = Master;
            }
        }

        /// <summary>Everything but the CB and voices, which have their own.</summary>
        public static float World
        {
            get => Read(WorldPref, 1f);
            set => Write(WorldPref, value);
        }

        public static float Engines
        {
            get => Read(EnginesPref, 0.8f);
            set => Write(EnginesPref, value);
        }

        public static float Horns
        {
            get => Read(HornsPref, 0.8f);
            set => Write(HornsPref, value);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Start() => AudioListener.volume = Master;

        static float Read(string key, float usual) => SettingsRules.Volume(PlayerPrefs.GetFloat(key, usual), usual);
        static void Write(string key, float value) => PlayerPrefs.SetFloat(key, SettingsRules.Volume(value, 1f));
    }
}
