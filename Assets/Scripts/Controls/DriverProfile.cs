#if ENABLE_INPUT_SYSTEM
using System.Collections.Generic;
using Downhill.Cars;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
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
            new DriveActionDef("Handbrake", "Handbrake", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Jump", "Jump (passenger: grab wheel)", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Tow", "Tie / untie tow rope", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Flip", "Flip upright (hold: get unstuck)", required: true, InputActionType.Button, "Button"),
            new DriveActionDef("Lights", "Lights on / off", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Talk", "Talk: CB, or voice on foot", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Use", "Get out / in", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Sprint", "Sprint on foot", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Menu", "Garage, cargo board and crew", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Emote", "Emote (hold) / turn cargo, on foot", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Horn", "Horn", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("View", "First / third person", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("LookBack", "Look back (hold)", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Throw", "Throw (hold) / drop (tap)", required: false, InputActionType.Button, "Button"),
            new DriveActionDef("Ping", "Ping (hold: quick chat too)", required: false, InputActionType.Button, "Button"),
        };

        public static IEnumerable<ActionRule> Rules
        {
            get { foreach (var a in Actions) yield return new ActionRule(a.name, a.required); }
        }

        static readonly DeviceFamily[] BothFamilies = { DeviceFamily.Keyboard, DeviceFamily.Gamepad };

        /// <summary>Key in the save file. Never change it, or saved rebinds are lost.</summary>
        public readonly string id;
        public readonly InputActionAsset asset;
        public readonly InputActionMap map;
        public readonly InputAction throttle, brake, steer, handbrake, tow, flip, lights, talk, use, sprint, menu, emote, horn, view, jump, throwIt, lookBack, ping;

        /// <summary>True while an interactive rebind on this profile is listening, so reads don't re-enable it.</summary>
        public bool rebinding;

        Keyboard boundKeyboard;
        Gamepad boundPad;
        Mouse boundMouse;
        bool devicesSet;
        readonly Dictionary<System.Guid, string> slots = new Dictionary<System.Guid, string>();

        /// <summary>Mouse buttons count. Not while the mouse is free for clicking (see <see cref="MouseGate"/>).</summary>
        public bool mouseLive;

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
            jump = Add("Jump");
            throwIt = Add("Throw");
            lookBack = Add("LookBack");
            ping = Add("Ping");

            var defaults = ControlLayout.Defaults(keyboards);
            foreach (var d in defaults)
            {
                var action = Action(d.action);
                string group = d.family == DeviceFamily.Gamepad ? GamepadGroup : KeyboardGroup;
                if (d.part.Length == 0)
                    Bind(action, d, group, d.action == "Steer" && d.slot == "pad" ? SteerCurveProcessor.Name : null);
                else
                {
                    // The two keys of one set follow each other in the list.
                    if (d.part == "negative") action.AddCompositeBinding("1DAxis");
                    BindPart(action, d);
                }
                slots[d.Id] = d.slot;
            }
        }

        static void Bind(InputAction action, DefaultBinding d, string group, string processors)
        {
            action.AddBinding(new InputBinding
            {
                path = d.path,
                groups = group,
                processors = processors,
                id = d.Id,
            });
        }

        static void BindPart(InputAction action, DefaultBinding d)
        {
            action.AddBinding(new InputBinding
            {
                name = d.part,
                path = d.path,
                groups = KeyboardGroup,
                isPartOfComposite = true,
                id = d.Id,
            });
        }

        public InputAction Action(string name) => map.FindAction(name, throwIfNotFound: true);

        /// <summary>
        /// Listen to the keyboard, the mouse and one gamepad, the last one used, so a second pad lying on its
        /// trigger can't drive the car. Only re-resolves bindings when the devices change.
        /// </summary>
        public void UseDevices(Gamepad pad)
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (devicesSet && keyboard == boundKeyboard && pad == boundPad && mouse == boundMouse) return;
            boundKeyboard = keyboard;
            boundPad = pad;
            boundMouse = mouse;
            devicesSet = true;
            var list = new List<InputDevice>(3);
            if (keyboard != null) list.Add(keyboard);
            if (mouse != null) list.Add(mouse);
            if (pad != null) list.Add(pad);
            asset.devices = new ReadOnlyArray<InputDevice>(list.ToArray());
        }

        /// <summary>Gets the actions listening. False while a rebind has them.</summary>
        bool Listening(Gamepad pad)
        {
            UseDevices(pad);
            if (rebinding) return false;
            if (!asset.enabled) asset.Enable();
            return true;
        }

        static bool HasMouse(InputAction action)
        {
            var controls = action.controls;
            for (int i = 0; i < controls.Count; i++)
                if (controls[i].device is Mouse) return true;
            return false;
        }

        bool Usable(InputControl control) => mouseLive || !(control.device is Mouse);

        // With the mouse among an action's controls, they are looked at one by one, to leave it out when it is free.

        bool Down(InputAction action)
        {
            if (!HasMouse(action)) return action.IsPressed();
            var controls = action.controls;
            for (int i = 0; i < controls.Count; i++)
                if (Usable(controls[i]) && controls[i].IsPressed()) return true;
            return false;
        }

        bool Pressed(InputAction action)
        {
            if (!HasMouse(action)) return action.WasPressedThisFrame();
            var controls = action.controls;
            bool pressed = false;
            for (int i = 0; i < controls.Count; i++)
            {
                if (!Usable(controls[i]) || !(controls[i] is ButtonControl button)) continue;
                if (button.wasPressedThisFrame) pressed = true;
                else if (button.isPressed) return false; // it was down already
            }
            return pressed;
        }

        float Value(InputAction action)
        {
            if (!mouseLive && HasMouse(action))
            {
                var controls = action.controls;
                for (int i = 0; i < controls.Count; i++)
                    if (controls[i].device is Mouse && controls[i].IsPressed()) return 0f;
            }
            return action.ReadValue<float>();
        }

        public CarInputState Read(Gamepad pad)
        {
            if (!Listening(pad)) return default;
            return new CarInputState
            {
                throttle = DriveMath.Throttle(Value(throttle), Value(brake)),
                steer = DriveMath.Clamp(Value(steer), -1f, 1f),
                handbrake = Down(handbrake),
                towPressed = Pressed(tow),
                resetPressed = Pressed(flip),
                lightsPressed = Pressed(lights),
                talk = Down(talk),
                horn = Down(horn),
                usePressed = Pressed(use),
            };
        }

        public bool MenuPressed(Gamepad pad) => Listening(pad) && Pressed(menu);

        public bool ViewPressed(Gamepad pad) => Listening(pad) && Pressed(view);

        public bool FlipHeld(Gamepad pad) => Listening(pad) && Down(flip);

        public bool TalkHeld(Gamepad pad) => Listening(pad) && Down(talk);

        public bool LookBackHeld(Gamepad pad) => Listening(pad) && Down(lookBack);

        /// <summary>Whether a button that is held or tapped, such as Throw, is down, and whether it was pressed just now.</summary>
        public (bool down, bool pressed) Button(Gamepad pad, InputAction action) =>
            Listening(pad) ? (Down(action), Pressed(action)) : (false, false);

        /// <summary>
        /// The same controls on foot: the driving keys walk. The sticks and the mouse are read directly, because they
        /// aren't bindings anyone needs to change.
        /// </summary>
        public OnFootControls ReadOnFoot(Gamepad pad, bool useMouse)
        {
            if (!Listening(pad)) return default;

            var s = new OnFootControls
            {
                right = DriveMath.Clamp(Value(steer), -1f, 1f),
                forward = DriveMath.Throttle(Value(throttle), Value(brake)),
                jumpPressed = Pressed(jump),
                usePressed = Pressed(use),
                useHeld = Down(use),
                emotePressed = Pressed(emote),
                emoteHeld = Down(emote),
                sprint = Down(sprint),
                sprintPressed = Pressed(sprint),
            };
            if (s.sprintPressed) s.sprintByPad = sprint.activeControl?.device is Gamepad;
            if (pad != null)
            {
                Vector2 walk = pad.leftStick.ReadValue();
                if (walk != Vector2.zero) { s.right = walk.x; s.forward = walk.y; } // the deadzone is already taken off
            }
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
                result.Add(PathOf(b, composite));
            }
            return result;
        }

        BindingPath PathOf(InputBinding b, int composite)
        {
            var family = FamilyOf(b);
            var path = b.isPartOfComposite
                ? BindingPath.Part(b.action, family, composite, PartLabel(b.name), b.effectivePath)
                : BindingPath.Plain(b.action, family, b.effectivePath);
            path.overridden = b.overridePath != null;
            slots.TryGetValue(b.id, out path.slot);
            return path;
        }

        /// <summary>Brings overrides just loaded from a file up to date (see <see cref="ControlLayout.Upgrade"/>).</summary>
        public void Upgrade(int layout)
        {
            var paths = BindingPaths();
            var was = new List<BindingPath>(paths);
            ControlLayout.Upgrade(paths, layout);
            int n = 0;
            var bindings = map.bindings;
            var changes = new List<(System.Guid id, string action, string path)>();
            for (int i = 0; i < bindings.Count; i++)
            {
                var b = bindings[i];
                if (b.isComposite) continue;
                if (paths[n].path != was[n].path || paths[n].overridden != was[n].overridden) changes.Add((b.id, b.action, paths[n].path));
                n++;
            }
            foreach (var (id, action, path) in changes) Override(id, action, path);
        }

        void Override(System.Guid id, string action, string path)
        {
            var found = Action(action);
            var bindings = found.bindings;
            for (int i = 0; i < bindings.Count; i++)
                if (bindings[i].id == id) found.ApplyBindingOverride(i, path);
        }

        /// <summary>Frees the control one binding was just moved to (see <see cref="BindingRules.Swaps"/>). Returns what changed.</summary>
        public List<(InputAction action, int index, string path)> Swap(InputAction moved, int bindingIndex, string oldPath, string newPath)
        {
            var places = new List<(InputAction action, int index)>();
            var paths = new List<BindingPath>();
            int from = -1;
            foreach (var action in map.actions)
            {
                var bindings = action.bindings;
                int composite = -1;
                for (int i = 0; i < bindings.Count; i++)
                {
                    if (bindings[i].isComposite) { composite = i; continue; }
                    if (action == moved && i == bindingIndex) from = paths.Count;
                    places.Add((action, i));
                    paths.Add(PathOf(bindings[i], composite));
                }
            }
            var changed = new List<(InputAction, int, string)>();
            if (from < 0) return changed;
            foreach (var (index, path) in BindingRules.Swaps(paths, from, oldPath, newPath))
            {
                var (action, i) = places[index];
                action.ApplyBindingOverride(i, path);
                changed.Add((action, i, path));
            }
            return changed;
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

        /// <summary>
        /// What a binding is called, such as "Space" or "A/D". On Linux Unity names some keys by the character they type,
        /// so Space, Tab, Enter and Escape would show as nothing. Those get the name from the keyboard's layout file.
        /// </summary>
        public static string NameOf(InputAction action, int index)
        {
            var bindings = action.bindings;
            if (!bindings[index].isComposite)
            {
                string name = action.GetBindingDisplayString(index);
                return !BindingRules.IsBlankName(name) ? name
                    : InputControlPath.ToHumanReadableString(bindings[index].effectivePath, InputControlPath.HumanReadableStringOptions.OmitDevice);
            }
            var parts = new List<string>();
            bool odd = false;
            for (int i = index + 1; i < bindings.Count && bindings[i].isPartOfComposite; i++)
            {
                parts.Add(NameOf(action, i));
                odd |= BindingRules.IsBlankName(action.GetBindingDisplayString(i));
            }
            return odd ? string.Join("/", parts) : action.GetBindingDisplayString(index);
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
                if (!b.isComposite && BindingRules.IsUnbound(b.effectivePath)) continue;
                string s = NameOf(action, i);
                if (!string.IsNullOrEmpty(s)) parts.Add(s);
            }
            return parts.Count == 0 ? "(none)" : string.Join(" / ", parts);
        }

        /// <summary>One help line, e.g. "W accelerate, S brake/reverse, A/D steer, ...", built from the live bindings.</summary>
        public string Describe(DeviceFamily family) =>
            $"{Display(throttle, family)} accelerate, {Display(brake, family)} brake/reverse, {Display(steer, family)} steer, " +
            $"{Display(handbrake, family)} handbrake, {Display(jump, family)} jump, {Display(tow, family)} tow rope, {Display(flip, family)} flip upright (hold to get unstuck, on foot too), " +
            $"{Display(lights, family)} lights, {Display(horn, family)} horn, hold {Display(talk, family)} to talk (CB in the car), {Display(use, family)} get out or in, {Display(sprint, family)} sprint on foot, {Display(menu, family)} garage and cargo board, hold {Display(emote, family)} to emote on foot (with full arms it turns the item), hold {Display(throwIt, family)} to throw (tap to drop), {Display(view, family)} first or third person, hold {Display(lookBack, family)} to look back, {Display(ping, family)} ping (hold for more, and quick chat)";
    }
}
#endif
