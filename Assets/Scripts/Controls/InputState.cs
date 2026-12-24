namespace Downhill.Controls
{
    // The arithmetic of buttons, kept free of UnityEngine so Tools/run-tests.sh can check it outside the editor.

    /// <summary>One frame of one button.</summary>
    public struct ButtonState
    {
        /// <summary>Went down this frame. A tap can be pressed and released in the same one.</summary>
        public bool pressed;
        public bool held;
        /// <summary>Let go of by the player, this frame.</summary>
        public bool released;
        /// <summary>Taken from them this frame by a menu, which isn't letting go: whatever was building up is off.</summary>
        public bool cancelled;
    }

    /// <summary>Follows one button from frame to frame.</summary>
    public sealed class ButtonTracker
    {
        bool held, waiting; // for it to come up after a menu

        /// <param name="down">It is down.</param>
        /// <param name="tapped">It was pressed this frame, even if it is up again.</param>
        /// <param name="taken">A menu has the controls.</param>
        public ButtonState Tick(bool down, bool tapped, bool taken)
        {
            var s = new ButtonState();
            if (taken)
            {
                s.cancelled = held;
                held = false;
                waiting = true;
                return s;
            }
            if (waiting && down && !tapped) return s;
            waiting = false;
            s.pressed = !held && (down || tapped);
            s.released = (held || s.pressed) && !down;
            s.held = held = down;
            return s;
        }
    }

    /// <summary>A button that is held to do something, but was something else a moment ago: it must be let go of first.</summary>
    public sealed class FreshHold
    {
        bool waiting;

        /// <param name="held">It is down.</param>
        /// <param name="fresh">What it does has only just come into play, such as the horn on getting into a car.</param>
        /// <returns>Down, and meant for this.</returns>
        public bool Tick(bool held, bool fresh)
        {
            waiting = held && (waiting || fresh);
            return held && !waiting;
        }
    }

    /// <summary>
    /// Whether mouse buttons count. Only while the mouse is held for looking round, and only once every button has been
    /// seen up since it was: the click that closed a screen, skipped a replay or brought the mouse back does nothing else.
    /// </summary>
    public sealed class MouseGate
    {
        public bool Open { get; private set; }

        /// <summary>Call once a frame.</summary>
        /// <param name="captured">The mouse is held, and no screen has the controls.</param>
        /// <param name="anyButton">A mouse button is down, or was pressed this frame.</param>
        public void Tick(bool captured, bool anyButton)
        {
            if (!captured) Open = false;
            else if (!anyButton) Open = true;
        }
    }

    /// <summary>Which kind of device the player touched last, so that prompts name its buttons.</summary>
    public sealed class LastDevice
    {
        public DeviceFamily Family { get; private set; } = DeviceFamily.Keyboard;

        /// <summary>Call once a frame. Where both were used, it stays as it was.</summary>
        public void Tick(bool keyboardOrMouse, bool gamepad, bool gamepadThere)
        {
            if (!gamepadThere) Family = DeviceFamily.Keyboard;
            else if (keyboardOrMouse != gamepad) Family = gamepad ? DeviceFamily.Gamepad : DeviceFamily.Keyboard;
        }
    }

    /// <summary>How the sprint button works. The numbers are saved, so they don't change.</summary>
    public enum SprintMode
    {
        /// <summary>Keys are held; a gamepad's click stays on, as holding a stick in while steering with it is awkward.</summary>
        Usual,
        Hold,
        Toggle,
    }

    /// <summary>Whether someone on foot is sprinting. A sprint that was switched on ends by itself. Placeholder numbers.</summary>
    public sealed class SprintLatch
    {
        /// <summary>Seconds of standing still that count as having stopped, so that changing direction doesn't.</summary>
        public const float StoppedAfter = 0.15f;
        /// <summary>Switched on while standing, how long it waits for them to set off.</summary>
        public const float SetOffWithin = 1f;

        bool on, moved;
        float still;

        public void End() => on = false;

        /// <param name="held">The button is down.</param>
        /// <param name="pressed">It went down this frame.</param>
        /// <param name="moving">They are walking.</param>
        /// <param name="ended">Something else ends it: a menu, a fall or a seat.</param>
        /// <returns>Sprinting.</returns>
        public bool Tick(SprintMode mode, bool held, bool pressed, bool byPad, bool moving, bool ended, float dt)
        {
            bool switches = mode == SprintMode.Toggle || mode == SprintMode.Usual && byPad;
            if (pressed && switches)
            {
                on = !on;
                moved = false;
                still = 0f;
            }
            if (moving) { moved = true; still = 0f; }
            else still += dt;
            if (ended || mode == SprintMode.Hold || still > (moved ? StoppedAfter : SetOffWithin)) on = false;
            return on || held && mode != SprintMode.Toggle;
        }
    }
}
