using System;
using Downhill.Controls;
using Downhill.Settings;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// Picture quality and teammate tags. Opened from the run's screens or the net menu. Works by mouse, keyboard
    /// or gamepad. Changes take effect at once and are saved.
    /// </summary>
    public class SettingsScreen : MonoBehaviour
    {
        const float Height = 460f;

        static SettingsScreen instance;

        readonly MenuGui gui = new MenuGui();
        readonly MenuGate gate = new MenuGate();
        bool visible;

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
            if (input.cancelPressed) Show(false);
            else gui.Update(input);
        }

        void OnGUI() => gui.Panel(visible, Height, false, Draw);

        void Draw()
        {
            gui.Title("Settings");
            gui.BeginBody();
            gui.Heading("Picture quality");
            gui.Tabs(Array.ConvertAll((QualityPreset[])Enum.GetValues(typeof(QualityPreset)), QualityRules.Name),
                (int)GraphicsQuality.Preset, to => GraphicsQuality.Preset = (QualityPreset)to);
            gui.Text("Shadows, resolution, smoothing, and how far trees and grass are drawn. It changes nothing about driving, fog or the storm's reach.");
            gui.Heading("Teammate tags");
            bool tags = GameSettings.TeammateTags;
            gui.Button("tags", tags ? "On" : "Off", () => GameSettings.TeammateTags = !tags, GUILayout.ExpandWidth(false));
            gui.Text("Names and distances over your crew, with a note when one is on foot or in trouble.");
            gui.EndBody();
            gui.Button("Close", Close, GUILayout.ExpandWidth(false));
        }
    }
}
