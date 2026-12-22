#if ENABLE_INPUT_SYSTEM
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Downhill.Controls
{
    /// <summary>
    /// Prototype Controls screen (IMGUI, mouse-driven): every driving action with its live keyboard
    /// and gamepad bindings, a button per binding to rebind it, clear and reset buttons, and a
    /// player selector in split-screen. Open with F11 or a Controls button in the HUD or net menu.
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
        const int WindowId = 0x6374; // any id unique among OnGUI windows

        static ControlsScreen instance;

        public bool visible;

        Rect window = new Rect(0, 0, 860, 560);
        Vector2 scroll;
        int selected;
        DriverProfile listeningProfile;
        InputAction listeningAction;
        int listeningIndex = -1;
        GUIStyle wrap, header, red;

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
            visible = true;
            window.x = Mathf.Max(0f, (Screen.width - window.width) * 0.5f);
            window.y = Mathf.Max(0f, (Screen.height - window.height) * 0.5f);
            selected = Mathf.Clamp(selected, 0, Shown().Count - 1);
        }

        /// <summary>Save if everything required is bound, otherwise revert to the last saved controls.</summary>
        void Close()
        {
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
        }

        void OnDisable() => ControlBindings.CancelRebind();

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f11Key.wasPressedThisFrame && !ControlBindings.IsRebinding) Toggle();
            if (!ControlBindings.IsRebinding) listeningIndex = -1;
        }

        /// <summary>The profiles to offer: the ones cars are using in this scene, or all of them before any car has read input.</summary>
        static List<DriverProfile> Shown()
        {
            var used = new List<DriverProfile>();
            foreach (var p in ControlBindings.All) if (p.used) used.Add(p);
            return used.Count > 0 ? used : new List<DriverProfile>(ControlBindings.All);
        }

        void OnGUI()
        {
            if (!visible) return;
            if (wrap == null)
            {
                wrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
                header = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
                red = new GUIStyle(GUI.skin.label) { wordWrap = true, normal = { textColor = new Color(1f, 0.45f, 0.4f) } };
            }
            window = GUILayout.Window(WindowId, window, DrawWindow, "Controls (F11)");
        }

        void DrawWindow(int id)
        {
            var shown = Shown();
            selected = Mathf.Clamp(selected, 0, shown.Count - 1);
            if (shown.Count > 1)
            {
                var names = new string[shown.Count];
                for (int i = 0; i < shown.Count; i++) names[i] = shown[i].label;
                int pick = GUILayout.Toolbar(selected, names);
                if (pick != selected) { ControlBindings.CancelRebind(); selected = pick; }
            }
            var p = shown[selected];

            if (ControlBindings.IsRebinding && listeningAction != null)
                GUILayout.Label($"<b>Press a key or button for {ControlBindings.BindingName(listeningAction, listeningIndex)}... (Esc to cancel)</b>",
                    new GUIStyle(wrap) { richText = true, fontSize = 16 });
            else
                GUILayout.Label("Click a binding to change it. * marks controls you can't save without.", wrap);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Action", header, GUILayout.Width(200));
            GUILayout.Label("Keyboard", header, GUILayout.Width(280));
            GUILayout.Label("Gamepad", header, GUILayout.Width(250));
            GUILayout.EndHorizontal();

            scroll = GUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
            foreach (var def in DriverProfile.Actions)
            {
                var action = p.Action(def.name);
                bool kbMissing = p.IsMissing(def.name, DeviceFamily.Keyboard);
                bool padMissing = p.IsMissing(def.name, DeviceFamily.Gamepad);

                Color old = GUI.color;
                GUILayout.BeginHorizontal(GUI.skin.box);
                if (kbMissing || padMissing) GUI.color = new Color(1f, 0.55f, 0.5f);
                GUILayout.Label((def.required ? "* " : "  ") + def.label, GUILayout.Width(190));
                GUI.color = old;

                BindingColumn(p, action, DeviceFamily.Keyboard, kbMissing, 280);
                BindingColumn(p, action, DeviceFamily.Gamepad, padMissing, 250);
                if (GUILayout.Button("Reset", GUILayout.Width(60))) ControlBindings.ResetAction(p, action);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();

            var problems = ControlBindings.Problems();
            foreach (var problem in problems) GUILayout.Label(problem, red);
            if (ControlBindings.Status.Length > 0) GUILayout.Label(ControlBindings.Status, wrap);

            GUILayout.BeginHorizontal();
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && problems.Count == 0 && ControlBindings.HasUnsavedChanges;
            if (GUILayout.Button(problems.Count > 0 ? "Save (fix the red rows first)" : "Save")) ControlBindings.Save();
            GUI.enabled = wasEnabled && ControlBindings.HasUnsavedChanges;
            if (GUILayout.Button("Undo unsaved changes")) ControlBindings.RevertUnsaved();
            GUI.enabled = wasEnabled;
            if (GUILayout.Button($"Reset {p.label} to defaults")) ControlBindings.ResetProfile(p);
            if (GUILayout.Button("Reset everyone"))
                foreach (var each in ControlBindings.All) ControlBindings.ResetProfile(each);
            if (GUILayout.Button("Close")) Close();
            GUILayout.EndHorizontal();
            GUILayout.Label("Saved in " + ControlBindings.FilePath, new GUIStyle(wrap) { fontSize = 10 });

            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        /// <summary>One button per binding of this action in this family (one per composite part), each with a clear button.</summary>
        void BindingColumn(DriverProfile p, InputAction action, DeviceFamily family, bool missing, float width)
        {
            Color old = GUI.color;
            if (missing) GUI.color = new Color(1f, 0.55f, 0.5f);
            GUILayout.BeginVertical(GUILayout.Width(width));
            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                var b = bindings[i];
                if (b.isComposite || DriverProfile.FamilyOf(b) != family) continue;

                bool listening = ControlBindings.IsRebinding && listeningProfile == p && listeningAction == action && listeningIndex == i;
                string shown = action.GetBindingDisplayString(i);
                if (string.IsNullOrEmpty(shown) || BindingRules.IsUnbound(b.effectivePath)) shown = "(none)";
                string prefix = b.isPartOfComposite ? DriverProfile.PartLabel(b.name) + ": " : "";

                GUILayout.BeginHorizontal();
                if (GUILayout.Button(listening ? "press a key or button..." : prefix + shown, GUILayout.Width(width - 34)))
                {
                    listeningProfile = p;
                    listeningAction = action;
                    listeningIndex = i;
                    ControlBindings.StartRebind(p, action, i);
                }
                if (GUILayout.Button("x", GUILayout.Width(26))) ControlBindings.Clear(p, action, i);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
            GUI.color = old;
        }
    }
}
#endif
