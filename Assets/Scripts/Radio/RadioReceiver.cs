using System;
using System.Collections.Generic;

namespace Downhill.Radio
{
    /// <summary>
    /// What comes out of the CB's speaker: everyone who is talking, plus the hiss and squelch. Packets go in
    /// from the game's thread and samples come out on the audio thread. Each voice has its own
    /// <see cref="VoiceBuffer"/>.
    /// </summary>
    public sealed class RadioReceiver
    {
        readonly object gate = new object();
        readonly Dictionary<ulong, VoiceBuffer> voices = new Dictionary<ulong, VoiceBuffer>();
        readonly List<ulong> finished = new List<ulong>();
        uint noise = 1;
        float burst, burstFade, lastIn, lastOut;

        /// <summary>While your own button is down you hear nobody, as on a real CB. It also stops echo from speakers.</summary>
        public bool muted;

        public bool Receiving { get { lock (gate) return voices.Count > 0; } }

        /// <param name="gain">How much louder or quieter than sent.</param>
        public void Push(ulong sender, ushort sequence, byte[] packet, float gain = 1f)
        {
            var frame = RadioCodec.Decode(packet);
            if (frame == null) return;
            if (gain != 1f) for (int i = 0; i < frame.Length; i++) frame[i] *= gain;
            lock (gate)
            {
                if (!voices.TryGetValue(sender, out var v)) voices[sender] = v = new VoiceBuffer(sequence);
                v.Push(sequence, frame);
            }
        }

        /// <summary>A burst of static, for the button going down or up.</summary>
        public void Click() { lock (gate) StartBurst(0.12f, 0.03f); }

        /// <summary>Fills the buffer with 8 kHz samples.</summary>
        public void Read(float[] buffer, int count)
        {
            lock (gate)
            {
                for (int i = 0; i < count; i++)
                {
                    float s = 0f;
                    foreach (var pair in voices)
                    {
                        s += pair.Value.Next();
                        if (pair.Value.Over) finished.Add(pair.Key);
                    }
                    if (finished.Count > 0)
                    {
                        foreach (ulong id in finished) voices.Remove(id);
                        finished.Clear();
                        if (!muted) StartBurst(0.2f, 0.12f); // the "kssht"
                    }

                    // Thin and overdriven: cut the lows, then clip softly.
                    float thin = 0.8f * (lastOut + s - lastIn);
                    lastIn = s;
                    lastOut = thin;
                    float o = muted ? 0f : (float)Math.Tanh(thin * 2.5f) * 0.6f;
                    if (voices.Count > 0 && !muted) o += Noise() * 0.015f;
                    if (burst > 0.001f) { o += Noise() * burst; burst *= burstFade; }
                    buffer[i] = o;
                }
            }
        }

        void StartBurst(float loudness, float seconds)
        {
            burst = loudness;
            burstFade = (float)Math.Pow(0.05, 1.0 / (seconds * RadioCodec.SampleRate));
        }

        float Noise()
        {
            noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5;
            return noise / 2147483648f - 1f;
        }
    }
}
