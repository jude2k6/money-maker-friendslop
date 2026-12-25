using Downhill.Controls;
using Downhill.Haptics;
using Downhill.OnFoot;
using Downhill.Towing;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// What the instruments of a car say: speed, revs, gear, slope, lean and warning lights. The one place they are worked
    /// out, for the dashboard on the screen, CarSound, and any dashboard modelled into a car later. Get it with
    /// <see cref="Of"/>.
    /// <para>
    /// Every machine works it out for every car, so it is as right for a passenger as for the driver. What a client can't
    /// see for itself comes from the host by way of NetworkCar: damage, lamps with the handbrake, the rocket, and what
    /// the driver's foot does (<see cref="ShowRemote"/>). The driver's own machine goes by their pedals, without the wait.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(5)] // once a client's car has worked out its speed, and before CarSound listens to the engine
    [RequireComponent(typeof(CarController))]
    public class CarReadings : MonoBehaviour
    {
        CarController car;
        CarBoarding boarding;
        CarHaptics haptics;
        CarBody body;
        CarLights lights;
        TowRope rope;
        RocketMisfire rocket;
        float pedal, push, tension;
        bool settled;

        public CarController Car => car;
        /// <summary>Forwards, m/s. Negative going backwards.</summary>
        public float Speed => car.ForwardSpeed;
        /// <summary>Where the rev counter's needle is, 0..1. The red begins at DashRules.Red.</summary>
        public float Revs => DashRules.Needle(Engine.Turning, Engine.Revs, Kind.idle <= 0f);
        /// <summary>"R", "1" and so on, or "-" with the engine off.</summary>
        public string Gear => DashRules.Gear(Engine.Turning, Reversing, Engine.Gear, Kind.gears);
        /// <summary>Degrees, positive with the nose up.</summary>
        public float Slope { get; private set; }
        /// <summary>Degrees, positive leaning to the right, up to 180 on its roof.</summary>
        public float Roll { get; private set; }

        public DashLight Brakes => DashRules.Brakes(car.damage);
        public DashLight EngineLight => DashRules.Engine(Wear, Wrecked);
        public DashLight LooseWheel => DashRules.Wheels(car.damage);
        public DashLight Headlights => DashRules.Headlights(Lit);
        public DashLight Handbrake => DashRules.Handbrake(Lit);
        /// <summary>It is leaning so far that it may tip over.</summary>
        public DashLight Leaning => DashRules.Leaning(Roll);

        // For CarSound.
        internal EngineSound Engine { get; private set; }
        internal EngineKind Kind { get; private set; }
        /// <summary>How broken the engine is, 0..1.</summary>
        internal float Wear => CarNoise.EngineWear(car.damage);

        Lamps Lit => lights != null ? lights.Lit : Lamps.None;
        bool Wrecked => boarding != null && boarding.Wrecked;
        bool Reversing => (Lit & Lamps.Reverse) != 0 || car.ForwardSpeed < -LampRules.BrakesAbove;

        /// <summary>The car's readings. The first to ask makes them.</summary>
        public static CarReadings Of(CarController car) => car.TryGetComponent(out CarReadings its) ? its : car.gameObject.AddComponent<CarReadings>();

        void Awake()
        {
            car = GetComponent<CarController>();
            boarding = GetComponent<CarBoarding>();
            haptics = GetComponent<CarHaptics>();
            body = GetComponent<CarBody>();
            lights = GetComponent<CarLights>();
            rope = GetComponent<TowRope>();
            rocket = GetComponent<RocketMisfire>();
            car.damage.EnsureArrays();
            Engine = new EngineSound((ulong)Random.Range(1, int.MaxValue));
            OnBodyChanged();
        }

        void OnEnable() { if (body != null) body.Changed += OnBodyChanged; }
        void OnDisable() { if (body != null) body.Changed -= OnBodyChanged; }

        void OnBodyChanged()
        {
            Kind = EngineKind.Of(body != null ? body.Loaner : null);
            Engine.Reset();
        }

        /// <summary>Network clients: how far the driver has the gas (positive) or the brake and reverse pedal (negative) down, -1..1.</summary>
        public void ShowRemote(float throttle) => pedal = throttle;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            float slope = DashRules.Slope(transform.forward.y), roll = DashRules.Roll(transform.right.y, transform.up.y);
            (Slope, Roll) = settled ? (DashRules.Follow(Slope, slope, dt), DashRules.Follow(Roll, roll, dt)) : (slope, roll);
            settled = true;
            RunEngine(dt);
        }

        void RunEngine(float dt)
        {
            float forward = car.ForwardSpeed, uphill = transform.forward.y;
            float mass = car.Body.mass, weight = mass / Mathf.Max(1f, car.emptyMass);
            float pace = forward >= 0f ? forward / car.maxSpeed : -forward / car.maxReverseSpeed / Kind.gears;

            float throttle = car.Simulate ? car.Input.throttle : haptics != null && haptics.locallyDriven ? DriverControls.Read().throttle : pedal;
            // The lamps also say so on a client: a car held at a stop by its brake pedal isn't revving.
            bool stopping = throttle < 0f && lights != null && lights.Braking && !lights.Reversing;
            float asked = EngineSound.Asked(throttle, forward, stopping);
            if (car.GroundedWheelCount == 0) pace = Mathf.Max(pace, asked); // nothing to hold it back
            bool cutOut = rocket != null && rocket.State.CutOut;
            push = Mathf.Lerp(push, cutOut ? 0f : asked * car.EnginePower, 1f - Mathf.Exp(-8f * dt));
            tension = Mathf.Lerp(tension, rope != null && rope.IsAttached ? rope.Tension01 : 0f, 1f - Mathf.Exp(-10f * dt));

            Engine.Step(dt, Kind, new EngineWork
            {
                running = !car.Driverless && !Wrecked,
                pace = pace, push = push, wear = Wear,
                labour = EngineSound.Labour(forward >= 0f ? uphill : -uphill, weight, tension),
                tone = car.motorForce / mass / 7.5f, // the stock car's
            });
        }
    }
}
