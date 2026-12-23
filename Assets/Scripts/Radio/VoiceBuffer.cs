using System.Collections.Generic;

namespace Downhill.Radio
{
    /// <summary>
    /// One person's voice on its way to a speaker. Packets arrive unevenly and sometimes not at all, so it is
    /// held back a little and gaps are filled with silence. Not thread safe: whoever owns it does the locking.
    /// </summary>
    public sealed class VoiceBuffer
    {
        const int DelaySamples = RadioCodec.SampleRate * 12 / 100; // 120 ms
        const int MaxFrames = 12;       // about half a second behind: skip ahead
        const int FramesUntilOver = 5;  // 200 ms of nothing means they stopped

        readonly SortedDictionary<int, float[]> frames = new SortedDictionary<int, float[]>();
        int newest, next, waited, position, missed;
        bool playing;
        float[] current;

        /// <summary>They have stopped: this can be thrown away.</summary>
        public bool Over => missed >= FramesUntilOver;

        public VoiceBuffer(ushort firstSequence) => newest = firstSequence;

        public void Push(ushort sequence, float[] frame)
        {
            int number = newest + (short)(sequence - (ushort)newest); // carries on past 65535
            if (playing && number < next) return; // too late
            if (number > newest) newest = number;
            frames[number] = frame;
            while (frames.Count > MaxFrames)
            {
                int oldest = First();
                frames.Remove(oldest);
                if (next < oldest + 1) next = oldest + 1;
            }
        }

        /// <summary>The next 8 kHz sample.</summary>
        public float Next()
        {
            if (!playing)
            {
                if (waited++ < DelaySamples) return 0f;
                playing = true;
                next = First();
            }
            if (position == 0)
            {
                if (frames.TryGetValue(next, out current)) { frames.Remove(next); missed = 0; next++; }
                // Lost one, with later ones waiting: leave a gap and carry on. With none waiting, it may just be late.
                else if (frames.Count > 0) { next++; missed = 0; }
                else missed++;
            }
            float s = current != null ? current[position] : 0f;
            position = (position + 1) % RadioCodec.FrameSamples;
            return s;
        }

        int First()
        {
            foreach (int n in frames.Keys) return n;
            return next;
        }
    }
}
