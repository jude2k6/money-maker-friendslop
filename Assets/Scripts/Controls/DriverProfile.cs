#if ENABLE_INPUT_SYSTEM
using System.Collections.Generic;
using Downhill.Cars;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;

namespace Downhill.Controls
{
    /// <summary>
    /// One driving action: its name in the action map, the label the Controls screen shows, and
    /// whether a player must always have it bound (see <see cref="DriverProfile.Actions"/>).
    /// </summary>
    public sealed class DriveActionDef
    {
        public readonly string name;
        public readonly string label;
        public readonly bool required;
        public readonly InputActionType type;
        public readonly string controlType;

        public DriveActionDef(string name, string label, bool required, InputActionType type, string controlType)
        {
            this.name = name;
            this.label = label;
            this.required = required;
            this.type = type;
            this.controlType = controlType;
        }
    }

    /// <summary>One set of default keys. The player can use any of the sets.</summary>
    public sealed class KeyboardDefaults
    {
        /// <summary>Short tag used in the stable binding IDs. Never change it, or saved rebinds stop matching.</summary>
        public string tag;
        public string throttle, brake, steerLeft, steerRight, handbrake, tow, flip, lights, talk, use, sprint, emote, horn, view;

        public static readonly KeyboardDefaults Wasd = new KeyboardDefaults
        {
            tag = "wasd", throttle = "<Keyboard>/w", brake = "<Keyboard>/s", steerLeft = "<Keyboard>/a", steerRight = "<Keyboard>/d",
            handbrake = "<Keyboard>/space", tow = "<Keyboard>/e", flip = "<Keyboard>/r",
            lights = "<Keyboard>/q", talk = "<Keyboard>/v", use = "<Keyboard>/f", sprint = "<Keyboard>/leftShift",
            emote = "<Keyboard>/g", horn = "<Keyboard>/h", view = "<Keyboard>/c",
        };

        public static readonly KeyboardDefaults Arrows = new KeyboardDefaults
        {
            tag = "arrows", throttle = "<Keyboard>/upArrow", brake = "<Keyboard>/downArrow", steerLeft = "<Keyboard>/leftArrow",
            steerRight = "<Keyboard>/rightArrow", handbrake = "<Keyboard>/rightCtrl", tow = "<Keyboard>/rightShift", flip = "<Keyboard>/backspace",
            lights = "<Keyboard>/slash", talk = "<Keyboard>/period", use = "<Keyboard>/enter", sprint = "<Keyboard>/rightAlt",
            emote = "<Keyboard>/comma", horn = "<Keyboard>/semicolon", view = "<Keyboard>/quote",
        };
    }

    /// <summary>
    /// The player's driving controls: a code-built <see cref="InputActionAsset"/> with the
    /// driving actions, keyboard and gamepad bindings in the "Keyboard" and "Gamepad" binding
    /// groups (one control scheme each), and the devices they listen to.
    ///
    /// Bindings get stable IDs (<see cref="BindingRules.StableId"/>) because the Input System matches
    /// saved overrides to bindings by ID, and IDs made at runtime would otherwise be new every launch.
    /// </summary>
    public sealed class DriverProfile
    {
        public const string MapName = "Drive";
        public const string KeyboardGroup = "Keyboard";
        public const string GamepadGroup = "Gamepad";

        /// <summary>
        /// The driving actions, in the order the Controls screen lists them. <c>required</c> marks the
        /// ones a player can't drive without, so the Controls screen won't save while one is unbound:
        /// Throttle, Brake and Steer obviously, and Flip because without it a car on its roof is stuck.
        /// The rest are optional: driving still works without them.
        /// </summary>
        public static readonly DriveActionDef[] Actions =
        {
            new DriveActionDef("Throttle", "Accelerate / walk forward", required: true, InputActionType.Value, "Axis"),
            new DriveActionDef("Brake", "Brake / walk back", required: true, InputActionType.Value, "Axis"),
            new DriveActionDef("Steer", "Steer / walk sideways", required: true, InputActionType.Value, "Axis"),
            new DriveActionDef("Handbrake", "Handbrake / jump", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Tow", "Tie / untie tow rope", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Flip", "Flip upright (hold: get unstuck)", required: true, InputActionType.Button, "Button"),
            new DriveActionDef("Lights", "Lights on / off", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Talk", "Talk: CB, or voice on foot", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Use", "Get out / in", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Sprint", "Sprint on foot", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Menu", "Garage, cargo board and crew", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Emote", "Emote on foot (hold and point)", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Horn", "Horn", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("View", "First / third person", required: false, InputActionType.Button, "Button"),
        };

        /// <summary>Actions added after people had saved controls, whose default may be a key they gave to something else.</summary>
        public static readonly string[] AddedLater = { "Emote", "Horn", "View" };

        public static IEnumerable<ActionRule> Rules
        {
            get { foreach (var a in Actions) yield return new ActionRule(a.name, a.required); }
        }

        static readonly DeviceFamily[] BothFamilies = { DeviceFamily.Keyboard, DeviceFamily.Gamepad };

        /// <summary>Key in the save file. Never change it, or saved rebinds are lost.</summary>
        public readonly string id;
        public readonly InputActionAsset asset;
        public readonly InputActionMap map;
        public readonly InputAction throttle, brake, steer, handbrake, tow, flip, lights, talk, use, sprint, menu, emote, horn, view;

        /// <summary>True while an interactive rebind on this profile is listening, so reads don't re-enable it.</summary>
        public bool rebinding;

        Keyboard boundKeyboard;
        Gamepad boundPad;
        bool devicesSet;
        bool padSprint; // clicked on, until they stop

        public DriverProfile(string id, params KeyboardDefaults[] keyboards)
        {
            this.id = id;
            asset = ScriptableObject.CreateInstance<InputActionAsset>();
            asset.name = "DriverControls_" + id;
            asset.hideFlags = HideFlags.HideAndDontSave;
            asset.AddControlScheme(KeyboardGroup).WithBindingGroup(KeyboardGroup).WithRequiredDevice("<Keyboard>");
            asset.AddControlScheme(GamepadGroup).WithBindingGroup(GamepadGroup).WithRequiredDevice("<Gamepad>");
            map = asset.AddActionMap(MapName);

            InputAction Add(string name)
            {
                foreach (var def in Actions)
                    if (def.name == name) return map.AddAction(def.name, def.type, expectedControlLayout: def.controlType);
                throw new KeyNotFoundException(name);
            }
            throttle = Add("Throttle");
            brake = Add("Brake");
            steer = Add("Steer");
            handbrake = Add("Handbrake");
            tow = Add("Tow");
            flip = Add("Flip");
            lights = Add("Lights");
            talk = Add("Talk");
            use = Add("Use");
            sprint = Add("Sprint");
            menu = Add("Menu");
            emote = Add("Emote");
            horn = Add("Horn");
            view = Add("View");

            foreach (var k in keyboards)
            {
                string kb = "kb-" + k.tag;
                Bind(throttle, kb, k.throttle, KeyboardGroup);
                Bind(brake, kb, k.brake, KeyboardGroup);
                steer.AddCompositeBinding("1DAxis");
                BindPart(steer, kb, "negative", k.steerLeft);
                BindPart(steer, kb, "positive", k.steerRight);
                Bind(handbrake, kb, k.handbrake, KeyboardGroup);
                Bind(tow, kb, k.tow, KeyboardGroup);
                Bind(flip, kb, k.flip, KeyboardGroup);
                Bind(lights, kb, k.lights, KeyboardGroup);
                Bind(talk, kb, k.talk, KeyboardGroup);
                Bind(use, kb, k.use, KeyboardGroup);
                Bind(sprint, kb, k.sprint, KeyboardGroup);
                Bind(emote, kb, k.emote, KeyboardGroup);
                Bind(horn, kb, k.horn, KeyboardGroup);
                Bind(view, kb, k.view, KeyboardGroup);
            }

            Bind(menu, "kb", "<Keyboard>/tab", KeyboardGroup); // not driving, so one key does for both sets

            // Gamepad (Xbox names; PlayStation and Switch pads use the same positions). Triggers and
            // stick already have Unity's default deadzones; the stick also gets the steering curve.
            Bind(throttle, "pad", "<Gamepad>/rightTrigger", GamepadGroup);
            Bind(brake, "pad", "<Gamepad>/leftTrigger", GamepadGroup);
            Bind(steer, "pad", "<Gamepad>/leftStick/x", GamepadGroup, SteerCurveProcessor.Name);
            Bind(steer, "pad-dpad", "<Gamepad>/dpad/x", GamepadGroup);
            Bind(handbrake, "pad", "<Gamepad>/buttonSouth", GamepadGroup);
            Bind(tow, "pad", "<Gamepad>/buttonWest", GamepadGroup);
            Bind(flip, "pad", "<Gamepad>/buttonNorth", GamepadGroup);
            Bind(lights, "pad", "<Gamepad>/rightShoulder", GamepadGroup);
            Bind(talk, "pad", "<Gamepad>/leftShoulder", GamepadGroup);
            Bind(use, "pad", "<Gamepad>/buttonEast", GamepadGroup);
            Bind(sprint, "pad", "<Gamepad>/leftStickPress", GamepadGroup);
            Bind(menu, "pad", "<Gamepad>/select", GamepadGroup);
            Bind(emote, "pad", "<Gamepad>/dpad/up", GamepadGroup);
            Bind(horn, "pad", "<Gamepad>/rightStickPress", GamepadGroup);
            Bind(view, "pad", "<Gamepad>/dpad/down", GamepadGroup);
        }

        static void Bind(InputAction action, string slot, string path, string group, string processors = null)
        {
            action.AddBinding(new InputBinding
            {
                path = path,
                groups = group,
                processors = processors,
                id = BindingRules.StableId($"{action.name}/{slot}"),
            });
        }

        static void BindPart(InputAction action, string slot, string part, string path)
        {
            action.AddBinding(new InputBinding
            {
                name = part,
                path = path,
                groups = KeyboardGroup,
                isPartOfComposite = true,
                id = BindingRules.StableId($"{action.name}/{slot}/{part}"),
            });
        }

        public InputAction Action(string name) => map.FindAction(name, throwIfNotFound: true);

        /// <summary>
        /// Listen to the keyboard and one gamepad, the last one used, so a second pad lying on its
        /// trigger can't drive the car. Only re-resolves bindings when the devices change.
        /// </summary>
        public void UseDevices(Gamepad pad)
        {
            var keyboard = Keyboard.current;
            if (devicesSet && keyboard == boundKeyboard && pad == boundPad) return;
            boundKeyboard = keyboard;
            boundPad = pad;
            devicesSet = true;
            var list = new List<InputDevice>(2);
            if (keyboard != null) list.Add(keyboard);
            if (pad != null) list.Add(pad);
            asset.devices = new ReadOnlyArray<InputDevice>(list.ToArray());
        }

        public CarInputState Read(Gamepad pad)
        {
            UseDevices(pad);
            if (rebinding) return default;
            if (!asset.enabled) asset.Enable();

            return new CarInputState
            {
                throttle = DriveMath.Throttle(throttle.ReadValue<float>(), brake.ReadValue<float>()),
                steer = DriveMath.Clamp(steer.ReadValue<float>(), -1f, 1f),
                handbrake = handbrake.IsPressed(),
                towPressed = tow.WasPressedThisFrame(),
                resetPressed = flip.WasPressedThisFrame(),
                lightsPressed = lights.WasPressedThisFrame(),
                talk = talk.IsPressed(),
                horn = horn.IsPressed(),
                usePressed = use.WasPressedThisFrame(),
            };
        }

        public bool MenuPressed(Gamepad pad)
        {
            UseDevices(pad);
            if (rebinding) return false;
            if (!asset.enabled) asset.Enable();
            return menu.WasPressedThisFrame();
        }

        public bool ViewPressed(Gamepad pad)
        {
            UseDevices(pad);
            if (rebinding) return false;
            if (!asset.enabled) asset.Enable();
            return view.WasPressedThisFrame();
        }

        public bool FlipHeld(Gamepad pad)
        {
            UseDevices(pad);
            if (rebinding) return false;
            if (!asset.enabled) asset.Enable();
            return flip.IsPressed();
        }

        public bool TalkHeld(Gamepad pad)
        {
            UseDevices(pad);
            if (rebinding) return false;
            if (!asset.enabled) asset.Enable();
            return talk.IsPressed();
        }

        /// <summary>
        /// The same controls on foot: the driving keys walk and the handbrake jumps, so rebinding one changes both.
        /// The sticks and the mouse are read directly, because they aren't bindings anyone needs to change.
        /// </summary>
        public OnFootControls ReadOnFoot(Gamepad pad, bool useMouse)
        {
            UseDevices(pad);
            if (rebinding) return default;
            if (!asset.enabled) asset.Enable();

            var s = new OnFootControls
            {
                right = DriveMath.Clamp(steer.ReadValue<float>(), -1f, 1f),
                forward = DriveMath.Throttle(throttle.ReadValue<float>(), brake.ReadValue<float>()),
                jumpPressed = handbrake.WasPressedThisFrame(),
                usePressed = use.WasPressedThisFrame(),
                emotePressed = emote.WasPressedThisFrame(),
                emoteHeld = emote.IsPressed(),
            };
            if (pad != null)
            {
                Vector2 walk = pad.leftStick.ReadValue();
                if (walk != Vector2.zero) { s.right = walk.x; s.forward = walk.y; } // the deadzone is already taken off
            }
            // Holding the stick in while steering with it is awkward, so on a gamepad one click lasts until they stop.
            if (sprint.WasPressedThisFrame() && sprint.activeControl?.device is Gamepad) padSprint = true;
            if (s.right * s.right + s.forward * s.forward < 0.04f) padSprint = false;
            s.sprint = padSprint || sprint.IsPressed();
            Look(pad, useMouse, ref s);
            return s;
        }

        /// <summary>The mouse and the right stick, and nothing that steers.</summary>
        public OnFootControls ReadLook(Gamepad pad, bool useMouse)
        {
            var s = new OnFootControls();
            if (!rebinding) Look(pad, useMouse, ref s);
            return s;
        }

        static void Look(Gamepad pad, bool useMouse, ref OnFootControls s)
        {
            if (pad != null)
            {
                Vector2 look = pad.rightStick.ReadValue();
                s.stickX = look.x;
                s.stickY = look.y;
            }
            if (!useMouse || Mouse.current == null) return;
            Vector2 moved = Mouse.current.delta.ReadValue();
            s.lookX = moved.x;
            s.lookY = moved.y;
        }

        public static DeviceFamily FamilyOf(InputBinding b) =>
            InputBinding.MaskByGroup(GamepadGroup).Matches(b) ? DeviceFamily.Gamepad : DeviceFamily.Keyboard;

        /// <summary>Every binding in the form <see cref="BindingRules"/> checks, using the current (possibly overridden) paths.</summary>
        public List<BindingPath> BindingPaths()
        {
            var result = new List<BindingPath>();
            var bindings = map.bindings;
            int composite = -1;
            for (int i = 0; i < bindings.Count; i++)
            {
                var b = bindings[i];
                if (b.isComposite) { composite = i; continue; }
                var family = FamilyOf(b);
                var path = b.isPartOfComposite
                    ? BindingPath.Part(b.action, family, composite, PartLabel(b.name), b.effectivePath)
                    : BindingPath.Plain(b.action, family, b.effectivePath);
                path.overridden = b.overridePath != null;
                result.Add(path);
            }
            return result;
        }

        /// <summary>Leaves a newer action unbound where its default is a control the player had already moved elsewhere.</summary>
        public void YieldToSaved()
        {
            var paths = BindingPaths();
            foreach (string name in AddedLater)
            {
                var action = Action(name);
                var bindings = action.bindings;
                for (int i = 0; i < bindings.Count; i++)
                {
                    var b = bindings[i];
                    if (b.overridePath == null && BindingRules.IsTaken(BindingPath.Plain(name, FamilyOf(b), b.path), paths))
                        action.ApplyBindingOverride(i, "");
                }
            }
        }

        public List<MissingBinding> FindMissing() => BindingRules.FindMissing(Rules, BindingPaths(), BothFamilies);

        /// <summary>"left" and "right" for the 1D axis composite's parts, which the Input System calls negative and positive.</summary>
        public static string PartLabel(string partName) =>
            partName == "negative" ? "left" : partName == "positive" ? "right" : partName;

        public bool IsMissing(string action, DeviceFamily family)
        {
            foreach (var m in FindMissing())
                if (m.action == action && m.family == family) return true;
            return false;
        }

        /// <summary>Put every binding of one action in one family back to its default.</summary>
        public void ResetAction(InputAction action, DeviceFamily family)
        {
            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
                if (!bindings[i].isComposite && FamilyOf(bindings[i]) == family) action.RemoveBindingOverride(i);
        }

        /// <summary>The live bindings of one action in one family, as the player would read them, e.g. "A/D" or "W / Up Arrow".</summary>
        public string Display(InputAction action, DeviceFamily family)
        {
            var parts = new List<string>();
            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                var b = bindings[i];
                if (b.isPartOfComposite) continue;
                int first = b.isComposite ? i + 1 : i;
                if (first >= bindings.Count || FamilyOf(bindings[first]) != family) continue;
                string s = action.GetBindingDisplayString(i);
                parts.Add(string.IsNullOrEmpty(s) ? "(none)" : s);
            }
            return parts.Count == 0 ? "(none)" : string.Join(" / ", parts);
        }

        /// <summary>One help line, e.g. "W accelerate, S brake/reverse, A/D steer, ...", built from the live bindings.</summary>
        public string Describe(DeviceFamily family) =>
            $"{Display(throttle, family)} accelerate, {Display(brake, family)} brake/reverse, {Display(steer, family)} steer, " +
            $"{Display(handbrake, family)} handbrake, {Display(tow, family)} tow rope, {Display(flip, family)} flip upright (hold to get unstuck, on foot too), " +
            $"{Display(lights, family)} lights, {Display(horn, family)} horn, hold {Display(talk, family)} to talk (CB in the car), {Display(use, family)} get out or in, {Display(sprint, family)} sprint on foot, {Display(menu, family)} garage and cargo board, hold {Display(emote, family)} to emote on foot, {Display(view, family)} first or third person";
    }
}
#endif
