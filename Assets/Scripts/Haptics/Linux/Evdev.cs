using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

// Rumble through the Linux kernel's force-feedback interface (evdev FF_RUMBLE), the same
// one SDL and native Linux games use. Unity's Input System has no rumble on Linux, so this
// fills the gap. It works for any pad whose kernel driver supports rumble: Xbox (xpad,
// xone), PlayStation (hid-playstation, hid-sony), Switch Pro (hid-nintendo), Steam's
// virtual pads, and most generic ones.
//
// Plain C# with no UnityEngine, so it can be unit-tested outside Unity (Tools/test-haptics.sh).
// Struct layouts and ioctl numbers are for 64-bit Linux (x86_64 and arm64), the only
// Linux targets Unity builds for. Tests assert them against <linux/input.h>.
namespace Downhill.Haptics.Linux
{
    public static class EvdevNative
    {
        public const ushort EV_FF = 0x15;
        public const ushort FF_RUMBLE = 0x50;

        // _IOW('E', 0x80, struct ff_effect) with sizeof(ff_effect) == 48.
        public const ulong EVIOCSFF = 0x40304580;
        // _IOW('E', 0x81, int)
        public const ulong EVIOCRMFF = 0x40044581;

        public const int O_RDWR = 0x2;
        public const int O_NONBLOCK = 0x800;
        public const int O_CLOEXEC = 0x80000;

        public const int EACCES = 13;
        public const int ENODEV = 19;

        /// <summary>struct ff_effect from linux/input.h. The union starts at 16 (it holds a pointer), and the whole struct is 48 bytes.</summary>
        [StructLayout(LayoutKind.Explicit, Size = 48)]
        public struct FfEffect
        {
            [FieldOffset(0)] public ushort type;
            [FieldOffset(2)] public short id;
            [FieldOffset(4)] public ushort direction;
            [FieldOffset(6)] public ushort triggerButton;
            [FieldOffset(8)] public ushort triggerInterval;
            [FieldOffset(10)] public ushort replayLength;
            [FieldOffset(12)] public ushort replayDelay;
            [FieldOffset(16)] public ushort rumbleStrong;
            [FieldOffset(18)] public ushort rumbleWeak;
        }

        /// <summary>struct input_event on 64-bit: timeval (2 x long), type, code, value. 24 bytes.</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct InputEvent
        {
            public long sec;
            public long usec;
            public ushort type;
            public ushort code;
            public int value;
        }

        const string Libc = "libc.so.6";

        [DllImport(Libc, SetLastError = true)]
        public static extern int open([MarshalAs(UnmanagedType.LPStr)] string path, int flags);

        [DllImport(Libc, SetLastError = true)]
        public static extern int close(int fd);

        [DllImport(Libc, SetLastError = true, EntryPoint = "ioctl")]
        public static extern int ioctl_effect(int fd, ulong request, ref FfEffect effect);

        // EVIOCRMFF takes the effect id by value, not by pointer.
        [DllImport(Libc, SetLastError = true, EntryPoint = "ioctl")]
        public static extern int ioctl_value(int fd, ulong request, IntPtr value);

        [DllImport(Libc, SetLastError = true)]
        public static extern IntPtr write(int fd, ref InputEvent ev, UIntPtr count);
    }

    /// <summary>One rumble-capable input device, opened for writing effects.</summary>
    public sealed class EvdevRumbleDevice : IDisposable
    {
        public string EventPath { get; }
        public string Name { get; }
        public bool IsOpen => fd >= 0;

        int fd;
        short effectId = -1;
        ushort lastStrong, lastWeak;

        EvdevRumbleDevice(string path, string name, int fd)
        {
            EventPath = path;
            Name = name;
            this.fd = fd;
        }

        /// <summary>Open a /dev/input/eventN device. Returns null and a reason if it can't be opened.</summary>
        public static EvdevRumbleDevice TryOpen(string eventPath, string name, out string error)
        {
            int fd = EvdevNative.open(eventPath, EvdevNative.O_RDWR | EvdevNative.O_NONBLOCK | EvdevNative.O_CLOEXEC);
            if (fd < 0)
            {
                int errno = Marshal.GetLastWin32Error();
                error = errno == EvdevNative.EACCES
                    ? $"no permission to open {eventPath}. Your user needs read/write access to the controller (normally granted automatically; see Docs/TechNotes.md)."
                    : $"couldn't open {eventPath} (errno {errno})";
                return null;
            }
            error = null;
            return new EvdevRumbleDevice(eventPath, name, fd);
        }

        /// <summary>
        /// Rumble at the given strengths (0..1) for durationMs. Call again before it runs out to
        /// keep it going: a short duration means rumble stops by itself if the game hangs.
        /// </summary>
        public bool SetRumble(float strong01, float weak01, int durationMs)
        {
            if (fd < 0) return false;
            ushort strong = ToMagnitude(strong01), weak = ToMagnitude(weak01);

            if (strong == 0 && weak == 0)
            {
                if (lastStrong != 0 || lastWeak != 0) Play(false);
                lastStrong = lastWeak = 0;
                return true;
            }

            var effect = new EvdevNative.FfEffect
            {
                type = EvdevNative.FF_RUMBLE,
                id = effectId, // -1 asks the kernel for a new slot; an existing id updates it in place
                replayLength = (ushort)Math.Max(1, Math.Min(durationMs, ushort.MaxValue)),
                rumbleStrong = strong,
                rumbleWeak = weak,
            };

            if (EvdevNative.ioctl_effect(fd, EvdevNative.EVIOCSFF, ref effect) < 0)
            {
                int errno = Marshal.GetLastWin32Error();
                if (errno == EvdevNative.ENODEV) { Dispose(); return false; } // unplugged
                if (effectId == -1) return false;
                // The slot may have been dropped (driver reset): ask for a new one once.
                effectId = -1;
                effect.id = -1;
                if (EvdevNative.ioctl_effect(fd, EvdevNative.EVIOCSFF, ref effect) < 0) return false;
            }
            effectId = effect.id;
            lastStrong = strong;
            lastWeak = weak;
            return Play(true);
        }

        public void Stop()
        {
            if (fd >= 0 && effectId >= 0) Play(false);
            lastStrong = lastWeak = 0;
        }

        bool Play(bool on)
        {
            if (effectId < 0) return false;
            var ev = new EvdevNative.InputEvent { type = EvdevNative.EV_FF, code = (ushort)effectId, value = on ? 1 : 0 };
            return EvdevNative.write(fd, ref ev, (UIntPtr)Marshal.SizeOf<EvdevNative.InputEvent>()).ToInt64() > 0;
        }

        public static ushort ToMagnitude(float v) =>
            float.IsNaN(v) || v <= 0f ? (ushort)0 : v >= 1f ? ushort.MaxValue : (ushort)Math.Round(v * ushort.MaxValue);

        public void Dispose()
        {
            if (fd < 0) return;
            Stop();
            if (effectId >= 0) EvdevNative.ioctl_value(fd, EvdevNative.EVIOCRMFF, (IntPtr)effectId);
            EvdevNative.close(fd); // closing also erases our effects, so rumble never outlives the game
            fd = -1;
            effectId = -1;
        }
    }

    /// <summary>Finds controllers that can rumble, using sysfs, so nothing needs opening just to look.</summary>
    public static class EvdevDiscovery
    {
        public struct Candidate
        {
            public string EventPath; // /dev/input/eventN
            public string Name;      // kernel device name, e.g. "Microsoft X-Box 360 pad"
            public int EventNumber;

            public override string ToString() => $"{Name} ({EventPath})";
        }

        /// <summary>Rumble-capable gamepads, sorted by event number (roughly plug-in order).</summary>
        public static List<Candidate> FindRumbleDevices(string sysClassInput = "/sys/class/input", string devInput = "/dev/input")
        {
            var found = new List<Candidate>();
            if (!Directory.Exists(sysClassInput)) return found;

            foreach (string dir in Directory.GetDirectories(sysClassInput, "event*"))
            {
                string node = Path.GetFileName(dir);
                if (!int.TryParse(node.Substring("event".Length), NumberStyles.None, CultureInfo.InvariantCulture, out int number)) continue;

                string caps = Path.Combine(dir, "device", "capabilities");
                if (!HasBit(ReadTrimmed(Path.Combine(caps, "ff")), EvdevNative.FF_RUMBLE)) continue;
                // Gamepads report absolute axes (sticks, triggers). This skips odd non-pad FF devices.
                if (IsZero(ReadTrimmed(Path.Combine(caps, "abs")))) continue;

                found.Add(new Candidate
                {
                    EventPath = Path.Combine(devInput, node),
                    Name = ReadTrimmed(Path.Combine(dir, "device", "name")) ?? node,
                    EventNumber = number,
                });
            }
            found.Sort((a, b) => a.EventNumber.CompareTo(b.EventNumber));
            return found;
        }

        /// <summary>
        /// Whether a bit is set in a sysfs capability mask: space-separated hex words, most
        /// significant first, each one unsigned long wide (64 bits).
        /// </summary>
        public static bool HasBit(string mask, int bit)
        {
            if (string.IsNullOrWhiteSpace(mask)) return false;
            string[] words = mask.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int wordIndex = bit / 64;
            if (wordIndex >= words.Length) return false;
            string word = words[words.Length - 1 - wordIndex];
            if (!ulong.TryParse(word, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong value)) return false;
            return (value & (1UL << (bit % 64))) != 0;
        }

        static bool IsZero(string mask)
        {
            if (string.IsNullOrWhiteSpace(mask)) return true;
            foreach (string w in mask.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (ulong.TryParse(w, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong v) && v != 0) return false;
            return true;
        }

        static string ReadTrimmed(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path).Trim() : null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>
        /// Pick the evdev device for a gamepad by name. Names differ a little between SDL (what
        /// Unity reports) and the kernel, so this compares letters and digits only, either way round.
        /// </summary>
        public static int MatchByName(IList<Candidate> candidates, string unityName, ICollection<int> alreadyUsed)
        {
            string want = Normalize(unityName);
            if (want.Length == 0) return -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (alreadyUsed != null && alreadyUsed.Contains(i)) continue;
                string have = Normalize(candidates[i].Name);
                if (have.Length > 0 && (have == want || have.Contains(want) || want.Contains(have))) return i;
            }
            return -1;
        }

        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var chars = new System.Text.StringBuilder(s.Length);
            foreach (char c in s) if (char.IsLetterOrDigit(c)) chars.Append(char.ToLowerInvariant(c));
            return chars.ToString();
        }
    }
}
