using Downhill.Controls;
using Downhill.Haptics;
using Downhill.OnFoot;
using Downhill.Radio;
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
        CarRadio radio;

        void Awake()
        {
            car = GetComponent<CarController>();
            radio = GetComponent<CarRadio>();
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
            if (TryGetComponent(out CarPaint paint)) paint.Claim(scheme.ToString());
            if (TryGetComponent(out CarBoarding boarding))
                boarding.GotOut += w => w.gameObject.AddComponent<LocalWalkerInput>().Begin(car, scheme, gamepadSlot, w.SetInput);
        }

        void Update()
        {
            if (car.Driverless) { if (radio != null) radio.SetTalkButton(false); return; } // LocalWalkerInput has the controls
            CarInputState s = DriverControls.Read(scheme, gamepadSlot);
            car.SetInput(s);
            if (radio != null) radio.SetTalkButton(s.talk);
        }
    }
}
