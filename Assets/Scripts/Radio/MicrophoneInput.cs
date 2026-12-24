using System;
using System.Collections.Generic;
using UnityEngine;

namespace Downhill.Radio
{
    /// <summary>
    /// The microphone picked in <see cref="VoiceSettings"/>, listened to only between Begin and End: while the talk
    /// button is down, or all the time with an open mic. Opening it takes a moment,
    /// so it stays open for a few seconds after use rather than cutting off the start of every reply. What it
    /// picks up in between is thrown away. The radio and the settings screen's level bar can listen at once, so
    /// there is one recording between them.
    /// </summary>
    public sealed class MicrophoneInput
    {
        const int WantedRate = 48000;
        const float StayOpenSeconds = 10f;

        static readonly HashSet<MicrophoneInput> users = new HashSet<MicrophoneInput>();
        static AudioClip shared;
        static string sharedDevice, sharedSetting; // what is recording, and the setting that was picked from

        AudioClip clip; // the shared one, as it was when this began to listen
        RadioTransmitter transmitter;
        float[] buffer = new float[0];
        int readPosition;
        float lastUsed;

        public bool Available => Microphone.devices.Length > 0;
        public bool Running => transmitter != null;
        /// <summary>See <see cref="RadioTransmitter.threshold"/>.</summary>
        public float Threshold { set { if (transmitter != null) transmitter.threshold = value; } }
        /// <summary>The loudest sample heard lately, from 0 to 1.</summary>
        public float Level { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            users.Clear();
            shared = null;
        }

        public void Begin(Action<byte[]> send)
        {
            if (!Available || !Open()) return;
            readPosition = Microphone.GetPosition(sharedDevice);
            lastUsed = Time.unscaledTime;
            transmitter = new RadioTransmitter(clip.frequency, send);
        }

        bool Open()
        {
            string setting = VoiceSettings.Device;
            if (shared == null || sharedSetting != setting || !Microphone.IsRecording(sharedDevice))
            {
                StopRecording();
                sharedSetting = setting;
                sharedDevice = Array.IndexOf(Microphone.devices, setting) >= 0 ? setting : null; // null is the default
                Microphone.GetDeviceCaps(sharedDevice, out int low, out int high);
                int rate = low == 0 && high == 0 ? WantedRate : Mathf.Clamp(WantedRate, low, high); // 0 and 0 means any rate
                shared = Microphone.Start(sharedDevice, true, 1, rate);
                if (shared == null || shared.frequency < RadioCodec.SampleRate) { StopRecording(); return false; }
            }
            clip = shared;
            users.Add(this);
            return true;
        }

        /// <summary>Call every frame.</summary>
        public void Update()
        {
            if (!users.Contains(this)) return;
            // Another microphone was picked, or someone else has started it afresh. The next Begin takes the new one.
            if (!ReferenceEquals(clip, shared) || sharedSetting != VoiceSettings.Device) { Close(); return; }
            if (transmitter == null)
            {
                if (Time.unscaledTime - lastUsed > StayOpenSeconds) Close();
                return;
            }
            lastUsed = Time.unscaledTime;
            if (!Microphone.IsRecording(sharedDevice)) { Close(); return; } // unplugged
            Level *= Mathf.Exp(-4f * Time.unscaledDeltaTime);
            int count = (Microphone.GetPosition(sharedDevice) - readPosition + clip.samples) % clip.samples;
            if (count == 0) return;
            // GetData fills the whole array, so its length has to be exact. It wraps round the end of the clip itself.
            if (buffer.Length != count * clip.channels) buffer = new float[count * clip.channels];
            clip.GetData(buffer, readPosition);
            readPosition = (readPosition + count) % clip.samples;
            for (int i = 1; clip.channels > 1 && i < count; i++) buffer[i] = buffer[i * clip.channels]; // left channel only
            for (int i = 0; i < count; i++) Level = Mathf.Max(Level, Mathf.Abs(buffer[i]));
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
            clip = null;
            Level = 0f;
            if (users.Remove(this) && users.Count == 0) StopRecording();
        }

        static void StopRecording()
        {
            if (shared == null) return;
            Microphone.End(sharedDevice);
            UnityEngine.Object.Destroy(shared);
            shared = null;
        }
    }
}
