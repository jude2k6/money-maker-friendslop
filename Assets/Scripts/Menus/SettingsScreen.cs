using Downhill.Controls;
using Downhill.Settings;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// This player's settings: sound, display and view. Opened from the pause menu, the run's screens or the net menu.
    /// Works by mouse, keyboard or gamepad. Changes take effect at once and are saved, except that a new window or
    /// resolution has to be confirmed, or is undone.
    /// </summary>
    public partial class SettingsScreen : MonoBehaviour
    {
        const float Height = 760f;
        // Long enough that the button that applied a change can't also keep it.
        const float ConfirmDeaf = 0.7f;

        static readonly string[] TabNames = { "Sound", "Display", "View" };
        static SettingsScreen instance;

        readonly MenuGui gui = new MenuGui();
        readonly MenuGate gate = new MenuGate();
        bool visible;
        int tab;

        public static bool IsOpen => instance != null && instance.visible;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("SettingsScreen");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SettingsScreen>();
        }

        public static void Toggle()
        {
            if (instance == null) Create();
            instance.Show(!instance.visible);
        }

        public static void Close()
        {
            if (IsOpen) instance.Show(false);
        }

        void Show(bool on)
        {
            if (on) // one at a time
            {
                Cars.PaintScreen.Close();
#if ENABLE_INPUT_SYSTEM
                if (ControlsScreen.IsOpen) ControlsScreen.Toggle();
#endif
                picking = false;
                ListDevices();
            }
            else if (visible)
            {
                DisplaySettings.GoBack(); // nobody said to keep it
                meter.Close();
                PlayerPrefs.Save(); // the volumes don't save themselves
            }
            visible = on;
            DriverControls.SetMenuOpen(this, on);
            gui.Reset();
            gate.Shut();
        }

        void OnDisable() => Show(false);

        void Update()
        {
            if (!visible) return;
            var input = MenuControls.Read();
            if (!gate.IsOpen(input.held)) input = default;

            var trial = DisplaySettings.Trial;
            if (trial.Expired(Time.unscaledTime)) Undo();
            else if (input.cancelPressed)
            {
                if (trial.Running) Undo();
                else { Show(false); return; }
            }
            else gui.Update(input);

            // An action may have closed the screen.
            if (visible) Listen(tab == 0 && !trial.Running);
        }

        void OnGUI() => gui.Panel(visible, Height, false, Draw);

        void Draw()
        {
            if (DisplaySettings.Trial.Running)
            {
                DrawConfirm();
                return;
            }
            gui.Title("Settings");
            gui.Tabs(TabNames, tab, Pick);
            gui.BeginBody();
            if (tab == 0) DrawSound();
            else if (tab == 1) DrawDisplay();
            else DrawView();
            gui.EndBody();
            gui.Button("Close", Close, GUILayout.ExpandWidth(false));
        }

        void Pick(int to)
        {
            if (to == tab) return;
            tab = to;
            picking = false;
            gui.ToTop();
            if (tab == 0) ListDevices();
        }
    }
}
