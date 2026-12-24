using System.Collections.Generic;
using Downhill.Cars;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace Downhill.Controls
{
    /// <summary>One frame of a player's controls on foot, before their camera turns them into a direction.</summary>
    public struct OnFootControls
    {
        public float right, forward;
        /// <summary>Looking round: the mouse in pixels, and the right stick from -1 to 1.</summary>
        public float lookX, lookY, stickX, stickY;
        /// <summary>The sprint button itself. <see cref="SprintLatch"/> says whether that makes them sprint.</summary>
        public bool sprint, sprintPressed, sprintByPad;
        public bool jumpPressed, usePressed, useHeld;
        /// <summary>The emote wheel's button.</summary>
        public bool emotePressed, emoteHeld;
    }

    /// <summary>
    /// Driving input for this machine's player, keyboard and gamepad together, so either works at any moment.
    /// All of it goes through the Input System actions in <see cref="DriverProfile"/>, so every
    /// driving control can be rebound in the Controls screen (F11). Defaults:
    /// <list type="bullet">
    /// <item>Keyboard: WASD, Space handbrake and jump, E tow, R flip, Q lights, V talk, F get out, H horn, C view, X look back; or arrows, Right Ctrl, Right Shift, Backspace, slash, full stop, Enter, semicolon, quote, L.</item>
    /// <item>Gamepad (Xbox names; PlayStation and Switch pads use the same positions): RT accelerate,
    /// LT brake then reverse, left stick steer, A handbrake and jump, X tow rope, Y flip upright, RB lights, LB talk, B get out, press the left stick for the horn, the right one to look back, D-pad down for the view.</item>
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
#if ENABLE_INPUT_SYSTEM
            mouse = new MouseGate();
            device = new LastDevice();
            throwing = new ButtonTracker();
            pinging = new ButtonTracker();
            Throw = Ping = default;
            honk = new FreshHold();
            hornSounds = false;
#endif
            drivenFrame = walkedFrame = -10;
            ramp.Reset();
            rampedFrame = -1;
            menuClosedFrame = -1;
        }

        // When each set of controls was last asked for, which says whether they are driving or on foot. A key can do
        // something else in the other.
        static int drivenFrame = -10, walkedFrame = -10;

        /// <summary>
        /// This frame's input.
        /// Tow, flip and lights are one-shots: true on exactly the frame the control is pressed, so call
        /// this from Update, once per frame.
        /// </summary>
        public static CarInputState Read()
        {
#if ENABLE_INPUT_SYSTEM
            bool newFrame = Time.frameCount != drivenFrame, gotIn = Time.frameCount - drivenFrame > 1;
            drivenFrame = Time.frameCount;
            if (MenuOpen)
            {
                ramp.Reset();
                return new CarInputState { handbrake = true, talk = TalkHeld };
            }
            var s = Profile.Read(CurrentGamepad);
            EaseKeys(ref s);
            if (newFrame) hornSounds = honk.Tick(s.horn, gotIn); // on a gamepad it is the sprint button, still held in
            s.horn = hornSounds;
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
                ramp.Tick(s.steer, OnOff(p.steer), s.throttle, OnOff(p.throttle), SpeedOfCar(), Time.deltaTime);
            }
            s.steer = ramp.Steer;
            s.throttle = ramp.Throttle;
            s.keySteering = ramp.ByKeys;
        }

        /// <summary>Held by a key or a mouse button, which are only ever on or off.</summary>
        static bool OnOff(InputAction action) => action.activeControl?.device is Keyboard || action.activeControl?.device is Mouse;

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
            walkedFrame = Time.frameCount;
#if ENABLE_INPUT_SYSTEM
            if (MenuOpen) return default;
            return Profile.ReadOnFoot(CurrentGamepad, useMouse);
#else
            return default;
#endif
        }

        /// <summary>Only looking round, for a driver in first person. Steering is on the other stick.</summary>
        public static OnFootControls ReadLook(bool useMouse)
        {
#if ENABLE_INPUT_SYSTEM
            if (MenuOpen) return default;
            return Profile.ReadLook(CurrentGamepad, useMouse);
#else
            return default;
#endif
        }

#if ENABLE_INPUT_SYSTEM
        static MouseGate mouse = new MouseGate();
        static LastDevice device = new LastDevice();
        static ButtonTracker throwing = new ButtonTracker(), pinging = new ButtonTracker();
        static FreshHold honk = new FreshHold();
        static bool hornSounds;

        /// <summary>The player's controls, told whether mouse buttons count just now.</summary>
        static DriverProfile Profile
        {
            get
            {
                var p = ControlBindings.Driver;
                p.mouseLive = mouse.Open && !MenuOpen;
                return p;
            }
        }

        /// <summary>A mouse button is down, or was pressed this frame.</summary>
        public static bool MouseDown
        {
            get
            {
                var m = Mouse.current;
                return m != null && (Used(m.leftButton) || Used(m.rightButton) || Used(m.middleButton) || Used(m.forwardButton) || Used(m.backButton));
            }
        }

        static bool Used(ButtonControl b) => b.isPressed || b.wasPressedThisFrame;

        /// <summary>Once a frame, from <see cref="DeviceWatch"/>.</summary>
        internal static void Watch()
        {
            bool down = MouseDown;
            mouse.Tick(Cursor.lockState == CursorLockMode.Locked && !MenuOpen, down);

            var keys = Keyboard.current;
            bool desk = down || keys != null && keys.anyKey.wasPressedThisFrame || Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 16f;
            var pad = CurrentGamepad;
            bool onPad = false;
            if (pad != null)
            {
                var controls = pad.allControls;
                // Sticks and triggers count as buttons once they are half way, so one that drifts doesn't.
                for (int i = 0; i < controls.Count && !onPad; i++) onPad = controls[i] is ButtonControl b && b.wasPressedThisFrame;
            }
            device.Tick(desk, onPad, pad != null);

            var p = Profile;
            var t = p.Button(pad, p.throwIt);
            Throw = throwing.Tick(t.down, t.pressed, MenuOpen || Time.frameCount - walkedFrame > 1); // it is the lights while driving
            var g = p.Button(pad, p.ping);
            Ping = pinging.Tick(g.down, g.pressed, MenuOpen);
        }

        /// <summary>The throw / drop button, on foot or as a passenger. Never pressed while driving.</summary>
        public static ButtonState Throw { get; private set; }

        /// <summary>The ping button. PingControls acts on it.</summary>
        public static ButtonState Ping { get; private set; }

        /// <summary>The button that switches between first and third person.</summary>
        public static bool ViewPressed => !MenuOpen && Profile.ViewPressed(CurrentGamepad);

        /// <summary>The look back button, driving or on foot.</summary>
        public static bool LookBackHeld => !MenuOpen && Profile.LookBackHeld(CurrentGamepad);

        /// <summary>The talk button, which also works on foot.</summary>
        public static bool TalkHeld => Profile.TalkHeld(CurrentGamepad);

        /// <summary>The flip button, driving or on foot. Held for long enough it asks to be put back on the trail.</summary>
        public static bool FlipHeld => !MenuOpen && Profile.FlipHeld(CurrentGamepad);

        /// <summary>A gamepad was used more recently than the keyboard and mouse.</summary>
        public static bool OnGamepad => device.Family == DeviceFamily.Gamepad;

        /// <summary>What to press for an action, on the device used last. If it has nothing there, on the other.</summary>
        static string Help(InputAction action)
        {
            var p = ControlBindings.Driver;
            string shown = p.Display(action, device.Family);
            return shown != "(none)" ? shown : p.Display(action, OnGamepad ? DeviceFamily.Keyboard : DeviceFamily.Gamepad);
        }

        /// <summary>
        /// What to press for an action, by its name in DriverProfile, on the device used last and no other. Null if it
        /// has nothing there.
        /// </summary>
        public static string HintKey(string action)
        {
            var p = ControlBindings.Driver;
            string shown = p.Display(p.Action(action), device.Family);
            return shown != "(none)" ? shown : null;
        }

        public static string ViewHelp() => Help(ControlBindings.Driver.view);
        public static string FlipHelp() => Help(ControlBindings.Driver.flip);
        /// <summary>What to press to get in or out.</summary>
        public static string UseHelp() => Help(ControlBindings.Driver.use);
        /// <summary>For jumping, and for a passenger to grab the wheel.</summary>
        public static string JumpHelp() => Help(ControlBindings.Driver.jump);
        public static string HornHelp() => Help(ControlBindings.Driver.horn);
        public static string ThrowHelp() => Help(ControlBindings.Driver.throwIt);
        /// <summary>What to press to emote, or with full arms to turn what they carry.</summary>
        public static string EmoteHelp() => Help(ControlBindings.Driver.emote);
        public static string PingHelp() => Help(ControlBindings.Driver.ping);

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

        /// <summary>The button that opens and closes the run's screens.</summary>
        public static bool MenuPressed => Profile.MenuPressed(CurrentGamepad);

        public static string MenuHelp() => Help(ControlBindings.Driver.menu);

        /// <summary>Whichever gamepad was used last, or null.</summary>
        public static Gamepad CurrentGamepad => Gamepad.current;

        /// <summary>Live help line for the keyboard, e.g. "W accelerate, S brake/reverse, A/D steer, ...".</summary>
        public static string KeyboardHelp() => ControlBindings.Driver.Describe(DeviceFamily.Keyboard);

        /// <summary>Live help line for the gamepad.</summary>
        public static string GamepadHelp() => "Gamepad: " + ControlBindings.Driver.Describe(DeviceFamily.Gamepad);
#else
        public static ButtonState Throw => default;
        public static ButtonState Ping => default;
        public static bool LookBackHeld => false;
        public static bool OnGamepad => false;
        public static bool TalkHeld => false;
        public static bool FlipHeld => false;
        public static string FlipHelp() => "";
        public static string HintKey(string action) => null;
        public static bool EscapePressed => false;
        public static int NumberPressed(int most) => 0;
        public static string UseHelp() => "";
        public static string JumpHelp() => "";
        public static string HornHelp() => "";
        public static string ThrowHelp() => "";
        public static string EmoteHelp() => "";
        public static string PingHelp() => "";
        public static bool MenuPressed => false;
        public static string MenuHelp() => "";
        public static bool ViewPressed => false;
        public static string ViewHelp() => "";
        public static string KeyboardHelp() => "driving needs the Input System package";
        public static string GamepadHelp() => "";
#endif
    }
}
