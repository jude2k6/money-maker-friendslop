using Downhill.Cars;
using Downhill.Controls;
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

        void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.F1)) showHelp = !showHelp;
            if (debugCar == null) return;
            var d = debugCar.damage;
            if (Input.GetKeyDown(KeyCode.F2)) d.axleBend = Mathf.Clamp(d.axleBend - 0.3f, -1f, 1f);
            if (Input.GetKeyDown(KeyCode.F3)) d.axleBend = Mathf.Clamp(d.axleBend + 0.3f, -1f, 1f);
            if (Input.GetKeyDown(KeyCode.F4)) d.steeringJam = Mathf.Clamp(d.steeringJam + 0.4f, -1f, 1f);
            if (Input.GetKeyDown(KeyCode.F5)) d.brakeFade = Mathf.Clamp01(d.brakeFade + 0.3f);
            if (Input.GetKeyDown(KeyCode.F6)) d.wheelLoose[0] = Mathf.Clamp01(d.wheelLoose[0] + 0.35f);
            if (Input.GetKeyDown(KeyCode.F7)) debugCar.DetachWheel(1);
            if (Input.GetKeyDown(KeyCode.F9)) d.Repair();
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
                string tow = rope != null && rope.IsAttached && rope.Towed != null ? $"  towing {rope.Towed.name}" : "";
                GUILayout.Label($"<b>{car.name}</b>  {Mathf.Abs(car.ForwardSpeed) * 3.6f:F0} km/h  " +
                                $"wheels down {car.GroundedWheelCount}{tow}\n   {car.damage.Describe()}", style);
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
                                "F6 loosen front-left wheel, F7 knock off front-right wheel, F9 repair, F1 hide help, F10 tuning panel, F11 controls", style);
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
