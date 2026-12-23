using UnityEngine;

namespace Downhill.Radio
{
    /// <summary>
    /// Plays the voices of people nearby on this machine, made the first time it's needed. Unity's 3D sound
    /// doesn't reach audio made in a filter, so <see cref="ProximityMixer"/> does the distance and direction.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class ProximitySpeaker : MonoBehaviour
    {
        static ProximitySpeaker instance;

        public readonly ProximityMixer mixer = new ProximityMixer();
        float[] left = new float[1024], right = new float[1024];
        Vector2 before, after;
        float position, volume;
        float samplesPerOutput; // read on the audio thread, where Unity's audio settings can't be

        public static ProximitySpeaker Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("Proximity Voice Speaker");
                    DontDestroyOnLoad(go);
                    instance = go.AddComponent<ProximitySpeaker>();
                }
                return instance;
            }
        }

        /// <summary>Someone nearby is talking. Other sounds make way for them.</summary>
        public static bool IsHeard => instance != null && instance.mixer.AnyPlaying;

        /// <summary>Stops playing someone who has gone, without making a speaker just to do it.</summary>
        public static void Forget(ulong sender)
        {
            if (instance != null) instance.mixer.Forget(sender);
        }

        void Awake()
        {
            volume = VoiceSettings.Volume;
            OnAudioChanged(false);
            AudioSettings.OnAudioConfigurationChanged += OnAudioChanged;
            var source = GetComponent<AudioSource>();
            source.spatialBlend = 0f;
            source.priority = 0; // never the one Unity drops when too much is playing
            source.Play();
        }

        void OnDestroy() => AudioSettings.OnAudioConfigurationChanged -= OnAudioChanged;

        void Update() => volume = VoiceSettings.Volume; // PlayerPrefs can't be read on the audio thread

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
            if (left.Length < needed) { left = new float[needed]; right = new float[needed]; }
            mixer.Read(left, right, needed);
            int next = 0;
            for (int i = 0; i < frames; i++)
            {
                position += samplesPerOutput;
                while (position >= 1f && next < needed)
                {
                    position -= 1f;
                    before = after;
                    after = new Vector2(left[next], right[next]);
                    next++;
                }
                Vector2 s = Vector2.Lerp(before, after, position) * volume;
                if (channels == 1) data[i] += (s.x + s.y) * 0.5f;
                else
                {
                    data[i * channels] += s.x;
                    data[i * channels + 1] += s.y;
                }
            }
        }
    }
}
