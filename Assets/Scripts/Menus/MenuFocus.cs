using System;
using System.Collections.Generic;

namespace Downhill.Menus
{
    /// <summary>Where one button is, in pixels with y down.</summary>
    public struct MenuSpot
    {
        public float x, y, width, height;

        public MenuSpot(float x, float y, float width, float height)
        {
            this.x = x;
            this.y = y;
            this.width = width;
            this.height = height;
        }
    }

    /// <summary>Which button the keyboard or gamepad is on. Free of Unity, so it can be tested.</summary>
    public static class MenuFocus
    {
        /// <summary>
        /// The button to go to from this one, or the same one if there is nothing that way. Up and down go to the
        /// nearest row, then to whatever is most in line. Left and right stay in the row.
        /// </summary>
        public static int Move(IReadOnlyList<MenuSpot> spots, int from, int dx, int dy)
        {
            if (spots.Count == 0 || (dx == 0 && dy == 0)) return from;
            if (from < 0 || from >= spots.Count) return 0;
            var a = spots[from];
            int best = from;
            float least = float.MaxValue;
            for (int i = 0; i < spots.Count; i++)
            {
                var b = spots[i];
                bool sameRow = b.y < a.y + a.height && a.y < b.y + b.height;
                if (i == from || sameRow == (dy != 0)) continue;
                float across = b.x + b.width / 2f - a.x - a.width / 2f, down = b.y + b.height / 2f - a.y - a.height / 2f;
                float ahead = dy != 0 ? down * dy : across * dx;
                if (ahead <= 0f) continue;
                float gap = Math.Max(0f, Math.Max(b.x - a.x - a.width, a.x - b.x - b.width));
                // Far smaller than a row, so a nearer row always wins.
                float cost = dy != 0 ? ahead + gap * 0.005f + Math.Abs(across) * 0.001f : ahead;
                if (cost >= least) continue;
                least = cost;
                best = i;
            }
            return best;
        }

        /// <summary>
        /// Stays on the same button when others appear or go. If it is the one that went, stays at the same place in the list.
        /// </summary>
        public static int Keep(IReadOnlyList<string> labels, string label, int index)
        {
            if (labels.Count == 0) return 0;
            if (index >= 0 && index < labels.Count && labels[index] == label) return index;
            for (int i = 0; i < labels.Count; i++) if (labels[i] == label) return i;
            return Math.Max(0, Math.Min(index, labels.Count - 1));
        }

        /// <summary>How far to scroll so that something this tall, this far down the page, can be seen.</summary>
        public static float Reveal(float scroll, float view, float y, float height)
        {
            if (view <= 0f) return scroll;
            if (y + height > scroll + view) scroll = y + height - view;
            return Math.Max(0f, Math.Min(scroll, y));
        }
    }

    /// <summary>
    /// Keeps a press that was meant for something else from working a menu too: the one that opened it, closed the
    /// screen over it, or was just bound to an action. Once shut, it stays shut until everything has been let go.
    /// </summary>
    public sealed class MenuGate
    {
        bool shut;

        public void Shut() => shut = true;

        /// <summary>Whether to listen this frame. Call once a frame.</summary>
        /// <param name="held">Any menu control is down.</param>
        public bool IsOpen(bool held)
        {
            bool was = shut;
            if (!held) shut = false; // from the next frame, as a quick tap can be over within this one
            return !was;
        }
    }

    /// <summary>Turns holding a direction into steps: one at once, then more after a pause.</summary>
    public sealed class MenuRepeat
    {
        public const float FirstDelay = 0.4f, NextDelay = 0.12f;

        int held;
        float next;

        /// <param name="direction">-1, 0 or 1: what is held now.</param>
        /// <param name="time">Seconds, from any clock that keeps going.</param>
        public int Step(int direction, float time)
        {
            if (direction != held)
            {
                held = direction;
                next = time + FirstDelay;
                return direction;
            }
            if (direction == 0 || time < next) return 0;
            next = time + NextDelay;
            return direction;
        }
    }
}
