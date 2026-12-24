using System;
using System.Collections.Generic;

namespace Downhill.Controls
{
    /// <summary>When an action is listened to. Two actions may share a key only if they are never both listened to.</summary>
    [Flags]
    public enum ActionUse { Driving = 1, OnFoot = 2, Both = Driving | OnFoot }

    /// <summary>One set of default keys. The player can use any of the sets.</summary>
    public sealed class KeyboardDefaults
    {
        /// <summary>Short tag used in the stable binding IDs. Never change it, or saved rebinds stop matching.</summary>
        public string tag;
        public string throttle, brake, steerLeft, steerRight, handbrake, tow, flip, lights, talk, use, sprint, emote, horn, view;
        public string jump, throwIt, lookBack, ping;

        public static readonly KeyboardDefaults Wasd = new KeyboardDefaults
        {
            tag = "wasd", throttle = "<Keyboard>/w", brake = "<Keyboard>/s", steerLeft = "<Keyboard>/a", steerRight = "<Keyboard>/d",
            handbrake = "<Keyboard>/space", tow = "<Keyboard>/e", flip = "<Keyboard>/r",
            lights = "<Keyboard>/q", talk = "<Keyboard>/v", use = "<Keyboard>/f", sprint = "<Keyboard>/leftShift",
            emote = "<Keyboard>/g", horn = "<Keyboard>/h", view = "<Keyboard>/c",
            jump = "<Keyboard>/space", throwIt = "<Keyboard>/q", lookBack = "<Keyboard>/x", ping = "<Keyboard>/z",
        };

        public static readonly KeyboardDefaults Arrows = new KeyboardDefaults
        {
            tag = "arrows", throttle = "<Keyboard>/upArrow", brake = "<Keyboard>/downArrow", steerLeft = "<Keyboard>/leftArrow",
            steerRight = "<Keyboard>/rightArrow", handbrake = "<Keyboard>/rightCtrl", tow = "<Keyboard>/rightShift", flip = "<Keyboard>/backspace",
            lights = "<Keyboard>/slash", talk = "<Keyboard>/period", use = "<Keyboard>/enter", sprint = "<Keyboard>/rightBracket",
            emote = "<Keyboard>/comma", horn = "<Keyboard>/semicolon", view = "<Keyboard>/quote",
            jump = "<Keyboard>/rightCtrl", throwIt = "<Keyboard>/m", lookBack = "<Keyboard>/l", ping = "<Keyboard>/p",
        };
    }

    /// <summary>One binding as the game is made with it.</summary>
    public struct DefaultBinding
    {
        public string action;
        /// <summary>With the action, and the part if it has one, what its stable ID is made from.</summary>
        public string slot;
        /// <summary>"negative" or "positive" for a key of the steering pair, otherwise empty.</summary>
        public string part;
        public string path;
        public DeviceFamily family;

        public string Key => part.Length == 0 ? $"{action}/{slot}" : $"{action}/{slot}/{part}";
        public Guid Id => BindingRules.StableId(Key);
    }

    /// <summary>
    /// The default bindings, and how controls saved by an older version are brought up to date without losing any.
    /// Free of UnityEngine so it can be tested outside the editor.
    /// </summary>
    public static class ControlLayout
    {
        /// <summary>
        /// Which defaults a saved file was written against. Raise it when a default changes, and keep the old one for older
        /// files in <see cref="Upgrade"/>. It is saved beside the profile, where older builds pass over it.
        /// </summary>
        public const int Current = 2;
        public const string ProfileKey = "Driver", LayoutKey = "layout";

        /// <summary>Actions added after people had saved controls, whose default may be a key they gave to something else.</summary>
        public static readonly string[] AddedLater = { "Emote", "Horn", "View", "Jump", "Throw", "LookBack", "Ping" };

        public static ActionUse UseOf(string action)
        {
            switch (action)
            {
                case "Handbrake": case "Tow": case "Lights": case "Horn": return ActionUse.Driving;
                case "Sprint": case "Emote": case "Jump": case "Throw": return ActionUse.OnFoot;
                default: return ActionUse.Both; // walking uses the pedals and the steering
            }
        }

        /// <summary>Whether one control for both actions would do two things at once.</summary>
        public static bool Shares(string a, string b) => (UseOf(a) & UseOf(b)) != 0;

        /// <summary>Every default binding, in the order an action has them.</summary>
        public static List<DefaultBinding> Defaults(params KeyboardDefaults[] keyboards)
        {
            var list = new List<DefaultBinding>();
            void Add(string action, string slot, string path, DeviceFamily family = DeviceFamily.Keyboard, string part = "") =>
                list.Add(new DefaultBinding { action = action, slot = slot, part = part, path = path, family = family });

            foreach (var k in keyboards)
            {
                string kb = "kb-" + k.tag;
                Add("Throttle", kb, k.throttle);
                Add("Brake", kb, k.brake);
                Add("Steer", kb, k.steerLeft, part: "negative");
                Add("Steer", kb, k.steerRight, part: "positive");
                Add("Handbrake", kb, k.handbrake);
                Add("Tow", kb, k.tow);
                Add("Flip", kb, k.flip);
                Add("Lights", kb, k.lights);
                Add("Talk", kb, k.talk);
                Add("Use", kb, k.use);
                Add("Sprint", kb, k.sprint);
                Add("Emote", kb, k.emote);
                Add("Horn", kb, k.horn);
                Add("View", kb, k.view);
                Add("Jump", kb, k.jump);
                Add("Throw", kb, k.throwIt);
                Add("LookBack", kb, k.lookBack);
                Add("Ping", kb, k.ping);
            }

            Add("Menu", "kb", "<Keyboard>/tab"); // not driving, so one key does for both sets
            Add("Throw", "kb-mouse", "<Mouse>/leftButton");
            Add("Ping", "kb-mouse", "<Mouse>/middleButton");

            // Xbox names; PlayStation and Switch pads use the same positions. Start is the pause menu's.
            void Pad(string action, string path, string slot = "pad") => Add(action, slot, path, DeviceFamily.Gamepad);
            Pad("Throttle", "<Gamepad>/rightTrigger");
            Pad("Brake", "<Gamepad>/leftTrigger");
            Pad("Steer", "<Gamepad>/leftStick/x");
            Pad("Steer", "", "pad-dpad"); // Ping has the D-pad's right now. The stick steers.
            Pad("Handbrake", "<Gamepad>/buttonSouth");
            Pad("Tow", "<Gamepad>/buttonWest");
            Pad("Flip", "<Gamepad>/buttonNorth");
            Pad("Lights", "<Gamepad>/rightShoulder");
            Pad("Talk", "<Gamepad>/leftShoulder");
            Pad("Use", "<Gamepad>/buttonEast");
            Pad("Sprint", "<Gamepad>/leftStickPress");
            Pad("Menu", "<Gamepad>/select");
            Pad("Emote", "<Gamepad>/dpad/up");
            Pad("Horn", "<Gamepad>/leftStickPress"); // free while driving; the right stick's click is also the look stick
            Pad("View", "<Gamepad>/dpad/down");
            Pad("Jump", "<Gamepad>/buttonSouth");
            Pad("Throw", "<Gamepad>/rightShoulder");
            Pad("LookBack", "<Gamepad>/rightStickPress");
            Pad("Ping", "<Gamepad>/dpad/right");
            return list;
        }

        /// <summary>The player's saved overrides in the file. Versions with split-screen had three sets, and Online was the one for one player.</summary>
        public static string SavedProfile(IDictionary<string, string> profiles)
        {
            foreach (string key in new[] { ProfileKey, "Online", "P1" })
                if (profiles.TryGetValue(key, out string json)) return json;
            return null;
        }

        public static int LayoutOf(IDictionary<string, string> profiles) =>
            profiles.TryGetValue(LayoutKey, out string text) && int.TryParse(text, out int layout) ? layout : 1;

        /// <summary>
        /// Brings controls just loaded from a file up to date, in place. A binding whose path this changes is marked
        /// overridden, so that it is saved.
        /// </summary>
        /// <param name="bindings">Every binding with its slot, its path as loaded, and whether the file set that.</param>
        /// <param name="layout">What <see cref="LayoutOf"/> says of the file.</param>
        public static void Upgrade(IList<BindingPath> bindings, int layout)
        {
            if (layout < 2)
            {
                // What the player chose, before anything is added to it.
                var chosen = new List<BindingPath>();
                foreach (var b in bindings)
                    if (b.overridden) chosen.Add(b);

                void KeepOld(string action, string slot, string path, bool yields)
                {
                    for (int i = 0; i < bindings.Count; i++)
                    {
                        var b = bindings[i];
                        if (b.action != action || b.slot != slot || b.overridden) continue;
                        b.path = path;
                        if (yields && BindingRules.IsTaken(b, chosen)) b.path = "";
                        b.overridden = true;
                        bindings[i] = b;
                    }
                }
                KeepOld("Sprint", "kb-arrows", "<Keyboard>/rightAlt", true);
                KeepOld("Horn", "pad", "<Gamepad>/rightStickPress", true);
                KeepOld("Steer", "pad-dpad", "<Gamepad>/dpad/x", false);

                // Jumping was the handbrake's button, so someone who moved that moved both.
                for (int i = 0; i < bindings.Count; i++)
                {
                    var jump = bindings[i];
                    if (jump.action != "Jump" || jump.overridden) continue;
                    foreach (var b in chosen)
                    {
                        if (b.action != "Handbrake" || b.slot != jump.slot) continue;
                        jump.path = b.path;
                        jump.overridden = true;
                        bindings[i] = jump;
                    }
                }
            }

            // Controls saved before there were actions on foot and in the car gave each control to one action, so anything on
            // it takes it. Since then two that are never listened to together may share. Jump's place on an older file was
            // settled above: it stays with the handbrake.
            foreach (string name in AddedLater)
                for (int i = 0; i < bindings.Count; i++)
                {
                    var b = bindings[i];
                    if (b.action != name || b.overridden || layout < 2 && name == "Jump") continue;
                    var others = new List<BindingPath>();
                    foreach (var o in bindings)
                        if (layout < 2 || Shares(o.action, name)) others.Add(o);
                    if (!BindingRules.IsTaken(b, others)) continue;
                    b.path = "";
                    b.overridden = true;
                    bindings[i] = b;
                }
        }
    }
}
