using System;
using System.Collections.Generic;

namespace Downhill.Radio
{
    /// <summary>
    /// What comes out of the CB's speaker: everyone who is talking, plus the hiss and squelch. Packets go in
    /// from the game's thread and samples come out on the audio thread. Packets arrive unevenly and sometimes
    /// not at all, so each voice is held back a little and gaps are filled with silence.
    /// </summary>
    public sealed class RadioReceiver
    {
        const int DelaySamples = RadioCodec.SampleRate * 12 / 100; // 120 ms
        const int MaxFrames = 12;       // about half a second behind: skip ahead
        const int FramesUntilOver = 5;  // 200 ms of nothing means they let go

        sealed class Voice
        {
            public readonly SortedDictionary<int, float[]> frames = new SortedDictionary<int, float[]>();
            public int newest, next, waited, position, missed;
            public bool playing;
            public float[] current;
        }

        readonly object gate = new object();
        readonly Dictionary<ulong, Voice> voices = new Dictionary<ulong, Voice>();
        readonly List<ulong> finished = new List<ulong>();
        uint noise = 1;
        float burst, burstFade, lastIn, lastOut;

        /// <summary>While your own button is down you hear nobody, as on a real CB. It also stops echo from speakers.</summary>
        public bool muted;

        public bool Receiving { get { lock (gate) return voices.Count > 0; } }

        public void Push(ulong sender, ushort sequence, byte[] packet)
        {
            var frame = RadioCodec.Decode(packet);
            if (frame == null) return;
            lock (gate)
            {
                if (!voices.TryGetValue(sender, out var v))
                    voices[sender] = v = new Voice { newest = sequence };
                int number = v.newest + (short)(sequence - (ushort)v.newest); // carries on past 65535
                if (v.playing && number < v.next) return; // too late
                v.newest = Math.Max(v.newest, number);
                v.frames[number] = frame;
                while (v.frames.Count > MaxFrames)
                {
                    int oldest = First(v);
                    v.frames.Remove(oldest);
                    v.next = Math.Max(v.next, oldest + 1);
                }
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
                        s += Next(pair.Value);
                        if (pair.Value.missed >= FramesUntilOver) finished.Add(pair.Key);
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

        static float Next(Voice v)
        {
            if (!v.playing)
            {
                if (v.waited++ < DelaySamples) return 0f;
                v.playing = true;
                v.next = First(v);
            }
            if (v.position == 0)
            {
                if (v.frames.TryGetValue(v.next, out v.current)) { v.frames.Remove(v.next); v.missed = 0; v.next++; }
                // Lost one, with later ones waiting: leave a gap and carry on. With none waiting, it may just be late.
                else if (v.frames.Count > 0) { v.next++; v.missed = 0; }
                else v.missed++;
            }
            float s = v.current != null ? v.current[v.position] : 0f;
            v.position = (v.position + 1) % RadioCodec.FrameSamples;
            return s;
        }

        static int First(Voice v)
        {
            foreach (int n in v.frames.Keys) return n;
            return v.next;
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
