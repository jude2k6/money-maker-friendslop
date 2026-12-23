using System.Collections.Generic;
using Downhill.Radio;
using Downhill.Replay;
using UnityEngine;

namespace Downhill.Sound
{
    /// <summary>
    /// Plays the made-up sounds of cars and cargo on this machine and mixes them, with <see cref="SoundMix"/> doing
    /// the sums: only so many at once, never distorted, and out of the way of anyone talking. Distance is worked out here
    /// rather than by Unity, so that what can't be heard doesn't take a place.
    /// Creates itself when the first scene loads, so the scene builder doesn't need to add it.
    /// </summary>
    [DefaultExecutionOrder(1000)] // once every car has said what it sounds like
    public class SoundStage : MonoBehaviour
    {
        struct Shot
        {
            public SoundId id;
            public Transform on;
            public Vector3 at;
            public float loudness, far, pitch;
        }

        const int MostWaiting = 24;
        const float ShotNear = 12f; // the camera is about this far behind the car

        static SoundStage instance;

        internal readonly SoundLibrary Library = new SoundLibrary();
        readonly MixConfig config = new MixConfig();
        readonly List<SoundLoop> loops = new List<SoundLoop>();
        readonly List<MixLine> lines = new List<MixLine>();
        readonly Shot[] waiting = new Shot[MostWaiting];
        readonly CargoNoise cargo = new CargoNoise();
        SoundMix mix;
        AudioSource[] places;
        Shot[] playing;
        float[] levels;
        int waitingCount;
        float world = 1f, engines = 1f, horns = 1f;

        internal float Master => mix.Master;

        /// <summary>
        /// What sounds outside this mix (storm, rocks, truck, rocket) multiply their volume by, for the player's volume
        /// setting and to make way for voices.
        /// </summary>
        public static float Others => instance == null ? 1f : instance.world * instance.mix.Duck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("SoundStage");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SoundStage>();
        }

        void Awake()
        {
            mix = new SoundMix(config);
            places = new AudioSource[config.mostShots];
            playing = new Shot[config.mostShots];
            levels = new float[config.mostShots];
            for (int i = 0; i < places.Length; i++)
            {
                var go = new GameObject("Shot " + i);
                go.transform.SetParent(transform, false);
                places[i] = AddSource(go, loop: false);
            }
        }

        void OnDestroy() => Library.Free();

        /// <summary>Its distance and place in the mix are worked out here, so Unity only does the direction.</summary>
        internal static AudioSource AddSource(GameObject on, bool loop)
        {
            var source = on.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 50000f; // full volume everywhere
            source.maxDistance = 50001f;
            source.volume = 0f;
            return source;
        }

        public static void Add(SoundLoop loop)
        {
            if (instance == null) Create();
            instance.loops.Add(loop);
            instance.lines.Add(loop.line);
        }

        public static void Remove(SoundLoop loop)
        {
            if (instance == null) return;
            instance.loops.Remove(loop);
            instance.lines.Remove(loop.line);
            loop.Stop();
        }

        /// <summary>Plays something once, moving along with whatever made it.</summary>
        /// <param name="far">Where it can't be heard any more, metres.</param>
        public static void Play(SoundId id, Transform on, float loudness, float far, float pitch = 1f)
        {
            if (instance == null || !(loudness > 0.01f) || instance.waitingCount == MostWaiting) return;
            instance.waiting[instance.waitingCount++] = new Shot
            {
                id = id, on = on, at = on.position, loudness = Mathf.Min(1f, loudness), far = far, pitch = pitch * Random.Range(0.93f, 1.07f),
            };
        }

        internal float Volume(SoundBus bus) => world * (bus == SoundBus.Engines ? engines : bus == SoundBus.Horns ? horns : 1f);

        void LateUpdate()
        {
            Library.Update();
            world = SoundSettings.World;
            engines = SoundSettings.Engines;
            horns = SoundSettings.Horns;
            var cam = Camera.main;
            Vector3 ear = cam != null ? cam.transform.position : Vector3.zero;

            cargo.Update();
            for (int i = 0; i < loops.Count; i++) loops[i].Listen(this, ear);
            float shots = 0f;
            for (int i = 0; i < places.Length; i++) shots += levels[i] = LevelOf(i, ear);
            for (int i = 0; i < waitingCount; i++) shots += Begin(waiting[i], ear);
            waitingCount = 0;

            // The game is out of sight during a replay, so it keeps its voice down too.
            bool makeWay = RadioSpeaker.IsHeard || ProximitySpeaker.IsHeard || CrashTheatre.OnScreen != null;
            mix.Step(Mathf.Min(Time.unscaledDeltaTime, 0.1f), lines, shots, makeWay);

            for (int i = 0; i < loops.Count; i++) loops[i].Play(this);
            for (int i = 0; i < places.Length; i++)
                if (levels[i] > 0f) places[i].volume = LoudnessOf(playing[i], ear) * mix.Master;
        }

        float LoudnessOf(in Shot shot, Vector3 ear) => shot.loudness * world * SoundMix.Carry(Vector3.Distance(ear, shot.at), ShotNear, shot.far);

        /// <summary>The most that a one-off sound can still add, or 0 once it is over.</summary>
        float LevelOf(int place, Vector3 ear)
        {
            var source = places[place];
            if (!source.isPlaying) return 0f;
            ref var shot = ref playing[place];
            if (shot.on != null) shot.at = shot.on.position;
            source.transform.position = shot.at;
            return Mathf.Max(1e-4f, LoudnessOf(shot, ear) * Library.PeakLeft(shot.id, source.timeSamples / (float)source.clip.samples));
        }

        float Begin(in Shot shot, Vector3 ear)
        {
            var clip = Library[shot.id];
            float level = LoudnessOf(shot, ear) * Synth.Loudest;
            if (clip == null || level < config.audible) return 0f;
            int place = SoundMix.PlaceFor(level, levels);
            if (place < 0) return 0f;
            float was = levels[place];
            levels[place] = level;
            playing[place] = shot;
            var source = places[place];
            source.transform.position = shot.at;
            source.clip = clip;
            source.pitch = shot.pitch;
            source.volume = 0f; // set once the mix knows about it
            source.Play();
            return level - was;
        }
    }
}
