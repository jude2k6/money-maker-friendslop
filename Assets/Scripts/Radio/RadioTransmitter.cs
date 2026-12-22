using System;

namespace Downhill.Radio
{
    /// <summary>Turns raw microphone samples at any rate into radio packets, evening out quiet and loud microphones.</summary>
    public sealed class RadioTransmitter
    {
        const float TargetPeak = 0.6f, MaxGain = 8f;

        readonly Action<byte[]> send;
        readonly double ratio; // microphone samples per radio sample
        readonly float[] frame = new float[RadioCodec.FrameSamples];
        int filled, stepIndex, averaged;
        double due;
        float sum, peak;

        public RadioTransmitter(int microphoneRate, Action<byte[]> send)
        {
            if (microphoneRate < RadioCodec.SampleRate) throw new ArgumentOutOfRangeException(nameof(microphoneRate));
            this.send = send;
            ratio = microphoneRate / (double)RadioCodec.SampleRate;
            due = ratio;
        }

        public void Feed(float[] samples, int count)
        {
            for (int i = 0; i < count; i++)
            {
                // Averaging each group is a crude low-pass. Good enough for a CB.
                sum += float.IsNaN(samples[i]) ? 0f : samples[i];
                averaged++;
                due -= 1;
                if (due > 0.5) continue;
                due += ratio;
                frame[filled++] = sum / averaged;
                sum = 0f;
                averaged = 0;
                if (filled == frame.Length) SendFrame();
            }
        }

        /// <summary>The button was let go: sends the unfinished frame, padded with silence.</summary>
        public void Finish()
        {
            if (filled == 0) return;
            Array.Clear(frame, filled, frame.Length - filled);
            SendFrame();
        }

        void SendFrame()
        {
            float loudest = 0f;
            foreach (float s in frame) loudest = Math.Max(loudest, Math.Abs(s));
            peak = Math.Max(loudest, peak * 0.97f); // fast up, about a second down
            float gain = Math.Min(MaxGain, TargetPeak / Math.Max(peak, 0.001f));
            for (int i = 0; i < frame.Length; i++) frame[i] *= gain;
            send(RadioCodec.Encode(frame, ref stepIndex));
            filled = 0;
        }
    }
}
