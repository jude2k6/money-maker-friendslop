// Tests for the CB radio's sound code (Assets/Scripts/Radio), run outside Unity.
using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Radio;

static class RadioTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static float[] Tone(int rate, float seconds, float loudness, float hz = 440) =>
        Enumerable.Range(0, (int)(rate * seconds)).Select(i => loudness * (float)Math.Sin(2 * Math.PI * hz * i / rate)).ToArray();

    static float Loudness(IEnumerable<float> s) => (float)Math.Sqrt(s.Average(x => (double)x * x));

    static List<byte[]> Transmit(float[] samples, int rate, int chunk = 1000)
    {
        var packets = new List<byte[]>();
        var tx = new RadioTransmitter(rate, packets.Add);
        for (int i = 0; i < samples.Length; i += chunk)
        {
            var part = samples.Skip(i).Take(chunk).ToArray();
            tx.Feed(part, part.Length);
        }
        tx.Finish();
        return packets;
    }

    static float[] Read(RadioReceiver rx, float seconds)
    {
        var b = new float[(int)(seconds * RadioCodec.SampleRate)];
        rx.Read(b, b.Length);
        return b;
    }

    public static int Run()
    {
        Console.WriteLine("CB radio");
        int index = 0;
        var tone = Tone(8000, 0.4f, 0.5f);
        float error = 0;
        for (int f = 0; f < 10; f++)
        {
            var frame = tone.Skip(f * RadioCodec.FrameSamples).Take(RadioCodec.FrameSamples).ToArray();
            var back = RadioCodec.Decode(RadioCodec.Encode(frame, ref index));
            if (f > 0) error = Math.Max(error, Loudness(frame.Zip(back, (a, b) => a - b)));
        }
        Check(error < 0.03f, "a tone survives encoding with little error");
        index = 0;
        Check(RadioCodec.Encode(new float[RadioCodec.FrameSamples], ref index).Length == 163, "a packet is 163 bytes");
        Check(RadioCodec.Decode(null) == null && RadioCodec.Decode(new byte[5]) == null, "a packet of the wrong size is refused");
        var bad = new byte[RadioCodec.PacketBytes]; bad[2] = 200;
        Check(RadioCodec.Decode(bad) == null, "a corrupt packet is refused");
        var random = new Random(1);
        var junk = new byte[RadioCodec.PacketBytes]; random.NextBytes(junk); junk[2] = 88;
        Check(RadioCodec.Decode(junk).All(s => s >= -1f && s <= 1f), "junk decodes to noise within range, not a crash");

        foreach (int rate in new[] { 8000, 16000, 44100, 48000 })
            Check(Transmit(Tone(rate, 1f, 0.3f), rate).Count == 25, $"one second at {rate} Hz makes 25 packets");
        float quiet = Loudness(Transmit(Tone(48000, 1f, 0.1f), 48000).Skip(2).SelectMany(RadioCodec.Decode));
        float loud = Loudness(Transmit(Tone(48000, 1f, 0.9f), 48000).Skip(2).SelectMany(RadioCodec.Decode));
        Check(quiet > 0.3f && Math.Abs(quiet - loud) < 0.05f, "quiet and loud microphones come out about the same");

        var voice = Transmit(Tone(8000, 1f, 0.5f), 8000);
        var rx = new RadioReceiver();
        Check(Read(rx, 0.1f).All(s => s == 0f), "silence when nobody is talking");
        for (int i = 0; i < 5; i++) rx.Push(1, (ushort)i, voice[i]);
        Check(Loudness(Read(rx, 0.1f)) < 0.02f, "the voice is held back briefly");
        Check(Loudness(Read(rx, 0.1f)) > 0.1f && rx.Receiving, "then it plays");
        Read(rx, 1f);
        Check(!rx.Receiving && Read(rx, 0.2f).All(s => Math.Abs(s) < 0.002f), "and goes quiet after they let go");

        // Feeds a whole second in real time and reports how loud the middle of it was.
        float Play(Func<int, int[]> arrivals, int first = 0, bool muted = false)
        {
            var r = new RadioReceiver { muted = muted };
            var heard = new List<float>();
            for (int t = 0; t < 25; t++)
            {
                foreach (int i in arrivals(t)) if (i >= 0 && i < 25) r.Push(1, (ushort)(first + i), voice[i]);
                heard.AddRange(Read(r, 0.04f));
            }
            return Loudness(heard.Skip(2000).Take(4000));
        }
        float clean = Play(t => new[] { t });
        Check(clean > 0.3f, "a steady stream is loud and clear");
        Check(Math.Abs(Play(t => t % 2 == 1 ? new[] { t, t - 1 } : new int[0]) - clean) < 0.03f, "packets out of order and in bunches sound the same");
        Check(Math.Abs(Play(t => new[] { t, t }) - clean) < 0.01f, "duplicates change nothing");
        Check(Math.Abs(Play(t => new[] { t }, first: 65530) - clean) < 0.01f, "the packet counter wrapping round changes nothing");
        float lossy = Play(t => t % 5 == 0 ? new int[0] : new[] { t });
        Check(lossy > clean * 0.75f && lossy < clean, "losing a fifth of the packets leaves gaps but keeps going");
        Check(Play(t => new[] { t }, muted: true) == 0f, "you hear nobody while your own button is down");

        rx = new RadioReceiver();
        for (int i = 0; i < 25; i++) rx.Push(1, (ushort)i, voice[i]);
        Read(rx, 0.75f);
        Check(!rx.Receiving || Loudness(Read(rx, 0.1f)) < 0.1f, "a big backlog is skipped, not played late");
        rx = new RadioReceiver();
        rx.Push(1, 0, voice[0]); rx.Push(2, 40, voice[0]);
        Read(rx, 0.13f);
        Check(Read(rx, 0.03f).All(s => Math.Abs(s) < 1f), "two people at once don't overload the speaker");
        rx = new RadioReceiver();
        rx.Click();
        Check(Loudness(Read(rx, 0.02f)) > 0.01f && Loudness(Read(rx, 0.5f).Skip(2000)) < 0.001f, "the button makes a short click");
        return failures;
    }
}
