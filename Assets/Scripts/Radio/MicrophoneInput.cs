using System;
using UnityEngine;

namespace Downhill.Radio
{
    /// <summary>
    /// The default microphone, listened to only between Begin and End: while the talk button is down, or all
    /// the time with an open mic. Opening it takes a moment,
    /// so it stays open for a few seconds after use rather than cutting off the start of every reply. What it
    /// picks up in between is thrown away.
    /// </summary>
    public sealed class MicrophoneInput
    {
        const int WantedRate = 48000;
        const float StayOpenSeconds = 10f;

        AudioClip clip;
        RadioTransmitter transmitter;
        float[] buffer = new float[0];
        int readPosition;
        float lastUsed;

        public bool Available => Microphone.devices.Length > 0;
        public bool Running => transmitter != null;
        /// <summary>See <see cref="RadioTransmitter.threshold"/>.</summary>
        public float Threshold { set { if (transmitter != null) transmitter.threshold = value; } }

        public void Begin(Action<byte[]> send)
        {
            if (!Available) return;
            if (clip == null || !Microphone.IsRecording(null))
            {
                Microphone.GetDeviceCaps(null, out int low, out int high);
                int rate = low == 0 && high == 0 ? WantedRate : Mathf.Clamp(WantedRate, low, high); // 0 and 0 means any rate
                clip = Microphone.Start(null, true, 1, rate);
                if (clip == null || clip.frequency < RadioCodec.SampleRate) { Close(); return; }
            }
            readPosition = Microphone.GetPosition(null);
            transmitter = new RadioTransmitter(clip.frequency, send);
        }

        /// <summary>Call every frame.</summary>
        public void Update()
        {
            if (clip == null) return;
            if (transmitter == null)
            {
                if (Time.unscaledTime - lastUsed > StayOpenSeconds) Close();
                return;
            }
            lastUsed = Time.unscaledTime;
            if (!Microphone.IsRecording(null)) { Close(); return; } // unplugged
            int count = (Microphone.GetPosition(null) - readPosition + clip.samples) % clip.samples;
            if (count == 0) return;
            // GetData fills the whole array, so its length has to be exact. It wraps round the end of the clip itself.
            if (buffer.Length != count * clip.channels) buffer = new float[count * clip.channels];
            clip.GetData(buffer, readPosition);
            readPosition = (readPosition + count) % clip.samples;
            for (int i = 1; clip.channels > 1 && i < count; i++) buffer[i] = buffer[i * clip.channels]; // left channel only
            transmitter.Feed(buffer, count);
        }

        public void End()
        {
            Update();
            transmitter?.Finish();
            transmitter = null;
        }

        public void Close()
        {
            transmitter = null;
            if (clip == null) return;
            Microphone.End(null);
            UnityEngine.Object.Destroy(clip);
            clip = null;
        }
    }
}
