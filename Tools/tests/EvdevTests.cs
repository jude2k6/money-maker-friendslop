// Tests for Assets/Scripts/Haptics/Linux/Evdev.cs, run outside Unity by Tools/run-tests.sh.
// They pin the native struct layouts and ioctl numbers to <linux/input.h> (64-bit Linux),
// check sysfs parsing against real capability strings, and call into libc for real.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Downhill.Haptics.Linux;

static class EvdevTests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  pass  " : "  FAIL  ") + what);
        if (!ok) failures++;
    }

    // _IOC from asm-generic/ioctl.h: dir<<30 | size<<16 | type<<8 | nr
    static ulong Ioc(ulong dir, char type, ulong nr, ulong size) => (dir << 30) | (size << 16) | ((ulong)type << 8) | nr;

    public static int Run()
    {
        Console.WriteLine("Evdev layout");
        Check(Marshal.SizeOf<EvdevNative.FfEffect>() == 48, "sizeof(ff_effect) == 48");
        Check(Marshal.OffsetOf<EvdevNative.FfEffect>("id").ToInt32() == 2, "ff_effect.id at 2");
        Check(Marshal.OffsetOf<EvdevNative.FfEffect>("replayLength").ToInt32() == 10, "ff_effect.replay.length at 10");
        Check(Marshal.OffsetOf<EvdevNative.FfEffect>("rumbleStrong").ToInt32() == 16, "ff_effect.u.rumble.strong_magnitude at 16");
        Check(Marshal.OffsetOf<EvdevNative.FfEffect>("rumbleWeak").ToInt32() == 18, "ff_effect.u.rumble.weak_magnitude at 18");
        Check(Marshal.SizeOf<EvdevNative.InputEvent>() == 24, "sizeof(input_event) == 24");
        Check(Marshal.OffsetOf<EvdevNative.InputEvent>("type").ToInt32() == 16, "input_event.type at 16");
        Check(EvdevNative.EVIOCSFF == Ioc(1, 'E', 0x80, 48), "EVIOCSFF == _IOW('E', 0x80, ff_effect)");
        Check(EvdevNative.EVIOCRMFF == Ioc(1, 'E', 0x81, 4), "EVIOCRMFF == _IOW('E', 0x81, int)");

        Console.WriteLine("Capability masks");
        // Real values: xpad (Xbox 360 pad) reports ff "107030000 0"; FF_RUMBLE is bit 0x50 = 80.
        Check(EvdevDiscovery.HasBit("107030000 0", EvdevNative.FF_RUMBLE), "Xbox 360 pad mask has FF_RUMBLE");
        Check(!EvdevDiscovery.HasBit("0", EvdevNative.FF_RUMBLE), "empty mask has no FF_RUMBLE");
        Check(!EvdevDiscovery.HasBit("", EvdevNative.FF_RUMBLE), "missing mask has no FF_RUMBLE");
        Check(EvdevDiscovery.HasBit("10000 0", 80), "bit 80 set in the high word");
        Check(!EvdevDiscovery.HasBit("10000", 80), "single word can't hold bit 80");
        Check(EvdevDiscovery.HasBit("1", 0) && !EvdevDiscovery.HasBit("2", 0), "bit 0 in the low word");

        Console.WriteLine("Discovery (fake sysfs)");
        string root = Path.Combine(Path.GetTempPath(), "evdev-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            FakeDevice(root, "event3", "Microsoft X-Box 360 pad", ff: "107030000 0", abs: "3003f");
            FakeDevice(root, "event12", "Sony Interactive Entertainment DualSense Wireless Controller", ff: "107030000 0", abs: "3003f");
            FakeDevice(root, "event5", "AT Translated Set 2 keyboard", ff: "0", abs: "0");
            FakeDevice(root, "event7", "Weird FF thing without axes", ff: "107030000 0", abs: "0");
            Directory.CreateDirectory(Path.Combine(root, "mouse0")); // not an event node

            List<EvdevDiscovery.Candidate> found = EvdevDiscovery.FindRumbleDevices(root, "/dev/input");
            Check(found.Count == 2, $"finds the 2 rumble gamepads (found {found.Count})");
            Check(found.Count == 2 && found[0].EventPath == "/dev/input/event3" && found[1].EventPath == "/dev/input/event12",
                "sorted by event number, not by name (event3 before event12)");

            var used = new HashSet<int>();
            Check(EvdevDiscovery.MatchByName(found, "DualSense Wireless Controller", used) == 1, "matches SDL-style DualSense name");
            Check(EvdevDiscovery.MatchByName(found, "Microsoft X-Box 360 pad", used) == 0, "matches exact kernel name");
            used.Add(0);
            Check(EvdevDiscovery.MatchByName(found, "Microsoft X-Box 360 pad", used) == -1, "skips a device already taken");
            Check(EvdevDiscovery.MatchByName(found, "", used) == -1, "empty name matches nothing");
            Check(EvdevDiscovery.FindRumbleDevices(Path.Combine(root, "missing")).Count == 0, "missing sysfs is not an error");
        }
        finally
        {
            Directory.Delete(root, true);
        }

        Console.WriteLine("Magnitudes");
        Check(EvdevRumbleDevice.ToMagnitude(0f) == 0 && EvdevRumbleDevice.ToMagnitude(-1f) == 0, "0 and negative are off");
        Check(EvdevRumbleDevice.ToMagnitude(1f) == 65535 && EvdevRumbleDevice.ToMagnitude(3f) == 65535, "1 and above are full");
        Check(EvdevRumbleDevice.ToMagnitude(float.NaN) == 0, "NaN is off");
        Check(Math.Abs(EvdevRumbleDevice.ToMagnitude(0.5f) - 32768) <= 1, "0.5 is half");

        Console.WriteLine("libc calls (real)");
        var dev = EvdevRumbleDevice.TryOpen("/dev/input/does-not-exist", "nothing", out string error);
        Check(dev == null && error != null && error.Contains("errno 2"), $"opening a missing device fails cleanly ({error})");

        Console.WriteLine("This machine");
        var real = EvdevDiscovery.FindRumbleDevices();
        Console.WriteLine(real.Count == 0 ? "  (no rumble-capable controllers connected)" : "  " + string.Join("\n  ", real));

        return failures;
    }

    static void FakeDevice(string root, string node, string name, string ff, string abs)
    {
        string dev = Path.Combine(root, node, "device");
        Directory.CreateDirectory(Path.Combine(dev, "capabilities"));
        File.WriteAllText(Path.Combine(dev, "name"), name + "\n");
        File.WriteAllText(Path.Combine(dev, "capabilities", "ff"), ff + "\n");
        File.WriteAllText(Path.Combine(dev, "capabilities", "abs"), abs + "\n");
    }
}
