using Downhill.Cars;
using Downhill.Controls;
using Downhill.Radio;
using Downhill.Towing;
using UnityEngine;

namespace Downhill.Debugging
{
    /// <summary>
    /// Prototype overlay: speed, damage and tow state for every car, plus debug keys to
    /// damage or repair the first car so each damage type can be felt on demand.
    /// </summary>
    public class CarDebugHud : MonoBehaviour
    {
        [Tooltip("Car that the F-key debug damage applies to.")]
        public CarController debugCar;
        public bool showHelp = true;

        static readonly (string name, float kg, Vector3 at)[] TestLoads =
        {
            ("none", 0f, Vector3.zero),
            ("300 kg in the back", 300f, new Vector3(0f, 0.8f, -1.7f)),
            ("300 kg on the bonnet", 300f, new Vector3(0f, 1.1f, 1.5f)),
            ("300 kg on the roof", 300f, new Vector3(0f, 1.95f, -0.3f)),
            ("300 kg on the left", 300f, new Vector3(-0.8f, 0.8f, 0f)),
        };
        int testLoad;

        void NextTestLoad()
        {
            if (!debugCar.TryGetComponent(out CarLoad load)) return;
            testLoad = (testLoad + 1) % TestLoads.Length;
            var next = TestLoads[testLoad];
            load.Set("debug", next.kg, next.at);
        }

        void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.F1)) showHelp = !showHelp;
            if (debugCar == null || !debugCar.isActiveAndEnabled) return; // MountainTest keeps it off at first
            var d = debugCar.damage;
            if (Input.GetKeyDown(KeyCode.F2)) d.axleBend = Mathf.Clamp(d.axleBend - 0.3f, -1f, 1f);
            if (Input.GetKeyDown(KeyCode.F3)) d.axleBend = Mathf.Clamp(d.axleBend + 0.3f, -1f, 1f);
            if (Input.GetKeyDown(KeyCode.F4)) d.steeringJam = Mathf.Clamp(d.steeringJam + 0.4f, -1f, 1f);
            if (Input.GetKeyDown(KeyCode.F5)) d.brakeFade = Mathf.Clamp01(d.brakeFade + 0.3f);
            if (Input.GetKeyDown(KeyCode.F6)) d.wheelLoose[0] = Mathf.Clamp01(d.wheelLoose[0] + 0.35f);
            if (Input.GetKeyDown(KeyCode.F7)) debugCar.DetachWheel(1);
            if (Input.GetKeyDown(KeyCode.F8)) NextTestLoad();
            if (Input.GetKeyDown(KeyCode.F9)) d.Repair();
            if (Input.GetKeyDown(KeyCode.F12) && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))) d.loosePanels = CarPanels.All;
#endif
        }

        void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true };
            GUILayout.BeginArea(new Rect(10, 10, 640, Screen.height - 20));

            foreach (var car in CarController.All)
            {
                if (car == null) continue;
                var rope = car.GetComponent<TowRope>();
                var radio = car.GetComponent<CarRadio>();
                string cb = radio == null || !radio.IsTalking ? "" : radio.NoMicrophone ? "  [CB: no microphone found]" : "  [CB: talking]";
                string tow = rope != null && rope.IsAttached && rope.Towed != null ? $"  towing {rope.Towed.name}" : "";
                GUILayout.Label($"<b>{car.name}</b>  {Mathf.Abs(car.ForwardSpeed) * 3.6f:F0} km/h  " +
                                $"wheels down {car.GroundedWheelCount}{tow}{cb}\n   {car.damage.Describe()}", style);
                // Clients don't simulate the car, so they have no balance to show.
                if (car.Simulate && car.TryGetComponent(out CarLoad load))
                    GUILayout.Label("   " + load.Describe() + (car == debugCar && testLoad > 0 ? $"  (test load: {TestLoads[testLoad].name})" : ""), style);
            }

            if (showHelp)
            {
                GUILayout.Space(8);
                if (IsSplitScreen())
                {
                    GUILayout.Label("P1: " + DriverControls.KeyboardHelp(LocalCarInput.Scheme.WASD), style);
                    GUILayout.Label("P1 " + DriverControls.GamepadHelp(LocalCarInput.Scheme.WASD) + " (first gamepad)", style);
                    GUILayout.Label("P2: " + DriverControls.KeyboardHelp(LocalCarInput.Scheme.Arrows), style);
                    GUILayout.Label("P2 " + DriverControls.GamepadHelp(LocalCarInput.Scheme.Arrows) + " (second gamepad)", style);
                }
                else
                {
                    GUILayout.Label("Keys: " + DriverControls.KeyboardHelp(LocalCarInput.Scheme.Both), style);
                    GUILayout.Label(DriverControls.GamepadHelp(LocalCarInput.Scheme.Both), style);
                }
#if ENABLE_INPUT_SYSTEM
                if (GUILayout.Button("Controls (F11): change any driving key or button", GUILayout.Width(360))) ControlsScreen.Toggle();
#endif
                GUILayout.Label("Debug (P1): F2/F3 bend axle L/R, F4 jam steering, F5 fade brakes,\n" +
                                "F6 loosen front-left wheel, F7 knock off front-right wheel, F8 next test load, F9 repair, F1 hide help, F10 tuning panel, F11 controls, F12 paint shop, Shift+F12 spring every door and lid", style);
            }
            GUILayout.EndArea();
        }

        /// <summary>Split-screen cars drive through LocalCarInput; online cars don't.</summary>
        static bool IsSplitScreen()
        {
            foreach (var car in CarController.All)
                if (car != null && car.GetComponent<LocalCarInput>() != null) return true;
            return false;
        }
    }
}
