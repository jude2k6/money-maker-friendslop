using UnityEngine;

namespace Downhill.Sound
{
    /// <summary>
    /// A steady sound that comes from something: say each frame what it should be and how loud. SoundStage decides
    /// whether there is room for it, and only then gives it an AudioSource.
    /// </summary>
    public sealed class SoundLoop
    {
        public readonly MixLine line = new MixLine();
        readonly GameObject on;
        readonly SoundBus bus;
        readonly float near, far;
        AudioSource source;
        SoundId wanted, playing;
        float loudness, pitch = 1f;
        bool hasClip;

        /// <param name="far">Where it can't be heard any more, metres.</param>
        public SoundLoop(GameObject on, SoundBus bus, float near, float far, float importance)
        {
            this.on = on;
            this.bus = bus;
            this.near = near;
            this.far = far;
            line.importance = importance;
        }

        public void Set(SoundId id, float loudness, float pitch = 1f)
        {
            wanted = id;
            this.loudness = loudness;
            this.pitch = pitch;
        }

        /// <summary>Works out how loud it should be from here.</summary>
        internal void Listen(SoundStage stage, Vector3 ear)
        {
            if (on == null || !on.activeInHierarchy) { line.wanted = 0f; return; }
            line.changing = hasClip && playing != wanted;
            line.wanted = stage.Library[wanted] == null ? 0f
                : loudness * stage.Volume(bus) * SoundMix.Carry(Vector3.Distance(ear, on.transform.position), near, far);
        }

        internal void Stop()
        {
            if (source != null) source.Stop();
        }

        internal void Play(SoundStage stage)
        {
            if (on == null) return;
            if (line.Silent)
            {
                if (source != null && source.isPlaying) source.Stop();
                if (playing != wanted) hasClip = false; // there's nothing to fade out
                if (!line.Chosen) return;
            }
            if (!hasClip)
            {
                if (source == null) source = SoundStage.AddSource(on, loop: true);
                playing = wanted;
                hasClip = true;
                source.clip = stage.Library[playing];
                source.timeSamples = Random.Range(0, source.clip.samples); // or two cars alike would play as one
            }
            source.pitch = Mathf.Clamp(pitch, 0.05f, 3f);
            // Unity also stops every source when the car is switched off or the output device changes.
            if (!source.isPlaying)
            {
                source.volume = 0f; // it starts halfway through a wave, which would click. Unity smooths what comes after
                if (on.activeInHierarchy) source.Play();
            }
            else source.volume = line.Gain * stage.Master;
        }
    }
}
