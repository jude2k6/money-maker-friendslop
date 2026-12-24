using System;

namespace Downhill.OnFoot
{
    /// <summary>
    /// Pointing at one of a few things set out in a circle, with the mouse or the right stick. The emote wheel and the
    /// ping button's choices are both one of these, and only one is ever open. Plain C#, so it is tested.
    /// </summary>
    public class ChoiceWheel
    {
        const float Reach = 120f, DeadZone = 30f; // mouse pixels

        static ChoiceWheel latest; // the one opened last

        float x, y;

        public bool IsOpen { get; private set; }

        /// <summary>One of them is open, whoever's it is.</summary>
        public static bool AnyOpen => latest != null && latest.IsOpen;

        /// <summary>Closes whichever is open, without picking. False if none was.</summary>
        public static bool Dismiss()
        {
            bool was = AnyOpen;
            latest?.Close();
            latest = null;
            return was;
        }

        /// <summary>Opens it, pointing at nothing yet.</summary>
        public void Open()
        {
            IsOpen = true;
            latest = this;
            x = y = 0f;
        }

        public void Close() => IsOpen = false;

        /// <summary>Mouse movement in pixels, and the stick from -1 to 1. Up is positive for both.</summary>
        public void Point(float mouseX, float mouseY, float stickX, float stickY)
        {
            x += mouseX;
            y += mouseY;
            // Pushing the stick says where outright, and letting it spring back keeps that.
            if (stickX * stickX + stickY * stickY > 0.25f) { x = stickX * Reach; y = stickY * Reach; }
            float length = (float)Math.Sqrt(x * x + y * y);
            if (length > Reach) { x *= Reach / length; y *= Reach / length; }
        }

        /// <summary>Which one is pointed at, clockwise from the top, or -1 for none.</summary>
        public int Pointed(int count)
        {
            if (x * x + y * y < DeadZone * DeadZone) return -1;
            double turn = Math.Atan2(x, y) / (2 * Math.PI); // clockwise from the top
            return ((int)Math.Round(turn * count) + count) % count;
        }
    }
}
