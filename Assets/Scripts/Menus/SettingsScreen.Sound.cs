using System;
using Downhill.Controls;
using Downhill.Haptics;
using Downhill.Radio;
using Downhill.Settings;
using Downhill.Sound;
using UnityEngine;

namespace Downhill.Menus
{
    public partial class SettingsScreen
    {
        const float ListenRetry = 2f;

        /// <summary>For the level bar. What it hears goes nowhere.</summary>
        readonly MicrophoneInput meter = new MicrophoneInput();
        string[] devices = new string[0];
        float nextListen;

        void ListDevices()
        {
            devices = Microphone.devices;
            nextListen = 0f;
        }

        /// <summary>Keeps the microphone open while its level bar is showing, and no longer.</summary>
        void Listen(bool on)
        {
            if (!on)
            {
                meter.Close();
                nextListen = 0f;
                return;
            }
            meter.Update();
            if (meter.Running || Time.unscaledTime < nextListen) return;
            ListDevices();
            nextListen = Time.unscaledTime + ListenRetry;
            meter.Begin(_ => { });
        }

        void DrawSound()
        {
            gui.Heading("Volume");
            Volume("Everything", SoundSettings.Master, v => SoundSettings.Master = v);
            Volume("Effects", SoundSettings.World, v => SoundSettings.World = v);
            Volume("Engines", SoundSettings.Engines, v => SoundSettings.Engines = v);
            Volume("Horns", SoundSettings.Horns, v => SoundSettings.Horns = v);
            Volume("CB radio", RadioSpeaker.Volume, v => RadioSpeaker.Volume = v);
            Volume("People nearby", VoiceSettings.Volume, v => VoiceSettings.Volume = v);
            gui.Text("Engines and horns are also turned down by Effects.");

            gui.Heading("Microphone");
            string picked = VoiceSettings.Device;
            bool missing = picked.Length > 0 && Array.IndexOf(devices, picked) < 0;
            gui.Stepper("Use", picked.Length == 0 ? "System default" : picked, StepDevice);
            if (missing) gui.Warning("That one isn't plugged in, so the default is used.");
            if (devices.Length == 0) gui.Warning("No microphone found.");
            bool open = VoiceSettings.OpenMic;
            float threshold = VoiceSettings.Threshold;
            gui.Bar("Level", SettingsRules.Meter(meter.Level), open ? SettingsRules.Meter(threshold) : (float?)null);
            gui.Choice("Send your voice", new[] { "Push to talk", "Open mic" }, open ? 1 : 0, to => VoiceSettings.OpenMic = to == 1);
            if (open)
            {
                gui.Stepper("Open mic starts above", $"{threshold:0.###}", by =>
                {
                    var steps = SettingsRules.Thresholds;
                    int at = SettingsRules.Nearest(steps, VoiceSettings.Threshold, 0.02f);
                    VoiceSettings.Threshold = steps[Mathf.Clamp(at + by, 0, steps.Length - 1)];
                });
                gui.Text("Speak, and the bar should pass the line. Keep quiet, and it should stay short of it.");
            }
            gui.OnOff("Hear myself", RadioSpeaker.HearMyself, on => RadioSpeaker.HearMyself = on);
            gui.Text("For testing alone, in a car. Use headphones. The CB always needs the talk button.");

            gui.Heading("Rumble");
            gui.OnOff("Gamepad rumble", Rumble.Enabled, on => Rumble.Enabled = on);
            Volume("Strength", Rumble.Strength, v => Rumble.Strength = v);
            GUILayout.BeginHorizontal();
            gui.Button("Test heavy", () => TestRumble(1f, 0f), GUILayout.ExpandWidth(false));
            gui.Button("Test light", () => TestRumble(0f, 1f), GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
            gui.Text(Rumble.Describe());
        }

        void Volume(string label, float value, Action<float> set) =>
            gui.Stepper(label, $"{Mathf.RoundToInt(value * 100f)}%", by => set(SettingsRules.Step(value, by, SettingsRules.VolumeStep, 0f, 1f)));

        /// <summary>Round the list: the default, then each microphone there is.</summary>
        void StepDevice(int by)
        {
            ListDevices();
            int at = Array.IndexOf(devices, VoiceSettings.Device) + 1; // 0 is the default, and anything gone
            at = (at + by + devices.Length + 1) % (devices.Length + 1);
            VoiceSettings.Device = at == 0 ? "" : devices[at - 1];
        }

        static void TestRumble(float low, float high)
        {
#if ENABLE_INPUT_SYSTEM
            var pad = DriverControls.CurrentGamepad;
            if (pad == null) { Debug.Log("Rumble test: no gamepad connected"); return; }
            Rumble.Pulse(pad, low, high, 0.6f);
#endif
        }
    }
}
