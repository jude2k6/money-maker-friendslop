#if ENABLE_INPUT_SYSTEM
using Downhill.Cars;
using Downhill.Menus;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Downhill.Controls
{
    /// <summary>
    /// The Controls screen: every driving action with its live keyboard and gamepad bindings, a button per binding to
    /// rebind it, and clear and reset buttons. Works by mouse, keyboard or gamepad (see MenuGui). Open with F11, or a
    /// Controls button in the HUD, the net menu or the run's screens.
    ///
    /// Required actions that are unbound are listed and their rows turn red, and Save is greyed
    /// out until they're fixed. Closing the screen saves valid changes; if something required is
    /// still unbound, closing reverts to the last saved controls instead, so nobody leaves the
    /// screen unable to drive.
    ///
    /// Creates itself when the first scene loads, so the scene builder doesn't need to add it.
    /// </summary>
    public class ControlsScreen : MonoBehaviour
    {
        // While listening the Input System hides matching presses from everything else, so a button that is still down
        // can seem to be pressed a moment after it was bound.
        const float QuietAfterRebind = 0.3f;
        const float ActionWidth = 230f, BindingWidth = 295f, ClearWidth = 40f;

        static ControlsScreen instance;

        readonly MenuGui gui = new MenuGui();
        readonly MenuGate gate = new MenuGate();
        bool visible;

        // The binding being changed. It waits for the button that picked it to be let go before it listens, or it
        // would be bound to that.
        InputAction changing;
        int changingIndex;
        bool asked;
        float quietUntil;

        public static bool IsOpen => instance != null && instance.visible;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("ControlsScreen");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<ControlsScreen>();
        }

        public static void Toggle()
        {
            if (instance == null) Create();
            if (instance.visible) instance.Close();
            else instance.Open();
        }

        void Open()
        {
            PaintScreen.Close(); // one at a time
            SettingsScreen.Close();
            visible = true;
            gui.Reset();
            gate.Shut();
            DriverControls.SetMenuOpen(this, true);
        }

        /// <summary>Save if everything required is bound, otherwise revert to the last saved controls.</summary>
        void Close()
        {
            changing = null;
            ControlBindings.CancelRebind();
            if (ControlBindings.Problems().Count > 0)
            {
                ControlBindings.RevertUnsaved();
                Debug.LogWarning("[Controls] Closed with required controls unbound; reverted to the last saved controls.");
            }
            else if (ControlBindings.HasUnsavedChanges)
            {
                ControlBindings.Save();
            }
            visible = false;
            DriverControls.SetMenuOpen(this, false);
        }

        void OnDisable()
        {
            ControlBindings.CancelRebind();
            visible = false;
            DriverControls.SetMenuOpen(this, false);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f11Key.wasPressedThisFrame && changing == null) Toggle();
            if (!visible) return;

            var input = MenuControls.Read();
            if (ControlBindings.IsRebinding) quietUntil = Time.unscaledTime + QuietAfterRebind;
            if (Time.unscaledTime < quietUntil) gate.Shut(); // what gets bound mustn't also press or close anything here
            bool listening = gate.IsOpen(input.held);

            if (changing != null && !ControlBindings.IsRebinding)
            {
                if (asked || input.cancelPressed) changing = null; // done, or called off before it began
                else if (listening)
                {
                    asked = true;
                    ControlBindings.StartRebind(ControlBindings.Driver, changing, changingIndex);
                }
            }
            else if (listening && input.cancelPressed) { Close(); return; }
            else if (listening) { gui.Update(input); return; }
            gui.Update(default); // the mouse still works
        }

        void Change(InputAction action, int index)
        {
            ControlBindings.CancelRebind();
            changing = action;
            changingIndex = index;
            asked = false;
            gate.Shut();
        }

        void OnGUI() => gui.Panel(visible, MenuStyle.PanelHeight, false, Draw);

        void Draw()
        {
            var p = ControlBindings.Driver;
            gui.Title("Controls");
            if (changing != null)
                GUILayout.Label($"Press a key or button for {ControlBindings.BindingName(changing, changingIndex)}. " +
                                $"Escape or {ControlBindings.RebindSeconds:0} seconds' wait cancels.", MenuStyle.Success);
            else gui.Text("Pick a binding to change it. * marks controls you can't save without.");

            GUILayout.BeginHorizontal();
            GUILayout.Label("Action", MenuStyle.Heading, GUILayout.Width(ActionWidth));
            GUILayout.Label("Keyboard", MenuStyle.Heading, GUILayout.Width(BindingWidth));
            GUILayout.Label("Gamepad", MenuStyle.Heading, GUILayout.Width(BindingWidth));
            GUILayout.EndHorizontal();

            gui.BeginBody();
            foreach (var def in DriverProfile.Actions)
            {
                var action = p.Action(def.name);
                bool kbMissing = p.IsMissing(def.name, DeviceFamily.Keyboard);
                bool padMissing = p.IsMissing(def.name, DeviceFamily.Gamepad);

                GUILayout.BeginHorizontal();
                GUILayout.Label((def.required ? "* " : "  ") + def.label, kbMissing || padMissing ? MenuStyle.Warning : MenuStyle.Text, GUILayout.Width(ActionWidth));
                BindingColumn(p, action, DeviceFamily.Keyboard, kbMissing);
                BindingColumn(p, action, DeviceFamily.Gamepad, padMissing);
                gui.Button(def.name + "/reset", "Reset", () => ControlBindings.ResetAction(p, action), GUILayout.ExpandWidth(false));
                GUILayout.EndHorizontal();
            }
            gui.EndBody();

            var problems = ControlBindings.Problems();
            foreach (var problem in problems) gui.Warning(problem);
            if (ControlBindings.Status.Length > 0) gui.Text(ControlBindings.Status);

            GUILayout.BeginHorizontal();
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && problems.Count == 0 && ControlBindings.HasUnsavedChanges;
            gui.Button("save", problems.Count > 0 ? "Save (fix the red rows first)" : "Save", () => ControlBindings.Save(), GUILayout.ExpandWidth(false));
            GUI.enabled = wasEnabled && ControlBindings.HasUnsavedChanges;
            gui.Button("Undo unsaved changes", ControlBindings.RevertUnsaved, GUILayout.ExpandWidth(false));
            GUI.enabled = wasEnabled;
            gui.Button("Reset all to defaults", ControlBindings.ResetAll, GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            gui.Button("Close", Close, GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
        }

        /// <summary>One button per binding of this action in this family (one per composite part), each with a clear button.</summary>
        void BindingColumn(DriverProfile p, InputAction action, DeviceFamily family, bool missing)
        {
            Color old = GUI.color;
            if (missing) GUI.color = new Color(1f, 0.55f, 0.5f);
            GUILayout.BeginVertical(GUILayout.Width(BindingWidth));
            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                var b = bindings[i];
                if (b.isComposite || DriverProfile.FamilyOf(b) != family) continue;

                int index = i;
                string shown = action.GetBindingDisplayString(i);
                if (string.IsNullOrEmpty(shown) || BindingRules.IsUnbound(b.effectivePath)) shown = "(none)";
                string prefix = b.isPartOfComposite ? DriverProfile.PartLabel(b.name) + ": " : "";
                string key = $"{action.name}/{i}";

                GUILayout.BeginHorizontal();
                gui.Button(key, changing == action && changingIndex == i ? "press it now..." : prefix + shown, () => Change(action, index), GUILayout.Width(BindingWidth - ClearWidth - 12f));
                gui.Button(key + "/clear", "x", () => ControlBindings.Clear(p, action, index), GUILayout.Width(ClearWidth));
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
            GUI.color = old;
        }
    }
}
#endif
