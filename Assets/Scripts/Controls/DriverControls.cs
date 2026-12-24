using System.Collections.Generic;
using Downhill.Cars;
using UnityEngine;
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
        /// <summary>The emote wheel's button.</summary>
        public bool emotePressed, emoteHeld;
    }

    /// <summary>
    /// Driving input for this machine's player, keyboard and gamepad together, so either works at any moment.
    /// All of it goes through the Input System actions in <see cref="DriverProfile"/>, so every
    /// driving control can be rebound in the Controls screen (F11). Defaults:
    /// <list type="bullet">
    /// <item>Keyboard: WASD, Space handbrake, E tow, R flip, Q lights, V talk, F get out, H horn, C view; or arrows, Right Ctrl, Right Shift, Backspace, slash, full stop, Enter, semicolon, quote.</item>
    /// <item>Gamepad (Xbox names; PlayStation and Switch pads use the same positions): RT accelerate,
    /// LT brake then reverse, left stick or D-pad steer, A handbrake, X tow rope, Y flip upright, RB lights, LB talk, B get out, press the right stick for the horn, D-pad down for the view.</item>
    /// </list>
    /// </summary>
    public static class DriverControls
    {
        /// <summary>Stick steering response: 1 is linear, higher gives finer control near the centre. Read live by <see cref="SteerCurveProcessor"/>.</summary>
        public static float SteerCurve = 1.6f;

        static readonly HashSet<object> menus = new HashSet<object>(); // the ones that are open
        static int menuClosedFrame = -1;

        /// <summary>
        /// A menu has the controls. The car holds its handbrake and a walker stands still, but talking
        /// still works. Stays true for the rest of the frame it closes in, or the button that closed it would also
        /// get the player out of their car.
        /// </summary>
        public static bool MenuOpen => menus.Count > 0 || Time.frameCount == menuClosedFrame;

        /// <summary>Says whether this menu is open. One can be opened from another, so each speaks for itself.</summary>
        public static void SetMenuOpen(object menu, bool open)
        {
            if (open) menus.Add(menu);
            else if (menus.Remove(menu)) menuClosedFrame = Time.frameCount;
        }

        // Static state survives play sessions when domain reload is off in the editor.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            menus.Clear();
            ramp.Reset();
            rampedFrame = -1;
            menuClosedFrame = -1;
        }

        /// <summary>
        /// This frame's input.
        /// Tow, flip and lights are one-shots: true on exactly the frame the control is pressed, so call
        /// this from Update, once per frame.
        /// </summary>
        public static CarInputState Read()
        {
#if ENABLE_INPUT_SYSTEM
            if (MenuOpen)
            {
                ramp.Reset();
                return new CarInputState { handbrake = true, talk = TalkHeld };
            }
            var s = ControlBindings.Driver.Read(CurrentGamepad);
            EaseKeys(ref s);
            return s;
#else
            return default;
#endif
        }

        static readonly KeyRamp ramp = new KeyRamp();
        static int rampedFrame = -1;

#if ENABLE_INPUT_SYSTEM
        /// <summary>Moves the ramps on once a frame, however many ask. After a while on foot they start afresh.</summary>
        static void EaseKeys(ref CarInputState s)
        {
            if (Time.frameCount != rampedFrame)
            {
                if (Time.frameCount - rampedFrame > 1) ramp.Reset();
                rampedFrame = Time.frameCount;
                var p = ControlBindings.Driver;
                ramp.Tick(s.steer, p.steer.activeControl?.device is Keyboard, s.throttle, p.throttle.activeControl?.device is Keyboard, SpeedOfCar(), Time.deltaTime);
            }
            s.steer = ramp.Steer;
            s.throttle = ramp.Throttle;
            s.keySteering = ramp.ByKeys;
        }

        /// <summary>The forward speed of the car this player drives, whoever's it is.</summary>
        static float SpeedOfCar()
        {
            foreach (var car in CarController.All)
                if (!car.Driverless && car.TryGetComponent(out Haptics.CarHaptics haptics) && haptics.locallyDriven) return car.ForwardSpeed;
            return 0f;
        }
#endif

        /// <summary>The controls while they are out of the car. Call once per frame from Update.</summary>
        public static OnFootControls ReadOnFoot(bool useMouse)
        {
#if ENABLE_INPUT_SYSTEM
            if (MenuOpen) return default;
            return ControlBindings.Driver.ReadOnFoot(CurrentGamepad, useMouse);
#else
            return default;
#endif
        }

        /// <summary>Only looking round, for a driver in first person. Steering is on the other stick.</summary>
        public static OnFootControls ReadLook(bool useMouse)
        {
#if ENABLE_INPUT_SYSTEM
            if (MenuOpen) return default;
            return ControlBindings.Driver.ReadLook(CurrentGamepad, useMouse);
#else
            return default;
#endif
        }

#if ENABLE_INPUT_SYSTEM
        /// <summary>The button that switches between first and third person.</summary>
        public static bool ViewPressed => !MenuOpen && ControlBindings.Driver.ViewPressed(CurrentGamepad);

        public static string ViewHelp()
        {
            var p = ControlBindings.Driver;
            return $"{p.Display(p.view, DeviceFamily.Keyboard)} or {p.Display(p.view, DeviceFamily.Gamepad)}";
        }

        /// <summary>The talk button, which also works on foot.</summary>
        public static bool TalkHeld => ControlBindings.Driver.TalkHeld(CurrentGamepad);

        /// <summary>The flip button, driving or on foot. Held for long enough it asks to be put back on the trail.</summary>
        public static bool FlipHeld => !MenuOpen && ControlBindings.Driver.FlipHeld(CurrentGamepad);

        public static string FlipHelp()
        {
            var p = ControlBindings.Driver;
            return $"{p.Display(p.flip, DeviceFamily.Keyboard)} or {p.Display(p.flip, DeviceFamily.Gamepad)}";
        }

        public static bool EscapePressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;

        /// <summary>The number key pressed this frame, from 1 to the most given, or 0. Fixed keys, for picking from a list.</summary>
        public static int NumberPressed(int most)
        {
            var k = Keyboard.current;
            if (k != null)
                for (int i = 1; i <= Mathf.Min(most, 9); i++)
                    if (k[Key.Digit1 + (i - 1)].wasPressedThisFrame) return i;
            return 0;
        }

        /// <summary>What to press to get in or out, on the keyboard and gamepad.</summary>
        public static string UseHelp()
        {
            var p = ControlBindings.Driver;
            return $"{p.Display(p.use, DeviceFamily.Keyboard)} or {p.Display(p.use, DeviceFamily.Gamepad)}";
        }

        /// <summary>The handbrake's button, which on foot is for jumping and for a passenger grabs the wheel.</summary>
        public static string JumpHelp()
        {
            var p = ControlBindings.Driver;
            return $"{p.Display(p.handbrake, DeviceFamily.Keyboard)} or {p.Display(p.handbrake, DeviceFamily.Gamepad)}";
        }

        public static string HornHelp()
        {
            var p = ControlBindings.Driver;
            return $"{p.Display(p.horn, DeviceFamily.Keyboard)} or {p.Display(p.horn, DeviceFamily.Gamepad)}";
        }

        /// <summary>The button that opens and closes the run's screens.</summary>
        public static bool MenuPressed => ControlBindings.Driver.MenuPressed(CurrentGamepad);

        public static string MenuHelp()
        {
            var p = ControlBindings.Driver;
            return $"{p.Display(p.menu, DeviceFamily.Keyboard)} or {p.Display(p.menu, DeviceFamily.Gamepad)}";
        }

        /// <summary>Whichever gamepad was used last, or null.</summary>
        public static Gamepad CurrentGamepad => Gamepad.current;

        /// <summary>Live help line for the keyboard, e.g. "W accelerate, S brake/reverse, A/D steer, ...".</summary>
        public static string KeyboardHelp() => ControlBindings.Driver.Describe(DeviceFamily.Keyboard);

        /// <summary>Live help line for the gamepad.</summary>
        public static string GamepadHelp() => "Gamepad: " + ControlBindings.Driver.Describe(DeviceFamily.Gamepad);
#else
        public static bool TalkHeld => false;
        public static bool FlipHeld => false;
        public static string FlipHelp() => "";
        public static bool EscapePressed => false;
        public static int NumberPressed(int most) => 0;
        public static string UseHelp() => "";
        public static string JumpHelp() => "";
        public static string HornHelp() => "";
        public static bool MenuPressed => false;
        public static string MenuHelp() => "";
        public static bool ViewPressed => false;
        public static string ViewHelp() => "";
        public static string KeyboardHelp() => "driving needs the Input System package";
        public static string GamepadHelp() => "";
#endif
    }
}
