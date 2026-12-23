using System;

namespace Downhill.Radio
{
    /// <summary>Turns raw microphone samples at any rate into radio packets, evening out quiet and loud microphones.</summary>
    public sealed class RadioTransmitter
    {
        const float TargetPeak = 0.6f, MaxGain = 8f;
        const int HangFrames = 12; // about half a second of quiet before an open mic closes

        /// <summary>For an open mic: frames with nothing louder than this aren't sent. 0 sends everything.</summary>
        public float threshold;

        readonly Action<byte[]> send;
        readonly double ratio; // microphone samples per radio sample
        readonly float[] frame = new float[RadioCodec.FrameSamples];
        readonly float[] skipped = new float[RadioCodec.FrameSamples]; // the last quiet one
        bool haveSkipped;
        int filled, stepIndex, averaged, hang;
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
            if (filled == 0 || threshold > 0f && hang == 0) { filled = 0; return; }
            Array.Clear(frame, filled, frame.Length - filled);
            SendFrame();
        }

        void SendFrame()
        {
            float loudest = 0f;
            foreach (float s in frame) loudest = Math.Max(loudest, Math.Abs(s));
            peak = Math.Max(loudest, peak * 0.97f); // fast up, about a second down
            filled = 0;
            if (threshold > 0f)
            {
                if (loudest >= threshold) hang = HangFrames;
                else if (hang > 0) hang--;
                if (hang == 0)
                {
                    Array.Copy(frame, skipped, frame.Length);
                    haveSkipped = true;
                    return;
                }
                if (haveSkipped) Send(skipped); // the start of a word is often quiet
            }
            haveSkipped = false;
            Send(frame);
        }

        void Send(float[] samples)
        {
            float gain = Math.Min(MaxGain, TargetPeak / Math.Max(peak, 0.001f));
            for (int i = 0; i < samples.Length; i++) samples[i] *= gain;
            send(RadioCodec.Encode(samples, ref stepIndex));
        }
    }
}
