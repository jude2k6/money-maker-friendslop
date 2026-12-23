using Downhill.Cars;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Downhill.Controls
{
    /// <summary>One frame of a player's controls on foot, before their camera turns them into a direction.</summary>
    public struct OnFootControls
    {
        public float right, forward;
        /// <summary>Looking round: the mouse in pixels, and the right stick from -1 to 1.</summary>
        public float lookX, lookY, stickX, stickY;
        public bool sprint, jumpPressed, usePressed;
    }

    /// <summary>
    /// Driving input for this machine's player, keyboard and gamepad together, so either works at any moment.
    /// All of it goes through the Input System actions in <see cref="DriverProfile"/>, so every
    /// driving control can be rebound in the Controls screen (F11). Defaults:
    /// <list type="bullet">
    /// <item>Keyboard: WASD, Space handbrake, E tow, R flip, Q lights, V talk, F get out; or arrows, Right Ctrl, Right Shift, Backspace, slash, full stop, Enter.</item>
    /// <item>Gamepad (Xbox names; PlayStation and Switch pads use the same positions): RT accelerate,
    /// LT brake then reverse, left stick or D-pad steer, A handbrake, X tow rope, Y flip upright, RB lights, LB talk, B get out.</item>
    /// </list>
    /// </summary>
    public static class DriverControls
    {
        /// <summary>Stick steering response: 1 is linear, higher gives finer control near the centre. Read live by <see cref="SteerCurveProcessor"/>.</summary>
        public static float SteerCurve = 1.6f;

        /// <summary>
        /// This frame's input.
        /// Tow, flip and lights are one-shots: true on exactly the frame the control is pressed, so call
        /// this from Update, once per frame.
        /// </summary>
        public static CarInputState Read()
        {
#if ENABLE_INPUT_SYSTEM
            return ControlBindings.Driver.Read(CurrentGamepad);
#else
            return default;
#endif
        }

        /// <summary>The controls while they are out of the car. Call once per frame from Update.</summary>
        public static OnFootControls ReadOnFoot(bool useMouse)
        {
#if ENABLE_INPUT_SYSTEM
            return ControlBindings.Driver.ReadOnFoot(CurrentGamepad, useMouse);
#else
            return default;
#endif
        }

#if ENABLE_INPUT_SYSTEM
        /// <summary>The talk button, which also works on foot.</summary>
        public static bool TalkHeld => ControlBindings.Driver.TalkHeld(CurrentGamepad);

        public static bool EscapePressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;

        /// <summary>What to press to get in or out, on the keyboard and gamepad.</summary>
        public static string UseHelp()
        {
            var p = ControlBindings.Driver;
            return $"{p.Display(p.use, DeviceFamily.Keyboard)} or {p.Display(p.use, DeviceFamily.Gamepad)}";
        }

        /// <summary>Whichever gamepad was used last, or null.</summary>
        public static Gamepad CurrentGamepad => Gamepad.current;

        /// <summary>Live help line for the keyboard, e.g. "W accelerate, S brake/reverse, A/D steer, ...".</summary>
        public static string KeyboardHelp() => ControlBindings.Driver.Describe(DeviceFamily.Keyboard);

        /// <summary>Live help line for the gamepad.</summary>
        public static string GamepadHelp() => "Gamepad: " + ControlBindings.Driver.Describe(DeviceFamily.Gamepad);
#else
        public static bool TalkHeld => false;
        public static bool EscapePressed => false;
        public static string UseHelp() => "";
        public static string KeyboardHelp() => "driving needs the Input System package";
        public static string GamepadHelp() => "";
#endif
    }
}
