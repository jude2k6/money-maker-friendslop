using Downhill.Rules;
using Downhill.Rules.Garage;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// The rocket booster's downside: now and then the engine dies, then lights again with a kick that throws
    /// the car forward and a little sideways. CarFitter switches this on with the mod. Only the machine
    /// simulating the car runs it; everyone else sees the car lurch.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class RocketMisfire : MonoBehaviour
    {
        [Tooltip("Speed gained when it lights again, m/s.")]
        public float kick = 4f;
        [Tooltip("The most it can spin the car when it lights again, radians per second.")]
        public float swerve = 0.6f;

        CarController car;
        MisfireTimer timer;

        void Awake()
        {
            car = GetComponent<CarController>();
            timer = new MisfireTimer(new SeededRandom((uint)Random.Range(int.MinValue, int.MaxValue)));
        }

        void OnDisable() => car.EnginePower = 1f;

        void FixedUpdate()
        {
            if (!car.Simulate) return;
            bool bang = timer.Step(Time.fixedDeltaTime, car.Input.throttle > 0.1f);
            car.EnginePower = timer.CutOut ? 0f : 1f;
            if (!bang) return;
            car.Body.AddForce(transform.forward * kick, ForceMode.VelocityChange);
            car.Body.AddTorque(transform.up * Random.Range(-swerve, swerve), ForceMode.VelocityChange);
        }
    }
}
