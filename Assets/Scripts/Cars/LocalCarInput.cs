using Downhill.Controls;
using Downhill.Haptics;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Local (split-screen) driving. Two keyboard schemes so two people can share one keyboard,
    /// each with their own gamepad. The actual keys come from that player's rebindable profile
    /// in <see cref="ControlBindings"/>: WASD is Player 1, Arrows is Player 2, Both is the online set.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class LocalCarInput : MonoBehaviour
    {
        public enum Scheme { WASD, Arrows, Both }

        public Scheme scheme = Scheme.WASD;
        [Tooltip("Which gamepad drives this car: 0 for the first, 1 for the second, -1 for whichever was used last.")]
        public int gamepadSlot = DriverControls.AnyGamepad;

        CarController car;

        void Awake()
        {
            car = GetComponent<CarController>();
            var haptics = GetComponent<CarHaptics>();
            if (haptics != null)
            {
                haptics.locallyDriven = true;
                haptics.gamepadSlot = gamepadSlot;
            }
        }

        void Start()
        {
            // The scene builder sets the slot after Awake has run in the editor, so re-apply it.
            var haptics = GetComponent<CarHaptics>();
            if (haptics != null) haptics.gamepadSlot = gamepadSlot;
        }

        void Update() => car.SetInput(DriverControls.Read(scheme, gamepadSlot));
    }
}
