using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Downhill.Sound
{
    /// <summary>
    /// Every made-up sound as a Unity clip. They are worked out once, away from the main thread, and handed to Unity
    /// a couple a frame, so nothing stutters. Until one is ready it is null, and its sound is left out.
    /// </summary>
    public sealed class SoundLibrary
    {
        const int PerFrame = 2;

        readonly float[][] made = new float[SoundRecipes.Count][], peaks = new float[SoundRecipes.Count][];
        readonly AudioClip[] clips = new AudioClip[SoundRecipes.Count];
        Task making;
        int handedOver;

        public AudioClip this[SoundId id] => clips[(int)id];

        /// <summary>The loudest sample still to come, when this far through (0..1).</summary>
        public float PeakLeft(SoundId id, float through) =>
            peaks[(int)id] == null ? 0f : peaks[(int)id][Mathf.Clamp((int)(through * SoundRecipes.PeakSteps), 0, SoundRecipes.PeakSteps - 1)];

        public void Update()
        {
            if (handedOver == clips.Length) return;
            if (making == null) making = Task.Run(Make);
            for (int i = 0; i < PerFrame && handedOver < clips.Length; i++)
            {
                var samples = Volatile.Read(ref made[handedOver]);
                if (samples == null) break;
                var clip = AudioClip.Create(((SoundId)handedOver).ToString(), samples.Length, 1, SoundRecipes.Rate, false);
                clip.SetData(samples, 0);
                clips[handedOver] = clip;
                made[handedOver++] = null;
            }
            if (!making.IsFaulted) return;
            Debug.LogException(making.Exception);
            handedOver = clips.Length; // the rest stay silent
        }

        void Make()
        {
            for (int i = 0; i < made.Length; i++)
            {
                var samples = SoundRecipes.Make((SoundId)i);
                peaks[i] = SoundRecipes.PeaksLeft(samples);
                Volatile.Write(ref made[i], samples);
            }
        }

        public void Free()
        {
            foreach (var clip in clips) if (clip != null) UnityEngine.Object.Destroy(clip);
            Array.Clear(clips, 0, clips.Length);
        }
    }
}
