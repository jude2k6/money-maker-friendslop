using System;
using System.Collections.Generic;
using System.Globalization;

namespace Downhill.Settings
{
    /// <summary>How the game is put on the screen: filling it or in a window, and how many pixels it is drawn with.</summary>
    public struct ScreenChoice : IEquatable<ScreenChoice>
    {
        public bool window;
        public int width, height;

        public ScreenChoice(bool window, int width, int height)
        {
            this.window = window;
            this.width = width;
            this.height = height;
        }

        public bool Equals(ScreenChoice o) => window == o.window && width == o.width && height == o.height;

        public string Write() => string.Format(CultureInfo.InvariantCulture, "{0},{1},{2}", window ? 1 : 0, width, height);

        /// <summary>False for anything that couldn't be shown.</summary>
        public static bool TryRead(string text, out ScreenChoice choice)
        {
            choice = default;
            var parts = (text ?? "").Split(',');
            if (parts.Length != 3 || !int.TryParse(parts[0], out int window) || !int.TryParse(parts[1], out int width) || !int.TryParse(parts[2], out int height)) return false;
            if (width < DisplayRules.LeastWidth || height < DisplayRules.LeastHeight || width > DisplayRules.Most || height > DisplayRules.Most) return false;
            choice = new ScreenChoice(window != 0, width, height);
            return true;
        }
    }

    /// <summary>The sums behind the display settings. Free of Unity, so tested.</summary>
    public static class DisplayRules
    {
        public const int LeastWidth = 640, LeastHeight = 480, Most = 16384;
        /// <summary>Frames per second to hold the game to. 0 holds it to none.</summary>
        public static readonly int[] FrameCaps = { 30, 60, 120, 144, 0 };
        /// <summary>A change that isn't confirmed in this long is undone, as it may have left nothing to see.</summary>
        public const float ConfirmSeconds = 15f;

        // For a window, and for systems that only report the size of the screen, as some do on Wayland.
        static readonly (int w, int h)[] Common =
        {
            (1024, 768), (1280, 720), (1280, 800), (1366, 768), (1440, 900), (1600, 900), (1680, 1050),
            (1920, 1080), (1920, 1200), (2560, 1080), (2560, 1440), (2560, 1600), (3440, 1440), (3840, 2160),
        };

        public static int FrameCap(int saved) => Array.IndexOf(FrameCaps, saved) >= 0 ? saved : 0;
        public static string FrameCapName(int cap) => cap == 0 ? "None" : cap.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// The sizes to pick from, smallest first: the system's and the common ones that fit the screen, the screen's
        /// own, and the one in use. A window is never as big as the screen, or its edges would be off it.
        /// </summary>
        public static List<(int w, int h)> Sizes(IEnumerable<(int w, int h)> reported, (int w, int h) screen, (int w, int h) now, bool window)
        {
            var sizes = new List<(int w, int h)>();
            void Add((int w, int h) s)
            {
                if (s.w < LeastWidth || s.h < LeastHeight || s.w > screen.w || s.h > screen.h) return;
                if (window && s.w >= screen.w && s.h >= screen.h) return;
                if (!sizes.Contains(s)) sizes.Add(s);
            }
            foreach (var s in reported) Add(s);
            foreach (var s in Common) Add(s);
            Add(screen);
            if (!sizes.Contains(now) && now.w > 0 && now.h > 0 && (sizes.Count == 0 || !window)) sizes.Add(now);
            sizes.Sort((a, b) => a.w != b.w ? a.w.CompareTo(b.w) : a.h.CompareTo(b.h));
            return sizes;
        }

        /// <summary>The place in the list of this size, or else of the biggest that fits inside it.</summary>
        public static int Nearest(List<(int w, int h)> sizes, (int w, int h) wanted)
        {
            int best = sizes.IndexOf(wanted);
            if (best >= 0) return best;
            best = 0;
            for (int i = 0; i < sizes.Count; i++)
                if (sizes[i].w <= wanted.w && sizes[i].h <= wanted.h) best = i;
            return best;
        }
    }

    /// <summary>A display change waiting to be confirmed.</summary>
    public sealed class ScreenTrial
    {
        float deadline;
        public bool Running { get; private set; }
        /// <summary>What to go back to.</summary>
        public ScreenChoice Before { get; private set; }

        /// <param name="time">Seconds, from a clock that keeps going.</param>
        public void Begin(ScreenChoice before, float time)
        {
            // A second change before the first was kept still goes back to the last one that was.
            if (!Running) Before = before;
            Running = true;
            deadline = time + DisplayRules.ConfirmSeconds;
        }

        public int SecondsLeft(float time) => Running ? Math.Max(0, (int)Math.Ceiling(deadline - time)) : 0;
        /// <summary>Time is up, so it has to be undone.</summary>
        public bool Expired(float time) => Running && time >= deadline;
        public void End() => Running = false;
    }
}
