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
        public bool jumpPressed, usePressed;
    }

    /// <summary>
    /// Driving input for one player, keyboard and gamepad together, so either works at any moment.
    /// All of it goes through the Input System actions in <see cref="DriverProfile"/>, so every
    /// driving control can be rebound in the Controls screen (F11). Defaults:
    /// <list type="bullet">
    /// <item>Keyboard: WASD, Space handbrake, E tow, R flip, Q lights, V talk, F get out (Player 1); arrows, Right Ctrl, Right Shift, Backspace, slash, full stop, Enter (Player 2).</item>
    /// <item>Gamepad (Xbox names; PlayStation and Switch pads use the same positions): RT accelerate,
    /// LT brake then reverse, left stick or D-pad steer, A handbrake, X tow rope, Y flip upright, RB lights, LB talk, B get out.</item>
    /// </list>
    /// </summary>
    public static class DriverControls
    {
        /// <summary>Gamepad slot for "whichever gamepad was used last", for a player alone on their machine.</summary>
        public const int AnyGamepad = -1;

        /// <summary>Stick steering response: 1 is linear, higher gives finer control near the centre. Read live by <see cref="SteerCurveProcessor"/>.</summary>
        public static float SteerCurve = 1.6f;

        /// <summary>
        /// This frame's input for the player who drives with these keys and this gamepad slot.
        /// Tow, flip and lights are one-shots: true on exactly the frame the control is pressed, so call
        /// this from Update, once per car per frame.
        /// </summary>
        public static CarInputState Read(LocalCarInput.Scheme keys, int gamepadSlot)
        {
#if ENABLE_INPUT_SYSTEM
            return ControlBindings.For(keys).Read(GamepadFor(gamepadSlot));
#else
            return default;
#endif
        }

        /// <summary>The same player's controls while they are out of the car. Call once per frame from Update.</summary>
        public static OnFootControls ReadOnFoot(LocalCarInput.Scheme keys, int gamepadSlot, bool useMouse)
        {
#if ENABLE_INPUT_SYSTEM
            return ControlBindings.For(keys).ReadOnFoot(GamepadFor(gamepadSlot), useMouse);
#else
            return default;
#endif
        }

#if ENABLE_INPUT_SYSTEM
        public static bool EscapePressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;

        /// <summary>What to press to get in or out, on the keyboard and gamepad.</summary>
        public static string UseHelp(LocalCarInput.Scheme keys)
        {
            var p = ControlBindings.For(keys);
            return $"{p.Display(p.use, DeviceFamily.Keyboard)} or {p.Display(p.use, DeviceFamily.Gamepad)}";
        }

        /// <summary>The gamepad for a slot: AnyGamepad for the last one used, or 0, 1, ... for split-screen players.</summary>
        public static Gamepad GamepadFor(int slot)
        {
            if (slot < 0) return Gamepad.current;
            var all = Gamepad.all;
            return slot < all.Count ? all[slot] : null;
        }

        /// <summary>Live help line for one player's keyboard, e.g. "W accelerate, S brake/reverse, A/D steer, ...".</summary>
        public static string KeyboardHelp(LocalCarInput.Scheme keys) => ControlBindings.For(keys).Describe(DeviceFamily.Keyboard);

        /// <summary>Live help line for one player's gamepad.</summary>
        public static string GamepadHelp(LocalCarInput.Scheme keys) => "Gamepad: " + ControlBindings.For(keys).Describe(DeviceFamily.Gamepad);
#else
        public static bool EscapePressed => false;
        public static string UseHelp(LocalCarInput.Scheme keys) => "";
        public static string KeyboardHelp(LocalCarInput.Scheme keys) => "driving needs the Input System package";
        public static string GamepadHelp(LocalCarInput.Scheme keys) => "";
#endif
    }
}
