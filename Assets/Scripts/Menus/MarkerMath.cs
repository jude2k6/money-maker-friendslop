using System;
using System.Collections.Generic;
using Downhill.Rules.Run;

namespace Downhill.Menus
{
    /// <summary>A rectangle on the screen, from its top left corner.</summary>
    public struct Box
    {
        public float x, y, wide, tall;

        public Box(float x, float y, float wide, float tall) { this.x = x; this.y = y; this.wide = wide; this.tall = tall; }

        public bool Overlaps(in Box o) => x < o.x + o.wide && o.x < x + wide && y < o.y + o.tall && o.y < y + tall;
    }

    /// <summary>Where something is that isn't in view.</summary>
    public enum OutOfView { No, Left, Right, Above, Below }

    /// <summary>Where a ping's marker goes on the screen, what it says and what its picture looks like. Free of Unity, so it is tested.</summary>
    public static class MarkerMath
    {
        const float Gap = 2f;

        /// <summary>Which way to look for something.</summary>
        /// <param name="viewX">Across the screen from 0 to 1, and up it. Means nothing behind the camera.</param>
        /// <param name="toTheRight">It is right of the camera, in front or behind.</param>
        public static OutOfView Where(float viewX, float viewY, bool inFront, bool toTheRight)
        {
            if (!inFront || !(viewX >= 0f && viewX <= 1f)) return toTheRight ? OutOfView.Right : OutOfView.Left;
            return viewY > 1f ? OutOfView.Above : viewY < 0f ? OutOfView.Below : OutOfView.No;
        }

        /// <summary>
        /// Finds a marker its place: over the point, or at the screen's edge if that is out of view, and above or else below
        /// whatever is there already.
        /// </summary>
        /// <param name="area">Where markers may be.</param>
        /// <returns>False if there is no room, so it is better left out than printed over something.</returns>
        public static bool Place(float viewX, float viewY, OutOfView side, float width, float height, float wide, float tall, in Box area, IReadOnlyList<Box> taken, out Box box)
        {
            float x = side == OutOfView.Left ? 0f : side == OutOfView.Right ? width : viewX * width;
            // Behind the camera, up and down mean nothing. Beside it they do.
            float y = side == OutOfView.Left || side == OutOfView.Right ? height / 2f : (1f - viewY) * height;
            float lowest = area.y + area.tall - tall;
            box = new Box(Between(x - wide / 2f, area.x, area.x + area.wide - wide), Between(y - tall, area.y, lowest), wide, tall);
            float from = box.y;
            while (Hits(box, taken, out var up))
            {
                box.y = up.y - tall - Gap;
                if (box.y >= area.y) continue;
                box.y = from;
                while (Hits(box, taken, out var down))
                {
                    box.y = down.y + down.tall + Gap;
                    if (box.y > lowest) return false;
                }
                return true;
            }
            return true;
        }

        static bool Hits(in Box box, IReadOnlyList<Box> taken, out Box what)
        {
            for (int i = 0; i < taken.Count; i++)
                if (box.Overlaps(taken[i])) { what = taken[i]; return true; }
            what = default;
            return false;
        }

        static float Between(float v, float least, float most) => Math.Max(least, Math.Min(Math.Max(least, most), v));

        /// <summary>What it says: its meaning, how far it is, which way if it is out of view, and who placed it.</summary>
        public static string Label(PingMeaning meaning, float metres, string who, OutOfView side)
        {
            string says = PingRules.Words(meaning) + "  " + TagRules.Distance(metres);
            switch (side)
            {
                case OutOfView.Left: says = "<  " + says; break;
                case OutOfView.Right: says += "  >"; break;
                case OutOfView.Above: says += "  ^"; break;
                case OutOfView.Below: says += "  v"; break;
            }
            return says + "\n" + who;
        }

        /// <summary>
        /// How far a point of the picture is from its lines, both from -1 to 1 with up positive. Each meaning has a shape
        /// of its own, so that they can be told apart without their colours: a ring with a dot, a tick, a cross and a hook.
        /// </summary>
        public static float FromLines(PingMeaning meaning, float x, float y)
        {
            switch (meaning)
            {
                case PingMeaning.Look: return Math.Min(Math.Abs(Length(x, y) - 0.62f), Math.Max(0f, Length(x, y) - 0.1f));
                case PingMeaning.GoodLine: return Math.Min(FromLine(x, y, -0.65f, 0f, -0.2f, -0.5f), FromLine(x, y, -0.2f, -0.5f, 0.65f, 0.55f));
                case PingMeaning.Avoid: return Math.Min(FromLine(x, y, -0.6f, -0.6f, 0.6f, 0.6f), FromLine(x, y, -0.6f, 0.6f, 0.6f, -0.6f));
                case PingMeaning.Tow:
                    float eye = Math.Abs(Length(x, y - 0.55f) - 0.17f), shank = FromLine(x, y, 0f, 0.36f, 0f, 0.1f);
                    // From the shank round the right side and underneath, up to the point on the left.
                    float cx = x, cy = y + 0.3f;
                    bool open = cx < 0f && cy > 0f;
                    float bend = open ? Math.Min(Length(cx + 0.4f, cy), Length(cx, cy - 0.4f)) : Math.Abs(Length(cx, cy) - 0.4f);
                    return Math.Min(Math.Min(eye, shank), bend);
                default: throw new ArgumentOutOfRangeException(nameof(meaning));
            }
        }

        static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);

        static float FromLine(float x, float y, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            float along = Between(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy), 0f, 1f);
            return Length(x - ax - along * dx, y - ay - along * dy);
        }
    }
}
