using System;
using System.Collections.Generic;
using System.IO;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Haptics;
using Downhill.Radio;
using Downhill.Rules.Garage;
using Downhill.Sound;
using UnityEngine;

namespace Downhill.Debugging
{
    /// <summary>
    /// In-game sliders for handling and the tow rope, applied live to every car. Works in a
    /// Linux build where there is no inspector. Save writes JSON to the player's data folder,
    /// and in the editor also to Assets/Settings so the scene builder and git pick it up.
    /// Builds from the garage can be tried on one car at a time; the sliders tune the car underneath them.
    /// Toggle with F10.
    /// </summary>
    public class TuningPanel : MonoBehaviour
    {
        public bool visible;
        [Tooltip("Load the saved tuning when play starts.")]
        public bool loadOnStart = true;

        static TuningPanel instance;
        public static bool IsOpen => instance != null && instance.visible;

        void Awake() => instance = this;

        const int WindowId = 0x7475; // any id unique among OnGUI windows

        CarTuning tuning;
        readonly HashSet<CarController> tuned = new HashSet<CarController>();
        Rect window = new Rect(0, 0, 380, 640);
        Vector2 scroll;
        string status = "";

        void Start()
        {
            window.x = Screen.width - window.width - 10;
            window.y = 10;
            tuning = null;
            if (loadOnStart && TryLoad(out var loaded, out _)) { tuning = loaded; ApplyAll(); }
        }

        void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.F10)) visible = !visible;
#endif
            if (tuning == null && CarController.All.Count > 0) tuning = CarTuning.From(CarController.All[0]);
            if (tuning == null) return;
            // Online, cars turn up long after the saved tuning was loaded.
            foreach (var car in CarController.All)
                if (tuned.Add(car)) tuning.ApplyTo(car);
        }

        void OnGUI()
        {
            if (!visible || tuning == null) return;
            window = GUILayout.Window(WindowId, window, DrawWindow, "Tuning (F10)");
        }

        void DrawWindow(int id)
        {
            var t = tuning;
            bool changed = false;
            scroll = GUILayout.BeginScrollView(scroll);

            BuildSection();

            Section("Body");
            changed |= Slider("Mass (kg)", ref t.mass, 400f, 3000f);
            changed |= Slider("Centre of mass height", ref t.centerOfMassHeight, -0.5f, 1f);

            Section("Suspension");
            changed |= Slider("Rest length", ref t.restLength, 0.15f, 0.9f);
            changed |= Slider("Spring stiffness", ref t.springStiffness, 3000f, 60000f);
            changed |= Slider("Spring damping", ref t.springDamping, 200f, 10000f);

            Section("Engine and brakes");
            changed |= Slider("Motor force", ref t.motorForce, 1000f, 30000f);
            changed |= Slider("Top speed (m/s)", ref t.maxSpeed, 5f, 60f);
            changed |= Slider("Brake force", ref t.brakeForce, 2000f, 40000f);
            changed |= Slider("Rolling resistance", ref t.rollingResistance, 0f, 0.5f);

            Section("Grip");
            changed |= Slider("Sideways grip (floaty < > sticky)", ref t.lateralGrip, 1f, 30f);
            changed |= Slider("Friction cap", ref t.frictionCoefficient, 0.3f, 2.5f);
            changed |= Slider("Handbrake rear grip", ref t.handbrakeRearGrip, 0f, 1f);

            Section("Steering");
            changed |= Slider("Max steer angle", ref t.maxSteerAngle, 10f, 50f);
            changed |= Slider("Steer angle at top speed", ref t.highSpeedSteerAngle, 2f, 40f);
            changed |= Slider("Steer speed", ref t.steerSpeed, 1f, 20f);

            Section("Feel");
            changed |= Slider("Air control", ref t.airControl, 0f, 10f);
            changed |= Slider("Downforce", ref t.downforce, 0f, 1f);

            Section("Tow rope");
            changed |= Slider("Length", ref t.ropeLength, 1f, 20f);
            changed |= Slider("Stretch spring", ref t.ropeSpring, 1000f, 100000f);
            changed |= Slider("Stretch damper", ref t.ropeDamper, 0f, 10000f);
            bool unbreakable = GUILayout.Toggle(t.ropeUnbreakable, "Unbreakable");
            if (unbreakable != t.ropeUnbreakable) { t.ropeUnbreakable = unbreakable; changed = true; }
            if (!t.ropeUnbreakable) changed |= Slider("Snap force", ref t.ropeBreakForce, 20000f, 600000f);
            changed |= Slider("Attach range", ref t.attachRange, 1f, 10f);

            Section("Sound (saved right away)");
            float world = SoundSettings.World, engines = SoundSettings.Engines, horns = SoundSettings.Horns;
            if (Slider("Volume of everything but voices", ref world, 0f, 1f)) SoundSettings.World = world;
            if (Slider("Engines", ref engines, 0f, 1f)) SoundSettings.Engines = engines;
            if (Slider("Horns", ref horns, 0f, 1f)) SoundSettings.Horns = horns;

            Section("CB radio");
            Slider("Volume", ref RadioSpeaker.Volume, 0f, 1f);
            RadioSpeaker.HearMyself = GUILayout.Toggle(RadioSpeaker.HearMyself, "Hear myself (to test the microphone; use headphones)");

            Section("Voice (saved right away)");
            bool openMic = GUILayout.Toggle(VoiceSettings.OpenMic, "Open mic (otherwise hold the talk button)");
            if (openMic != VoiceSettings.OpenMic) VoiceSettings.OpenMic = openMic;
            float threshold = VoiceSettings.Threshold;
            if (Slider("Open mic threshold", ref threshold, 0.002f, 0.2f)) VoiceSettings.Threshold = threshold;
            float voices = VoiceSettings.Volume;
            if (Slider("Volume of people nearby", ref voices, 0f, 1f)) VoiceSettings.Volume = voices;

            Section("Rumble (saved right away)");
            bool rumbleOn = GUILayout.Toggle(Rumble.Enabled, "Rumble on");
            if (rumbleOn != Rumble.Enabled) Rumble.Enabled = rumbleOn;
            float strength = Rumble.Strength;
            if (Slider("Strength", ref strength, 0f, 1f)) Rumble.Strength = strength;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Test heavy")) TestRumble(1f, 0f);
            if (GUILayout.Button("Test light")) TestRumble(0f, 1f);
            GUILayout.EndHorizontal();
            GUILayout.Label(Rumble.Describe(), new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 11 });

            GUILayout.EndScrollView();

            if (changed) ApplyAll();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save")) Save();
            if (GUILayout.Button("Load"))
            {
                if (TryLoad(out var loaded, out string from)) { tuning = loaded; ApplyAll(); status = "Loaded " + from; }
                else status = "No saved tuning yet";
            }
            if (GUILayout.Button("Copy JSON")) { GUIUtility.systemCopyBuffer = tuning.ToJson(); status = "Copied to clipboard"; }
            GUILayout.EndHorizontal();
            if (status.Length > 0) GUILayout.Label(status);

            GUI.DragWindow();
        }

        static readonly string[] Bodies = { "Own car", "Milk float", "Golf cart", "Hearse" }; // in LoanerBody order
        CarController buildCar;

        void BuildSection()
        {
            Section("Try a build (not saved)");
            var cars = CarController.All;
            if (buildCar == null && cars.Count > 0) buildCar = cars[0];
            if (buildCar == null || !buildCar.TryGetComponent(out CarFitter fitter)) return;
            if (!buildCar.Simulate)
            {
                GUILayout.Label("Only the host can change builds.");
                return;
            }

            int index = 0;
            for (int i = 0; i < cars.Count; i++) if (cars[i] == buildCar) index = i;
            if (GUILayout.Button($"Car {index + 1} of {cars.Count}: {buildCar.name}  (next)")) buildCar = cars[(index + 1) % cars.Count];

            CarBuild build = fitter.Build;
            // A loaner can't be changed, so for one of those this is all there is.
            int its = build.Loaner is LoanerBody loaner ? (int)loaner + 1 : 0, picked = GUILayout.Toolbar(its, Bodies);
            if (picked != its) fitter.Build = build = picked == 0 ? default : CarBuild.Of((LoanerBody)(picked - 1));
            if (its == 0 && picked == 0) PickMods(fitter, build); // never more buttons than this frame was laid out for

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Smash glass")) CarDebugHud.SmashWindshield(buildCar);
            if (GUILayout.Button("Tear off door")) CarDebugHud.TearOffDoor(buildCar);
            if (GUILayout.Button("Lose a mod")) CarDebugHud.BreakOffMod(buildCar);
            if (GUILayout.Button("Repair")) CarDebugHud.Repair(buildCar);
            GUILayout.EndHorizontal();
        }

        static void PickMods(CarFitter fitter, CarBuild build)
        {
            build.Wheelbase = (Wheelbase)GUILayout.Toolbar((int)build.Wheelbase, Enum.GetNames(typeof(Wheelbase)));
            bool full = build.ModCount >= CarFitter.Config.modSlots;
            foreach (var mod in CarFitter.Config.mods)
            {
                bool has = build.Has(mod.kind);
                GUI.enabled = has || !full;
                if (GUILayout.Toggle(has, mod.name) != has) build = has ? build.Without(mod.kind) : build.With(mod.kind);
            }
            GUI.enabled = true;
            if (GUILayout.Button("Back to stock")) build = default;
            fitter.Build = build;
        }

        static void TestRumble(float low, float high)
        {
#if ENABLE_INPUT_SYSTEM
            var pad = DriverControls.CurrentGamepad;
            if (pad == null) { Debug.Log("Rumble test: no gamepad connected"); return; }
            Rumble.Pulse(pad, low, high, 0.6f);
#endif
        }

        static void Section(string title) => GUILayout.Label($"<b>{title}</b>", new GUIStyle(GUI.skin.label) { richText = true });

        static bool Slider(string label, ref float value, float min, float max)
        {
            GUILayout.Label($"{label}: {value:0.###}");
            float v = GUILayout.HorizontalSlider(value, min, max);
            if (Mathf.Approximately(v, value)) return false;
            value = v;
            return true;
        }

        void ApplyAll()
        {
            foreach (var car in CarController.All) tuning.ApplyTo(car);
        }

        void Save()
        {
            string json = tuning.ToJson();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CarTuning.PersistentPath));
                File.WriteAllText(CarTuning.PersistentPath, json);
                status = "Saved " + CarTuning.PersistentPath;
#if UNITY_EDITOR
                Directory.CreateDirectory(Path.GetDirectoryName(CarTuning.ProjectPath));
                File.WriteAllText(CarTuning.ProjectPath, json);
                status += "\nand " + CarTuning.ProjectPath + " (rebuild the scene to bake it into the prefab)";
#endif
            }
            catch (Exception e)
            {
                status = "Save failed: " + e.Message;
            }
        }

        /// <summary>The player's saved file wins; otherwise the project copy (editor only).</summary>
        static bool TryLoad(out CarTuning loaded, out string from)
        {
            loaded = null;
            from = null;
            string[] paths =
            {
                CarTuning.PersistentPath,
#if UNITY_EDITOR
                CarTuning.ProjectPath,
#endif
            };
            foreach (string p in paths)
            {
                if (!File.Exists(p)) continue;
                try
                {
                    loaded = CarTuning.FromJson(File.ReadAllText(p));
                    from = p;
                    return true;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"Couldn't read tuning from {p}: {e.Message}");
                }
            }
            return false;
        }
    }
}
