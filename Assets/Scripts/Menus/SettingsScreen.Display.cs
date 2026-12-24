using System;
using Downhill.CameraRig;
using Downhill.Controls;
using Downhill.Settings;
using UnityEngine;

namespace Downhill.Menus
{
    public partial class SettingsScreen
    {
        // What the window and resolution rows show, which is what is in use until one is changed.
        ScreenChoice wanted;
        bool picking;

        void DrawDisplay()
        {
            gui.Heading("Screen");
            var now = DisplaySettings.Current;
            var choice = picking ? wanted : now;
            gui.Choice("Show the game", new[] { "Full screen", "In a window" }, choice.window ? 1 : 0, to => PickWindow(to == 1));
            gui.Stepper("Resolution", $"{choice.width} x {choice.height}", StepSize);
            bool was = GUI.enabled;
            GUI.enabled = was && !choice.Equals(now);
            gui.Button("Apply", Try, GUILayout.ExpandWidth(false));
            GUI.enabled = was;
            gui.OnOff("Wait for the screen (vsync)", DisplaySettings.VSync, on => DisplaySettings.VSync = on);
            gui.Choice("Frame cap", Array.ConvertAll(DisplayRules.FrameCaps, DisplayRules.FrameCapName),
                Array.IndexOf(DisplayRules.FrameCaps, DisplaySettings.FrameCap), to => DisplaySettings.FrameCap = DisplayRules.FrameCaps[to]);
            if (DisplaySettings.VSync) gui.Text("With vsync on, the screen's own rate is the limit and the cap does nothing.");
            gui.Choice("Text size", Array.ConvertAll(SettingsRules.TextScales, s => $"{Mathf.RoundToInt(s * 100f)}%"),
                SettingsRules.Nearest(SettingsRules.TextScales, GameSettings.TextScale, 1f), to => GameSettings.TextScale = SettingsRules.TextScales[to]);

            gui.Heading("Picture quality");
            gui.Tabs(Array.ConvertAll((QualityPreset[])Enum.GetValues(typeof(QualityPreset)), QualityRules.Name),
                (int)GraphicsQuality.Preset, to => GraphicsQuality.Preset = (QualityPreset)to);
            gui.Text("Shadows, resolution, smoothing, and how far trees and grass are drawn. It changes nothing about driving, fog or the storm's reach.");
        }

        void PickWindow(bool window)
        {
            var choice = picking ? wanted : DisplaySettings.Current;
            if (choice.window == window) return;
            var sizes = DisplaySettings.Sizes(window);
            // Full screen starts at the screen's own size, and a window at the biggest that fits.
            var size = sizes.Count > 0 ? sizes[DisplayRules.Nearest(sizes, DisplaySettings.Desktop)] : (w: choice.width, h: choice.height);
            wanted = new ScreenChoice(window, size.w, size.h);
            picking = true;
        }

        void StepSize(int by)
        {
            var choice = picking ? wanted : DisplaySettings.Current;
            var sizes = DisplaySettings.Sizes(choice.window);
            if (sizes.Count == 0) return;
            var size = sizes[Mathf.Clamp(DisplayRules.Nearest(sizes, (choice.width, choice.height)) + by, 0, sizes.Count - 1)];
            wanted = new ScreenChoice(choice.window, size.w, size.h);
            picking = true;
        }

        void Try()
        {
            if (!picking) return;
            picking = false;
            DisplaySettings.Try(wanted);
            gui.Reset(ConfirmDeaf);
        }

        void Undo()
        {
            DisplaySettings.GoBack();
            gui.Reset();
            gate.Shut();
        }

        void Keep()
        {
            DisplaySettings.Keep();
            gui.Reset();
        }

        /// <summary>Going back comes first, so that a press on a screen that can't be seen does no harm.</summary>
        void DrawConfirm()
        {
            gui.Title("Keep this screen?");
            gui.BeginBody();
            gui.Text($"Going back in {DisplaySettings.Trial.SecondsLeft(Time.unscaledTime)} seconds.");
            GUILayout.BeginHorizontal();
            gui.Button("Go back", Undo, GUILayout.ExpandWidth(false));
            gui.Button("Keep it", Keep, GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
            gui.EndBody();
        }

        void DrawView()
        {
            gui.Heading("View");
            gui.Choice("Camera", new[] { "Third person", "First person" }, GameSettings.FirstPerson ? 1 : 0, to => GameSettings.FirstPerson = to == 1);
            gui.Text($"{DriverControls.ViewHelp()} switches it at any time.");
            gui.Stepper("Field of view, third person", GameSettings.ThirdPersonFov.ToString(),
                by => GameSettings.ThirdPersonFov += by * SettingsRules.FovStep);
            gui.Choice("Field of view, first person", Array.ConvertAll(ViewMath.FieldsOfView, f => f.ToString()),
                ViewMath.NearestField(GameSettings.FirstPersonField), to => GameSettings.FirstPersonField = ViewMath.FieldsOfView[to]);
            gui.OnOff("Widen the view with speed", GameSettings.FovWidensWithSpeed, on => GameSettings.FovWidensWithSpeed = on);

            gui.Heading("Looking round");
            Sensitivity("Mouse speed", GameSettings.MouseSensitivity, v => GameSettings.MouseSensitivity = v);
            gui.OnOff("Invert mouse up and down", GameSettings.InvertMouseY, on => GameSettings.InvertMouseY = on);
            Sensitivity("Stick speed", GameSettings.StickSensitivity, v => GameSettings.StickSensitivity = v);
            gui.OnOff("Invert stick up and down", GameSettings.InvertStickY, on => GameSettings.InvertStickY = on);
            gui.Choice("Swing back after", Array.ConvertAll(SettingsRules.RecentreDelays, s => s == 0f ? "Off" : $"{s:0.#} s"),
                SettingsRules.Nearest(SettingsRules.RecentreDelays, GameSettings.RecentreDelay, SettingsRules.UsualRecentreDelay),
                to => GameSettings.RecentreDelay = SettingsRules.RecentreDelays[to]);

            gui.Heading("On foot");
            gui.Choice("Sprint button", new[] { "Usual", "Hold", "Toggle" }, (int)GameSettings.SprintMode, to => GameSettings.SprintMode = (SprintMode)to);
            gui.Text("Usual: hold a key, click a gamepad's stick to switch it on. Switched on, it ends when you stop.");

            gui.Heading("On screen");
            gui.Choice("Speed in", new[] { "km/h", "mph" }, GameSettings.SpeedInMph ? 1 : 0, to => GameSettings.SpeedInMph = to == 1);
            gui.OnOff("Teammate tags", GameSettings.TeammateTags, on => GameSettings.TeammateTags = on);
            gui.Text("Names and distances over your crew, with a note when one is on foot or in trouble.");
            gui.OnOff("Route strip", GameSettings.RouteStrip, on => GameSettings.RouteStrip = on);
            gui.Text("The bar on the left: how far it is to the next camp, and where the storm and your crew are.");
            gui.Choice("Pings and quick chat", new[] { "On", "No sound", "Off" }, (int)GameSettings.Callouts, to => GameSettings.Callouts = (CalloutMode)to);
            gui.Text($"{DriverControls.PingHelp()} marks what you point at for the crew. Hold it to say more, or for quick chat. Muting someone hides theirs.");
            gui.OnOff("Hints", GameSettings.Hints, on => GameSettings.Hints = on);
            gui.Text("Short advice the first time something matters.");
            gui.Button("Show hints again", Menus.Hints.ShowAgain, GUILayout.ExpandWidth(false));
        }

        void Sensitivity(string label, float value, Action<float> set) =>
            gui.Stepper(label, $"{value:0.##}x", by =>
                set(SettingsRules.Step(value, by, SettingsRules.SensitivityStep, SettingsRules.LeastSensitivity, SettingsRules.MostSensitivity)));
    }
}
