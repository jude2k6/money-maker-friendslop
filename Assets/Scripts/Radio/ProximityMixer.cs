using System;
using System.Collections.Generic;

namespace Downhill.Radio
{
    /// <summary>
    /// The voices of people nearby, mixed in stereo with no radio effect. Packets and places go in from the
    /// game's thread and samples come out on the audio thread.
    /// </summary>
    public sealed class ProximityMixer
    {
        const float Glide = 0.005f; // of the way to a new volume each sample, so moving doesn't click
        const float Heard = 0.02f;  // quieter than this in both ears is out of earshot. The host sends voices from a little beyond it

        sealed class Speaker
        {
            public VoiceBuffer voice;
            public float left, right, wantedLeft, wantedRight;
            public bool sameCar;
        }

        readonly object gate = new object();
        readonly Dictionary<ulong, Speaker> speakers = new Dictionary<ulong, Speaker>();

        /// <summary>Set while your own CB button is down, when you hear nobody but the people in your own car.</summary>
        public bool muted;

        /// <summary>How loud this speaker is in each ear. Until placed they are silent.</summary>
        public void Place(ulong sender, float left, float right, bool sameCar = false)
        {
            lock (gate)
            {
                var s = Get(sender);
                s.wantedLeft = left;
                s.wantedRight = right;
                s.sameCar = sameCar;
            }
        }

        /// <param name="gain">How much louder or quieter than sent.</param>
        public void Push(ulong sender, ushort sequence, byte[] packet, float gain = 1f)
        {
            var frame = RadioCodec.Decode(packet);
            if (frame == null) return;
            if (gain != 1f) for (int i = 0; i < frame.Length; i++) frame[i] *= gain;
            lock (gate)
            {
                var s = Get(sender);
                if (s.voice == null)
                {
                    s.voice = new VoiceBuffer(sequence);
                    s.left = s.wantedLeft; // start where they are
                    s.right = s.wantedRight;
                }
                s.voice.Push(sequence, frame);
            }
        }

        public void Forget(ulong sender) { lock (gate) speakers.Remove(sender); }

        /// <summary>Someone can be heard, or would be if it weren't muted.</summary>
        public bool AnyPlaying
        {
            get
            {
                lock (gate)
                    foreach (var s in speakers.Values) if (s.voice != null && Math.Max(s.wantedLeft, s.wantedRight) > Heard) return true;
                return false;
            }
        }

        public bool Playing(ulong sender) { lock (gate) return speakers.TryGetValue(sender, out var s) && s.voice != null; }

        /// <summary>Fills both buffers with 8 kHz samples.</summary>
        public void Read(float[] left, float[] right, int count)
        {
            lock (gate)
            {
                Array.Clear(left, 0, count);
                Array.Clear(right, 0, count);
                foreach (var s in speakers.Values)
                {
                    for (int i = 0; i < count && s.voice != null; i++)
                    {
                        float sample = s.voice.Next();
                        s.left += (s.wantedLeft - s.left) * Glide;
                        s.right += (s.wantedRight - s.right) * Glide;
                        if (!muted || s.sameCar)
                        {
                            left[i] += sample * s.left;
                            right[i] += sample * s.right;
                        }
                        if (s.voice.Over) s.voice = null;
                    }
                }
                for (int i = 0; i < count; i++)
                {
                    left[i] = Math.Max(-1f, Math.Min(1f, left[i]));
                    right[i] = Math.Max(-1f, Math.Min(1f, right[i]));
                }
            }
        }

        Speaker Get(ulong sender)
        {
            if (!speakers.TryGetValue(sender, out var s)) speakers[sender] = s = new Speaker();
            return s;
        }
    }
}
