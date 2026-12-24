// Tests for proximity voice: who hears whom, how loud, the open mic and the buffering (Assets/Scripts/Radio).
using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Radio;

static class VoiceTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    static float[] Tone(float seconds, float loudness) =>
        Enumerable.Range(0, (int)(8000 * seconds)).Select(i => loudness * (float)Math.Sin(2 * Math.PI * 440 * i / 8000)).ToArray();

    static float Loudness(IEnumerable<float> s) => (float)Math.Sqrt(s.Average(x => (double)x * x));

    static (float left, float right) Read(ProximityMixer mixer, float seconds)
    {
        int count = (int)(seconds * RadioCodec.SampleRate);
        float[] left = new float[count], right = new float[count];
        mixer.Read(left, right, count);
        return (Loudness(left), Loudness(right));
    }

    public static int Run()
    {
        Routing();
        Distance();
        OpenMic();
        Mixing();
        Limit();
        return failures;
    }

    static void Limit()
    {
        Console.WriteLine("Voice limit");
        int Passed(double perSecond, double seconds, VoiceLimit limit, double from = 100)
        {
            int passed = 0;
            for (int i = 0; i < (int)(perSecond * seconds); i++) if (limit.Allows(from + i / perSecond)) passed++;
            return passed;
        }
        double talking = (double)RadioCodec.SampleRate / RadioCodec.FrameSamples;
        Check(VoiceLimit.PerSecond >= 2 * talking && Passed(talking, 600, new VoiceLimit()) == (int)(talking * 600), $"ten minutes of talking, {talking} packets a second, all gets through");
        var hitch = new VoiceLimit();
        int all = (int)(talking * 2), got = 0;
        for (int i = 0; i < all; i++) if (hitch.Allows(100)) got++;
        Check(got == all && Passed(talking, 10, hitch, 100) == (int)(talking * 10), "so does two seconds of it arriving at once, and what follows");
        int flood = Passed(5000, 10, new VoiceLimit());
        Check(flood <= VoiceLimit.AtOnce + 10 * VoiceLimit.PerSecond + 1, $"a flood of 50000 in ten seconds is cut to {flood}");
    }

    static void Routing()
    {
        Console.WriteLine("Voice routing");
        var c = new ProximityConfig();
        Check(VoiceRules.Route(true, false, false, 2f, c) == VoiceRoute.Radio && VoiceRules.Route(true, false, false, 5000f, c) == VoiceRoute.Radio,
            "driver to driver is the CB at any distance, even side by side");
        Check(VoiceRules.Route(false, false, false, 2f, c) == VoiceRoute.None, "an open mic in a car doesn't reach other cars");
        Check(VoiceRules.Route(true, false, true, 10f, c) == VoiceRoute.Nearby, "someone on foot hears a driver on the CB from the car, not by radio");
        Check(VoiceRules.Route(true, false, true, 100f, c) == VoiceRoute.None, "and nothing from far off: there's no CB on foot");
        Check(VoiceRules.Route(false, true, false, 10f, c) == VoiceRoute.Nearby && VoiceRules.Route(false, true, true, 10f, c) == VoiceRoute.Nearby,
            "someone on foot is heard by those near, driving or walking");
        Check(VoiceRules.Route(true, true, false, 100f, c) == VoiceRoute.None, "the talk button on foot keys no radio");
        Check(VoiceRules.Route(false, true, true, c.maxDistance + c.sendMargin, c) == VoiceRoute.Nearby &&
              VoiceRules.Route(false, true, true, c.maxDistance + c.sendMargin + 0.1f, c) == VoiceRoute.None,
            "the host only sends to those close enough, with a little to spare");
        Check(VoiceRules.Route(false, true, true, float.NaN, c) == VoiceRoute.None, "a nonsense distance sends nothing");
        Check(VoiceRules.Route(true, false, false, 1f, c, sameCar: true) == VoiceRoute.Nearby && VoiceRules.Route(false, false, false, 1f, c, sameCar: true) == VoiceRoute.Nearby,
            "people in one car hear each other without the CB, whether or not it's keyed");
    }

    static void Distance()
    {
        Console.WriteLine("Voice distance and direction");
        var c = new ProximityConfig();
        Check(VoiceRules.Loudness(0f, c) == 1f && VoiceRules.Loudness(c.fullDistance, c) == 1f, "full volume up close");
        Check(VoiceRules.Loudness(c.maxDistance, c) == 0f && VoiceRules.Loudness(500f, c) == 0f && VoiceRules.Loudness(float.NaN, c) == 0f,
            "silent out of earshot");
        var steps = Enumerable.Range(3, 28).Select(d => VoiceRules.Loudness(d, c)).ToArray();
        Check(steps.Zip(steps.Skip(1), (a, b) => b <= a && a - b < 0.1f).All(x => x), "fading smoothly in between");
        VoiceRules.Stereo(1f, 0f, 5f, out float l, out float r);
        Check(l == 1f && r == 1f, "straight ahead is in both ears");
        VoiceRules.Stereo(1f, 5f, 0f, out l, out r);
        Check(r == 1f && l > 0f && l < 0.3f, "off to the right is mostly in the right ear");
        VoiceRules.Stereo(0.5f, -5f, 0f, out l, out r);
        Check(Math.Abs(l - 0.5f) < 1e-6f && r < 0.15f, "and to the left in the left, at its distance");
        VoiceRules.Stereo(1f, 0f, 0f, out l, out r);
        Check(l == 1f && r == 1f, "on top of the camera is centred");
    }

    static void OpenMic()
    {
        Console.WriteLine("Open mic");
        var packets = new List<byte[]>();
        var tx = new RadioTransmitter(8000, packets.Add) { threshold = 0.02f };
        void Feed(float seconds, float loudness)
        {
            var s = Tone(seconds, loudness);
            tx.Feed(s, s.Length);
        }
        Feed(2f, 0.005f);
        Check(packets.Count == 0, "a quiet room sends nothing");
        Feed(0.4f, 0.3f);
        Check(packets.Count == 11, "speech is sent, with the frame before it so the start isn't lost");
        Feed(2f, 0.005f);
        Check(packets.Count == 22, "it closes about half a second after they stop");
        Feed(0.02f, 0.005f);
        tx.Finish();
        Check(packets.Count == 22, "and leaves no scrap behind when closed");
        tx.threshold = 0f;
        Feed(0.4f, 0.005f);
        Check(packets.Count == 32, "with the button held, everything is sent");
    }

    static void Mixing()
    {
        Console.WriteLine("Proximity voice playback");
        var packets = new List<byte[]>();
        var tx = new RadioTransmitter(8000, packets.Add);
        var tone = Tone(1f, 0.5f);
        tx.Feed(tone, tone.Length);

        void Push(ProximityMixer m, ulong who, int from, int count)
        {
            for (int i = from; i < from + count; i++) m.Push(who, (ushort)i, packets[i]);
        }

        var mixer = new ProximityMixer();
        mixer.Place(1, 1f, 0.25f);
        Push(mixer, 1, 0, 8);
        Check(Read(mixer, 0.1f).left < 0.02f, "held back briefly");
        Read(mixer, 0.04f);
        var (l, r) = Read(mixer, 0.1f);
        Check(l > 0.3f && Math.Abs(r - l * 0.25f) < 0.03f, "then plays in each ear at its own volume");
        Read(mixer, 1f);
        Check(!mixer.Playing(1) && Read(mixer, 0.2f) == (0f, 0f), "silent afterwards, with no hiss or squelch");

        Push(mixer, 1, 8, 8);
        Read(mixer, 0.16f);
        Check(Read(mixer, 0.05f).left > 0.3f, "they are still where they were when they speak again");
        mixer.Place(1, 0f, 0f);
        Read(mixer, 0.1f);
        Check(Read(mixer, 0.05f).left < 0.01f, "and fade out when they move away");
        Check(mixer.Playing(1) && !mixer.AnyPlaying, "and nothing makes way for a voice nobody can hear");
        mixer.Place(1, 0f, 0.5f);
        Check(mixer.AnyPlaying, "only for one that can be heard");

        mixer = new ProximityMixer();
        Push(mixer, 2, 0, 8);
        Read(mixer, 0.16f);
        Check(Read(mixer, 0.05f) == (0f, 0f), "nobody is heard before their place is known");

        mixer = new ProximityMixer { muted = true };
        mixer.Place(1, 1f, 1f);
        Push(mixer, 1, 0, 8);
        Check(Read(mixer, 0.2f) == (0f, 0f), "muted while your own CB button is down");
        mixer.muted = false;
        Read(mixer, 1f);
        Check(!mixer.Playing(1), "and what was said meanwhile isn't played late");

        mixer = new ProximityMixer { muted = true };
        mixer.Place(1, 1f, 1f, sameCar: true);
        Push(mixer, 1, 0, 8);
        Read(mixer, 0.16f);
        Check(Read(mixer, 0.05f).left > 0.3f, "someone in the same car is heard all the same");

        mixer = new ProximityMixer();
        mixer.Place(1, 1f, 1f);
        Push(mixer, 1, 0, 8);
        mixer.Forget(1);
        Check(Read(mixer, 0.3f) == (0f, 0f), "someone who leaves stops at once");
        mixer.Push(1, 0, new byte[3]);
        Check(!mixer.Playing(1), "a bad packet is ignored");
    }
}
