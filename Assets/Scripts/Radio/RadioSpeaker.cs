using Downhill.Settings;
using UnityEngine;

namespace Downhill.Radio
{
    /// <summary>
    /// This machine's CB speaker, made the first time it's needed. It isn't placed in the world, because
    /// the radio is in your own car.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class RadioSpeaker : MonoBehaviour
    {
        const string VolumePref = "RadioVolume";
        // Kept here too, as PlayerPrefs can't be read on the audio thread.
        static float volume = 0.8f;

        /// <summary>How loud the CB is, saved in PlayerPrefs.</summary>
        public static float Volume
        {
            get => volume;
            set
            {
                volume = SettingsRules.Volume(value, 0.8f);
                PlayerPrefs.SetFloat(VolumePref, volume);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Load() => volume = SettingsRules.Volume(PlayerPrefs.GetFloat(VolumePref, 0.8f), 0.8f);

        /// <summary>For testing alone: play your own transmission back to you. Use headphones.</summary>
        public static bool HearMyself;

        static RadioSpeaker instance;

        public readonly RadioReceiver receiver = new RadioReceiver();
        float[] radio = new float[1024];
        float before, after, position;
        float samplesPerOutput; // read on the audio thread, where Unity's audio settings can't be

        /// <summary>Someone is on the CB. Other sounds make way for them.</summary>
        public static bool IsHeard => instance != null && instance.receiver.Receiving;

        public static RadioSpeaker Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("CB Radio Speaker");
                    DontDestroyOnLoad(go);
                    instance = go.AddComponent<RadioSpeaker>();
                }
                return instance;
            }
        }

        void Awake()
        {
            OnAudioChanged(false);
            AudioSettings.OnAudioConfigurationChanged += OnAudioChanged;
            var source = GetComponent<AudioSource>();
            source.spatialBlend = 0f;
            source.priority = 0; // never the one Unity drops when too much is playing
            source.Play();
        }

        void OnDestroy() => AudioSettings.OnAudioConfigurationChanged -= OnAudioChanged;

        void OnAudioChanged(bool deviceChanged)
        {
            samplesPerOutput = RadioCodec.SampleRate / (float)AudioSettings.outputSampleRate;
            // Unity stops every source when the output device changes, such as plugging in headphones.
            var source = GetComponent<AudioSource>();
            if (!source.isPlaying) source.Play();
        }

        // Unity calls this on the audio thread. The source has no clip: this is the sound.
        void OnAudioFilterRead(float[] data, int channels)
        {
            if (samplesPerOutput <= 0f) return;
            int frames = data.Length / channels;
            int needed = Mathf.FloorToInt(position + frames * samplesPerOutput);
            if (radio.Length < needed) radio = new float[needed];
            receiver.Read(radio, needed);
            int next = 0;
            for (int i = 0; i < frames; i++)
            {
                position += samplesPerOutput;
                while (position >= 1f && next < needed)
                {
                    position -= 1f;
                    before = after;
                    after = radio[next++];
                }
                float s = Mathf.Lerp(before, after, position) * Volume;
                for (int c = 0; c < channels; c++) data[i * channels + c] += s;
            }
        }
    }
}
