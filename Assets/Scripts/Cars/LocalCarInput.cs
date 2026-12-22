using Downhill.Controls;
using Downhill.Haptics;
using Downhill.OnFoot;
using Downhill.Radio;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Drives the car without a network game, for the solo test scenes. Online, NetworkCar does this.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class LocalCarInput : MonoBehaviour
    {
        CarController car;
        CarRadio radio;

        void Awake()
        {
            car = GetComponent<CarController>();
            radio = GetComponent<CarRadio>();
            if (TryGetComponent(out CarHaptics haptics)) haptics.locallyDriven = true;
        }

        void Start()
        {
            if (TryGetComponent(out CarPaint paint)) paint.Claim();
            if (TryGetComponent(out CarBoarding boarding))
                boarding.GotOut += w => w.gameObject.AddComponent<LocalWalkerInput>().Begin(car, w.SetInput);
        }

        void Update()
        {
            if (car.Driverless) { if (radio != null) radio.SetTalkButton(false); return; } // LocalWalkerInput has the controls
            CarInputState s = DriverControls.Read();
            car.SetInput(s);
            if (radio != null) radio.SetTalkButton(s.talk);
        }
    }
}
