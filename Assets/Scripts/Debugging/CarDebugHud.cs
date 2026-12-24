using Downhill.Cars;
using Downhill.Controls;
using Downhill.Radio;
using Downhill.Towing;
using UnityEngine;

namespace Downhill.Debugging
{
    /// <summary>
    /// Prototype overlay, off until F1: speed, damage and tow state for every car, and the keys. Players have DriverHud
    /// instead. The debug keys damage or repair the first car so each damage type can be felt on demand, overlay or not.
    /// </summary>
    public class CarDebugHud : MonoBehaviour
    {
        [Tooltip("Car that the F-key debug damage applies to.")]
        public CarController debugCar;
        bool visible;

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
            if (Input.GetKeyDown(KeyCode.F1)) visible = !visible;
            if (debugCar == null || !debugCar.isActiveAndEnabled) return; // MountainTest keeps it off at first
            var d = debugCar.damage;
            if (Input.GetKeyDown(KeyCode.F2)) d.axleBend = Mathf.Clamp(d.axleBend - 0.3f, -1f, 1f);
            if (Input.GetKeyDown(KeyCode.F3)) d.axleBend = Mathf.Clamp(d.axleBend + 0.3f, -1f, 1f);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (Input.GetKeyDown(KeyCode.F4))
            {
                if (shift) SmashWindshield(debugCar);
                else d.steeringJam = Mathf.Clamp(d.steeringJam + 0.4f, -1f, 1f);
            }
            if (Input.GetKeyDown(KeyCode.F5))
            {
                if (shift) TearOffDoor(debugCar);
                else d.brakeFade = Mathf.Clamp01(d.brakeFade + 0.3f);
            }
            if (Input.GetKeyDown(KeyCode.F6))
            {
                if (shift) BreakOffMod(debugCar);
                else d.wheelLoose[0] = Mathf.Clamp01(d.wheelLoose[0] + 0.35f);
            }
            if (Input.GetKeyDown(KeyCode.F7)) debugCar.DetachWheel(1);
            if (Input.GetKeyDown(KeyCode.F8)) NextTestLoad();
            if (Input.GetKeyDown(KeyCode.F9)) Repair(debugCar);
            if (Input.GetKeyDown(KeyCode.F12) && shift) d.loosePanels = CarPanels.All;
#endif
        }

        // The tuning panel has buttons for these too.

        internal static void SmashWindshield(CarController car) => car.damage.windshield = Mathf.Clamp01(car.damage.windshield + 0.35f);

        /// <summary>The left door, and the right one next time.</summary>
        internal static void TearOffDoor(CarController car)
        {
            bool leftGone = (car.damage.tornPanels & CarPanels.LeftDoor) != 0;
            if (car.TryGetComponent(out CarDamage damage)) damage.TearOff(leftGone ? CarPanels.RightDoor : CarPanels.LeftDoor);
        }

        /// <summary>Any mod, including those no crash can break off.</summary>
        internal static void BreakOffMod(CarController car)
        {
            if (!car.TryGetComponent(out CarFitter fitter)) return;
            int i = System.Array.FindIndex(CarFitter.Config.mods, m => fitter.Build.Has(m.kind));
            if (i >= 0) fitter.BreakOff(CarFitter.Config.mods[i].kind);
        }

        internal static void Repair(CarController car)
        {
            car.damage.Repair();
            if (car.TryGetComponent(out CarFitter fitter)) fitter.RefitLostMods();
        }

        void OnGUI()
        {
            if (!visible) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true };
            GUILayout.BeginArea(new Rect(10, 10, 640, Screen.height - 20));

            foreach (var car in CarController.All)
            {
                if (car == null) continue;
                var rope = car.GetComponent<TowRope>();
                var radio = car.GetComponent<CarRadio>();
                string cb = radio == null || !radio.IsTalking ? "" : radio.NoMicrophone ? "  [CB: no microphone found]" : "  [CB: talking]";
                string tow = rope != null && rope.IsAttached && rope.Towed != null ? $"  towing {rope.Towed.name}" : car.TryGetComponent(out Winch winch) && winch.IsOut ? "  winching" : "";
                GUILayout.Label($"<b>{car.name}</b>  {Mathf.Abs(car.ForwardSpeed) * 3.6f:F0} km/h  " +
                                $"wheels down {car.GroundedWheelCount}{tow}{cb}\n   {car.damage.Describe()}", style);
                // On clients this leaves out anyone riding on the car.
                if (car.TryGetComponent(out CarLoad load) && load.Balance.mass > 0f)
                    GUILayout.Label("   " + load.Describe() + (car == debugCar && testLoad > 0 ? $"  (test load: {TestLoads[testLoad].name})" : ""), style);
            }

            GUILayout.Space(8);
            GUILayout.Label("Keys: " + DriverControls.KeyboardHelp(), style);
            GUILayout.Label(DriverControls.GamepadHelp(), style);
#if ENABLE_INPUT_SYSTEM
            if (GUILayout.Button("Controls (F11): change any driving key or button", GUILayout.Width(360))) ControlsScreen.Toggle();
#endif
            GUILayout.Label("Debug: F2/F3 bend axle L/R, F4 jam steering, F5 fade brakes,\n" +
                            "F6 loosen front-left wheel, F7 knock off front-right wheel, F8 next test load, F9 repair, F1 hide this, F10 tuning panel, F11 controls, F12 paint shop, Shift+F12 spring every door and lid,\n" +
                            "Shift+F4 smash windshield, Shift+F5 tear off a door, Shift+F6 break off a mod (fit one with F10)", style);
            GUILayout.EndArea();
        }
    }
}
