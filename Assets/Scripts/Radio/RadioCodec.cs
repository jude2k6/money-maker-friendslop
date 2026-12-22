using System;

namespace Downhill.Radio
{
    /// <summary>
    /// Squeezes voice into 40 ms packets of 8 kHz IMA ADPCM: 163 bytes each, about 33 kbit/s. It sounds
    /// like a cheap radio, which is the point. Each packet decodes on its own, so a lost one only costs 40 ms.
    /// </summary>
    public static class RadioCodec
    {
        public const int SampleRate = 8000;
        public const int FrameSamples = 320;
        /// <summary>Starting sample (2 bytes), step index (1 byte), then 4 bits per sample.</summary>
        public const int PacketBytes = 3 + FrameSamples / 2;

        static readonly int[] IndexChange = { -1, -1, -1, -1, 2, 4, 6, 8 };
        static readonly int[] Steps =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118,
            130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166,
            1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845,
            8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767,
        };

        /// <param name="index">The step index, carried from one frame to the next so each starts at the right loudness.</param>
        public static byte[] Encode(float[] frame, ref int index)
        {
            if (frame.Length != FrameSamples) throw new ArgumentException($"A frame is {FrameSamples} samples.", nameof(frame));
            var packet = new byte[PacketBytes];
            int predicted = ToShort(frame[0]);
            index = Math.Max(0, Math.Min(Steps.Length - 1, index));
            packet[0] = (byte)predicted;
            packet[1] = (byte)(predicted >> 8);
            packet[2] = (byte)index;
            for (int i = 0; i < FrameSamples; i++)
            {
                int diff = ToShort(frame[i]) - predicted, step = Steps[index], code = 0;
                if (diff < 0) { code = 8; diff = -diff; }
                if (diff >= step) { code |= 4; diff -= step; }
                if (diff >= step >> 1) { code |= 2; diff -= step >> 1; }
                if (diff >= step >> 2) code |= 1;
                Advance(code, ref predicted, ref index);
                packet[3 + i / 2] |= (byte)(i % 2 == 0 ? code : code << 4);
            }
            return packet;
        }

        /// <summary>Null for a packet that can't be real. It comes from another player's machine, so don't trust it.</summary>
        public static float[] Decode(byte[] packet)
        {
            if (packet == null || packet.Length != PacketBytes || packet[2] >= Steps.Length) return null;
            int predicted = (short)(packet[0] | packet[1] << 8), index = packet[2];
            var frame = new float[FrameSamples];
            for (int i = 0; i < FrameSamples; i++)
            {
                int code = i % 2 == 0 ? packet[3 + i / 2] & 15 : packet[3 + i / 2] >> 4;
                Advance(code, ref predicted, ref index);
                frame[i] = predicted / 32768f;
            }
            return frame;
        }

        // The encoder runs the decoder's step too, so both always agree on the predicted sample.
        static void Advance(int code, ref int predicted, ref int index)
        {
            int step = Steps[index], change = step >> 3;
            if ((code & 4) != 0) change += step;
            if ((code & 2) != 0) change += step >> 1;
            if ((code & 1) != 0) change += step >> 2;
            predicted = Math.Max(short.MinValue, Math.Min(short.MaxValue, (code & 8) != 0 ? predicted - change : predicted + change));
            index = Math.Max(0, Math.Min(Steps.Length - 1, index + IndexChange[code & 7]));
        }

        static int ToShort(float v) => float.IsNaN(v) ? 0 : (int)(Math.Max(-1f, Math.Min(1f, v)) * 32767f);
    }
}
