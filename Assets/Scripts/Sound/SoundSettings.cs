using UnityEngine;

namespace Downhill.Sound
{
    /// <summary>Which of the player's volume settings a sound goes by. World applies to all of them.</summary>
    public enum SoundBus { World, Engines, Horns }

    /// <summary>This player's volumes for everything but voices, saved in PlayerPrefs. Changed in the F10 panel.</summary>
    public static class SoundSettings
    {
        const string WorldPref = "SoundVolume", EnginesPref = "SoundEngines", HornsPref = "SoundHorns";

        /// <summary>Everything but the CB and voices, which have their own.</summary>
        public static float World
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(WorldPref, 1f));
            set => PlayerPrefs.SetFloat(WorldPref, Mathf.Clamp01(value));
        }

        public static float Engines
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(EnginesPref, 0.8f));
            set => PlayerPrefs.SetFloat(EnginesPref, Mathf.Clamp01(value));
        }

        public static float Horns
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(HornsPref, 0.8f));
            set => PlayerPrefs.SetFloat(HornsPref, Mathf.Clamp01(value));
        }
    }
}
