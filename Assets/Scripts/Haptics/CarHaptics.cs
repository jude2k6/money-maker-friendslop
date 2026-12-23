using System;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Towing;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Downhill.Haptics
{
    /// <summary>
    /// Turns what the car is going through into rumble for its driver's gamepad, following the
    /// "damage you can feel" pillar literally.
    /// <list type="bullet">
    /// <item>Bursts: crashes (scaled by how hard), hard landings, a wheel coming off, the tow rope tying on or snapping, the rocket relighting.</item>
    /// <item>Steady: rough ground under the wheels, sliding sideways, a loose wheel wobbling, the tow rope pulling taut, the winch, the rocket.</item>
    /// </list>
    /// Only the car you're driving rumbles. Online, crashes and the rope happen on the host,
    /// which forwards them through <see cref="ForwardToDriver"/>. Everything else is worked
    /// out on your own machine from what it can see.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CarHaptics : MonoBehaviour
    {
        [Tooltip("Set by whoever drives this car on this machine (LocalCarInput or NetworkCar).")]
        public bool locallyDriven;

        [Header("Bursts")]
        [Tooltip("Speed change in a hit, m/s, that gives full rumble.")]
        public float fullImpact = 12f;
        public float minImpact = 1.5f;
        [Tooltip("Air time, seconds, before a landing thumps.")]
        public float minAirTime = 0.3f;

        [Header("Steady")]
        public float roughness = 0.06f;
        public float slide = 0.3f;
        public float looseWheel = 0.35f;
        public float ropeTension = 0.6f;
        public float winch = 0.3f;
        public float rocket = 0.18f;

        /// <summary>
        /// Host side, for a car someone else drives: send a burst to its driver. Set by NetworkCar.
        /// Arguments: low, high, seconds.
        /// </summary>
        public Action<float, float, float> ForwardToDriver;

        CarController car;
        CarDamage carDamage;
        TowRope rope;
        Winch reel;
        RocketMisfire misfire;
        float[] lastCompression = new float[4];
        float airTime;
        float smoothRough, smoothSlide;

        void Awake()
        {
            car = GetComponent<CarController>();
            carDamage = GetComponent<CarDamage>();
            rope = GetComponent<TowRope>();
            reel = GetComponent<Winch>();
            misfire = GetComponent<RocketMisfire>();
        }

        void OnEnable()
        {
            if (carDamage != null) carDamage.Impact += OnImpact;
            car.WheelDetached += OnWheelDetached;
            if (rope != null) { rope.Attached += OnRopeAttached; rope.Snapped += OnRopeSnapped; }
            if (misfire != null) misfire.Banged += OnRocketBang;
        }

        void OnDisable()
        {
            if (carDamage != null) carDamage.Impact -= OnImpact;
            car.WheelDetached -= OnWheelDetached;
            if (rope != null) { rope.Attached -= OnRopeAttached; rope.Snapped -= OnRopeSnapped; }
            if (misfire != null) misfire.Banged -= OnRocketBang;
        }

        // ---------- Bursts ----------

        // These happen only on the machine simulating the car, so they're forwarded online.
        void OnImpact(float deltaV)
        {
            if (deltaV < minImpact) return;
            float s = Mathf.Clamp01(deltaV / fullImpact);
            Emit(s, s * 0.7f, 0.08f + 0.25f * s, simulationOnly: true);
        }

        void OnRopeAttached(CarController other)
        {
            Emit(0.15f, 0.45f, 0.08f, simulationOnly: true);
            var theirs = other != null ? other.GetComponent<CarHaptics>() : null;
            if (theirs != null) theirs.Emit(0.15f, 0.45f, 0.08f, simulationOnly: true);
        }

        void OnRopeSnapped(CarController other)
        {
            Emit(0.9f, 0.6f, 0.35f, simulationOnly: true);
            var theirs = other != null ? other.GetComponent<CarHaptics>() : null;
            if (theirs != null) theirs.Emit(0.9f, 0.6f, 0.35f, simulationOnly: true);
        }

        // Clients see the wheel come off themselves (from synced damage), so no forwarding.
        void OnWheelDetached(int wheel) => Emit(1f, 0.8f, 0.45f, simulationOnly: false);

        // Every machine is told of these too.
        void OnRocketBang() => Emit(1f, 0.7f, 0.3f, simulationOnly: false);

        /// <summary>
        /// Rumble this car's driver. simulationOnly marks events that only the simulating machine
        /// sees; those are forwarded to a remote driver.
        /// </summary>
        public void Emit(float low, float high, float seconds, bool simulationOnly)
        {
            if (car.Driverless) return; // nobody at the wheel to feel it
            if (locallyDriven) PulseLocal(low, high, seconds);
            else if (simulationOnly) ForwardToDriver?.Invoke(low, high, seconds);
        }

        /// <summary>Driver's side of a forwarded burst.</summary>
        public void PulseLocal(float low, float high, float seconds)
        {
#if ENABLE_INPUT_SYSTEM
            if (locallyDriven) Rumble.Pulse(DriverControls.CurrentGamepad, low, high, seconds);
#endif
        }

        // ---------- Steady effects and landings ----------

        void LateUpdate()
        {
#if ENABLE_INPUT_SYSTEM
            if (!locallyDriven || car.Driverless) return;
            Gamepad pad = DriverControls.CurrentGamepad;
            if (pad == null) return;

            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            float speed = car.Velocity.magnitude;
            int grounded = car.GroundedWheelCount;

            // Landing after air time.
            if (grounded == 0) airTime += dt;
            else
            {
                if (airTime > minAirTime && grounded >= 2)
                {
                    float s = Mathf.Clamp01(airTime / 1.5f);
                    Rumble.Pulse(pad, 0.4f + 0.6f * s, 0.3f * s, 0.12f + 0.15f * s);
                }
                airTime = 0f;
            }

            // Rough ground: how fast the suspension is moving. Off-road bumps and scree make it busy.
            float suspension = 0f;
            for (int i = 0; i < car.wheels.Length && i < lastCompression.Length; i++)
            {
                float c = car.wheels[i].compression;
                if (!car.IsDetached(i) && car.wheels[i].grounded) suspension += Mathf.Abs(c - lastCompression[i]) / dt;
                lastCompression[i] = c;
            }
            // Physics runs at its own rate, so per-frame suspension movement comes in spikes; smooth it.
            float k = 1f - Mathf.Exp(-12f * dt);
            smoothRough = Mathf.Lerp(smoothRough, Mathf.Clamp01(suspension * roughness) * Mathf.Clamp01(speed / 4f), k);
            float rough = smoothRough;

            // Sliding: sideways speed, as in a handbrake turn or losing grip on grass.
            float side = Mathf.Abs(Vector3.Dot(car.Velocity, transform.right));
            smoothSlide = Mathf.Lerp(smoothSlide, grounded >= 2 ? Mathf.Clamp01((side - 1.5f) / 8f) * slide : 0f, k);
            float sliding = smoothSlide;

            // Loose wheel: a throb at the same rate as the wobble you can see.
            float loose = 0f;
            for (int i = 0; i < CarDamageState.WheelCount; i++)
                if (!car.IsDetached(i)) loose = Mathf.Max(loose, car.damage.wheelLoose[i]);
            float fwd = Mathf.Abs(car.ForwardSpeed);
            float wobble = loose * Mathf.Min(1f, fwd / 10f) * (0.5f + 0.5f * Mathf.Sin(Time.time * (6f + fwd * 0.8f))) * looseWheel;

            // Tow rope: rumbles when taut, for both cars on it.
            float tension = RopeTensionOnThisCar() * ropeTension;

            if (reel != null && reel.IsOut) tension = Mathf.Max(tension, winch);

            // Rocket: a hum while it burns, so you can feel it die.
            float burn = misfire != null && misfire.State.Burning ? rocket : 0f;

            Rumble.SetContinuous(pad, this, Mathf.Max(wobble, tension, rough * 0.5f, burn), Mathf.Max(rough, sliding, burn));
#endif
        }

        float RopeTensionOnThisCar()
        {
            float t = rope != null && rope.IsAttached ? rope.Tension01 : 0f;
            foreach (var other in CarController.All)
            {
                if (other == car || other == null) continue;
                var theirs = other.GetComponent<TowRope>();
                if (theirs != null && theirs.Towed == car) t = Mathf.Max(t, theirs.Tension01);
            }
            return t;
        }
    }
}
