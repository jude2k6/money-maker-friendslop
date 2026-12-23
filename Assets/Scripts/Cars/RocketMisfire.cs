using Downhill.Rules;
using Downhill.Rules.Garage;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// The rocket booster's downside: now and then the engine dies, then lights again with a kick that throws
    /// the car forward and a little sideways. CarFitter switches this on with the mod. Only the machine
    /// simulating the car runs it. NetworkCar sends everyone else the State, for RocketEffects and the rumble.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class RocketMisfire : MonoBehaviour
    {
        [Tooltip("Speed gained when it lights again, m/s.")]
        public float kick = 4f;
        [Tooltip("The most it can spin the car when it lights again, radians per second.")]
        public float swerve = 0.6f;

        /// <summary>What the rocket is doing now.</summary>
        public RocketState State { get; private set; }
        /// <summary>It relit with a bang. Raised on every machine.</summary>
        public event System.Action Banged;

        CarController car;
        MisfireTimer timer;

        void Awake()
        {
            car = GetComponent<CarController>();
            timer = new MisfireTimer(new SeededRandom((uint)Random.Range(int.MinValue, int.MaxValue)));
        }

        void OnDisable()
        {
            car.EnginePower = 1f;
            State = State.Next(throttle: false, cutOut: false, bang: false);
        }

        /// <summary>Network clients: show what the host's rocket is doing. Bangs from before we joined aren't heard.</summary>
        public void ShowRemote(RocketState now, bool initial)
        {
            bool bang = !initial && now.Bangs != State.Bangs;
            State = now;
            if (bang) Banged?.Invoke();
        }

        void FixedUpdate()
        {
            if (!car.Simulate) return;
            bool throttle = car.Input.throttle > 0.1f;
            bool bang = timer.Step(Time.fixedDeltaTime, throttle);
            car.EnginePower = timer.CutOut ? 0f : 1f;
            State = State.Next(throttle, timer.CutOut, bang);
            if (!bang) return;
            Banged?.Invoke();
            car.Body.AddForce(transform.forward * kick, ForceMode.VelocityChange);
            car.Body.AddTorque(transform.up * Random.Range(-swerve, swerve), ForceMode.VelocityChange);
        }
    }
}
