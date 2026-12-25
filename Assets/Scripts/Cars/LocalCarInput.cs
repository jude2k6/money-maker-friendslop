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
        CarBoarding boarding;

        void Awake()
        {
            car = GetComponent<CarController>();
            car.Held = true;
            radio = GetComponent<CarRadio>();
            if (TryGetComponent(out CarHaptics haptics)) haptics.locallyDriven = true;
        }

        void Start()
        {
            if (TryGetComponent(out CarPaint paint)) paint.Claim();
            if (TryGetComponent(out boarding))
                boarding.GotOut += w => w.gameObject.AddComponent<LocalWalkerInput>().Begin(w.SetInput);
        }

        void Update()
        {
            if (car.Driverless) // LocalWalkerInput has the controls, apart from talking
            {
                if (radio == null) return;
                radio.Control(DriverControls.TalkHeld, onFoot: true);
                if (boarding != null && boarding.Walker != null) boarding.Walker.Talking = radio.IsSpeaking;
                return;
            }
            CarInputState s = DriverControls.Read();
            car.SetInput(s);
            if (radio != null) radio.Control(s.talk, onFoot: false);
        }
    }
}
