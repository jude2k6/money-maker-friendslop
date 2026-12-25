using System;
using System.Collections.Generic;
using Downhill.Rules.Mountain;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Floaty arcade car on raycast suspension. Damage in <see cref="damage"/> is read every
    /// physics tick, so it changes how the car drives rather than draining a health bar.
    /// Wheel order is FL, FR, RL, RR, matching <see cref="CarDamageState"/>.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        [Serializable]
        public class Wheel
        {
            public string name = "Wheel";
            [Tooltip("Suspension mount point, in the car's local space.")]
            public Vector3 localPosition;
            public bool steers;
            public bool driven;
            [Tooltip("Pivot that gets moved and rotated to show the wheel. Its child holds the mesh.")]
            public Transform visual;

            [NonSerialized] public bool grounded;
            [NonSerialized] public float compression;
            [NonSerialized] public float lastCompression;
            [NonSerialized] public float spin;
            [NonSerialized] public RaycastHit hit;
        }

        [Header("Wheels (FL, FR, RL, RR)")]
        public Wheel[] wheels = new Wheel[4];
        public float wheelRadius = 0.35f;

        [Header("Suspension")]
        public float restLength = 0.45f;
        public float springStiffness = 15000f;
        public float springDamping = 2200f;

        [Header("Engine and brakes")]
        public float motorForce = 9000f;
        public float maxSpeed = 30f;
        public float maxReverseSpeed = 8f;
        public float brakeForce = 14000f;
        [Tooltip("Speed drag along the wheel's rolling direction, per second.")]
        public float rollingResistance = 0.05f;
        [Tooltip("More of the same from the engine, while the driver is off the gas.")]
        public float engineBraking = 0.08f;

        [Header("Grip")]
        [Tooltip("How fast sideways sliding is cancelled, per second. Lower is floatier.")]
        public float lateralGrip = 9f;
        [Tooltip("Caps grip at load times this, so the car slides instead of sticking.")]
        public float frictionCoefficient = 1.1f;
        [Range(0f, 1f)] public float handbrakeRearGrip = 0.3f;
        [Tooltip("Multiplies grip on loose ground. Big tires raise it.")]
        public float looseSurfaceGrip = 1f;

        [Header("Steering")]
        public float maxSteerAngle = 32f;
        public float highSpeedSteerAngle = 10f;
        public float steerSpeed = 5f;

        [Header("Feel")]
        public Vector3 centerOfMass = new Vector3(0f, 0.15f, 0f);
        [Tooltip("Mass in kg with nothing added. CarLoad puts mods and cargo on top.")]
        public float emptyMass = 1200f;
        [Tooltip("Rotation from input while airborne, rad/s^2.")]
        public float airControl = 2.5f;
        [Tooltip("Extra push into the ground per m/s of speed, m/s^2.")]
        public float downforce = 0.1f;
        [Tooltip("1 leans as physics says. Lower leans and tips over sooner in a slide.")]
        public float rolloverResistance = 1f;

        [Header("Damage effects")]
        public float maxAxleToe = 6f;
        public float maxWheelWobble = 9f;

        [Header("Tow points")]
        public Transform frontHitch;
        public Transform rearHitch;

        [Header("State")]
        public CarDamageState damage = new CarDamageState();
        [Tooltip("Wheels resist rolling, so an abandoned car stays put on a slope. Cleared when it gets towed.")]
        public bool parked;

        readonly StopHold stop = new StopHold();

        /// <summary>
        /// Held where it is with someone at the wheel, as if on the handbrake, until they press the gas or reverse, or
        /// something tows it. So it is after stopping (<see cref="StopHold"/>), and when it was just put down.
        /// </summary>
        public bool Held { get => stop.On; set => stop.On = value; }

        /// <summary>The brake pedal is down and brakes, even once the car has stopped.</summary>
        public bool Braking => stop.Braking;

        bool HandbrakeOn => !parked && (input.handbrake || Held);

        public Rigidbody Body { get; private set; }

        /// <summary>
        /// False on network clients: the host simulates every car, and here the car only shows
        /// what the host sends (wheels, spin) without applying forces or reading input.
        /// </summary>
        public bool Simulate { get; set; } = true;

        /// <summary>
        /// Says what ground a wheel is standing on. Whatever builds the terrain sets this, and clears it when
        /// the terrain goes. Null means it isn't theirs, and with nothing set nothing is: that grips like a dry trail.
        /// </summary>
        public static Func<RaycastHit, Surface?> SurfaceUnder;

        /// <summary>The whole mountain is iced over. Set and cleared along with SurfaceUnder.</summary>
        public static bool Icy;

        /// <summary>Share of motorForce the engine gives, 0..1. A misfiring rocket turns it down.</summary>
        public float EnginePower { get; set; } = 1f;

        /// <summary>Added to the driver's steering, or to none, while a passenger pulls at the wheel. Set by CarSeat.</summary>
        public float SteerNudge { get; set; }

        /// <summary>The driver has got out, so the controls do nothing. Set by CarBoarding.</summary>
        public bool Driverless
        {
            get => driverless;
            set { driverless = value; if (value) input = default; }
        }

        /// <summary>Whether the driver may flip the car. The machine simulating it decides, and a client works out the same from what it sees.</summary>
        public FlipRules Flipping { get; } = new FlipRules();
        public FlipAnswer CanFlip => Flipping.Ask(transform.up.y, Velocity.magnitude);

        /// <summary>World velocity. On clients it's estimated from movement, since the body is kinematic there.</summary>
        public Vector3 Velocity => Simulate ? Body.linearVelocity : remoteVelocity;
        public CarInputState Input => input;
        public float ForwardSpeed { get; private set; }

        /// <summary>-1..1, after smoothing and jammed steering. Network clients set it to show the host's steering.</summary>
        public float CurrentSteer { get => currentSteer; set => currentSteer = value; }
        public int GroundedWheelCount { get; private set; }

        /// <summary>People are pushing it by hand while it is parked: 1 forwards, -1 backwards, 0 for no. Set by CarPush every tick.</summary>
        public int PushedAlong { get; set; }

        /// <summary>Raised on the physics tick after the driver presses the tow button.</summary>
        public event Action TowToggleRequested;
        /// <summary>The same, for the lights button.</summary>
        public event Action LightsToggleRequested;
        /// <summary>The same, for getting out.</summary>
        public event Action ExitRequested;
        public event Action<int> WheelDetached;

        static readonly List<CarController> all = new List<CarController>();

        /// <summary>Every enabled car in the scene.</summary>
        public static IReadOnlyList<CarController> All => all;

        CarInputState input;
        bool driverless;
        float currentSteer;
        Vector3 remoteVelocity;
        Vector3 lastRemotePosition;
        int rearGrounded;
        bool towed;
        bool holding; // on the handbrake, and as good as stopped
        Vector2 crept; // how far since then: to the right and forwards

        const float KeyReturn = 1.6f; // times steerSpeed, on the way back to the middle
        const float MostSpringLean = 30f; // degrees from the car's own up, for the push of the springs

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            Body.centerOfMass = centerOfMass;
            damage.EnsureArrays();
        }

        void Start()
        {
            lastRemotePosition = transform.position;
        }

        /// <summary>Mark a wheel as already gone, with no flying-off effect.</summary>
        public void HideWheel(int i)
        {
            damage.EnsureArrays();
            damage.wheelDetached[i] = true;
            wheels[i].grounded = false;
        }

        /// <summary>Set the driver's input. One-shot buttons are kept until the next physics tick reads them.</summary>
        public void SetInput(CarInputState state)
        {
            if (driverless) return;
            state.towPressed |= input.towPressed;
            state.resetPressed |= input.resetPressed;
            state.lightsPressed |= input.lightsPressed;
            state.usePressed |= input.usePressed;
            input = state;
        }

        void FixedUpdate()
        {
            if (!Simulate) return;
            float dt = Time.fixedDeltaTime;
            ForwardSpeed = Vector3.Dot(Body.linearVelocity, transform.forward);

            if (input.resetPressed)
            {
                input.resetPressed = false;
                if (CanFlip == FlipAnswer.Ok)
                {
                    ResetUpright(FlipRules.Config.lift);
                    Flipping.Flipped();
                }
            }
            if (input.towPressed)
            {
                input.towPressed = false;
                TowToggleRequested?.Invoke();
            }
            if (input.lightsPressed)
            {
                input.lightsPressed = false;
                LightsToggleRequested?.Invoke();
            }
            if (input.usePressed)
            {
                input.usePressed = false;
                ExitRequested?.Invoke();
            }

            UpdateSteering(dt);

            int drivenGrounded = 0;
            GroundedWheelCount = rearGrounded = 0;
            for (int i = 0; i < wheels.Length; i++)
            {
                if (!IsDetached(i) && CastWheel(wheels[i]))
                {
                    GroundedWheelCount++;
                    if (wheels[i].driven) drivenGrounded++;
                    if (i >= 2) rearGrounded++;
                }
            }
            Flipping.Tick(GroundedWheelCount, dt);
            towed = Towing.TowRope.IsTowed(this);
            stop.Tick(input.throttle, input.handbrake, ForwardSpeed, Body.linearVelocity.magnitude, GroundedWheelCount == 0 || towed);
            Hold(dt);

            for (int i = 0; i < wheels.Length; i++)
            {
                if (!IsDetached(i) && wheels[i].grounded) ApplyWheelForces(i, drivenGrounded, dt);
            }

            if (GroundedWheelCount == 0) ApplyAirControl();
            else Body.AddForce(-transform.up * downforce * Body.linearVelocity.magnitude, ForceMode.Acceleration);
        }

        void LateUpdate()
        {
            if (!Simulate) UpdateRemote(Time.deltaTime);
            for (int i = 0; i < wheels.Length; i++) UpdateWheelVisual(i);
        }

        /// <summary>Client side: estimate speed from the synced movement and find the ground for the wheels.</summary>
        void UpdateRemote(float dt)
        {
            if (dt <= 0f) return;
            Vector3 v = (transform.position - lastRemotePosition) / dt;
            lastRemotePosition = transform.position;
            remoteVelocity = Vector3.Lerp(remoteVelocity, v, 1f - Mathf.Exp(-15f * dt));
            ForwardSpeed = Vector3.Dot(remoteVelocity, transform.forward);

            GroundedWheelCount = 0;
            for (int i = 0; i < wheels.Length; i++)
            {
                if (IsDetached(i) || !CastWheel(wheels[i])) continue;
                GroundedWheelCount++;
                wheels[i].spin += ForwardSpeed / wheelRadius * Mathf.Rad2Deg * dt;
            }
            Flipping.Tick(GroundedWheelCount, dt);
        }

        void Hold(float dt)
        {
            holding = HandbrakeOn && Body.linearVelocity.sqrMagnitude < HandbrakeMath.HoldsBelow * HandbrakeMath.HoldsBelow;
            bool left = parked && PushedAlong == 0 && Body.linearVelocity.sqrMagnitude < HandbrakeMath.HoldsBelow * HandbrakeMath.HoldsBelow;
            if (!holding && !left || GroundedWheelCount == 0) { crept = Vector2.zero; return; }
            crept.x = HandbrakeMath.Creep(crept.x, Vector3.Dot(Body.linearVelocity, transform.right), Body.mass * 9.81f * frictionCoefficient, dt);
            // A parked car holds with every wheel, the handbrake with the rear ones.
            crept.y = HandbrakeMath.Creep(crept.y, ForwardSpeed, left ? Body.mass * 9.81f * frictionCoefficient : brakeForce * HandbrakeMath.RearShare * rearGrounded, dt);
        }

        void UpdateSteering(float dt)
        {
            float target = Mathf.Clamp(input.steer + SteerNudge, -1f, 1f);

            // Jammed steering: turning toward the jammed side barely works.
            float jam = damage.steeringJam;
            if (jam != 0f && Mathf.Sign(target) == Mathf.Sign(jam))
                target *= 1f - Mathf.Abs(jam) * 0.85f;

            bool back = Mathf.Abs(target) < Mathf.Abs(currentSteer);
            currentSteer = Mathf.MoveTowards(currentSteer, target, steerSpeed * (input.keySteering && back ? KeyReturn : 1f) * dt);
        }

        float SteerAngleNow()
        {
            float speed01 = Mathf.Clamp01(Mathf.Abs(ForwardSpeed) / maxSpeed);
            return currentSteer * Mathf.Lerp(maxSteerAngle, highSpeedSteerAngle, speed01);
        }

        bool CastWheel(Wheel w)
        {
            Vector3 origin = transform.TransformPoint(w.localPosition);
            float length = restLength + wheelRadius;
            w.lastCompression = w.compression;
            w.grounded = Physics.Raycast(origin, -transform.up, out w.hit, length, ~0, QueryTriggerInteraction.Ignore)
                         && !w.hit.collider.transform.IsChildOf(transform);
            w.compression = w.grounded ? Mathf.Clamp(restLength - (w.hit.distance - wheelRadius), 0f, restLength) : 0f;
            return w.grounded;
        }

        /// <summary>The direction the wheel rolls, in world space, including steering and damage.</summary>
        public Vector3 WheelForward(int i)
        {
            Wheel w = wheels[i];
            float angle = 0f;
            if (w.steers) angle += SteerAngleNow();

            // Bent axle: front toe pulls the car, rear toe makes it crab.
            angle += damage.axleBend * maxAxleToe * (w.steers ? 1f : 0.5f);

            // Loose wheel: wobbles faster and harder with speed.
            float loose = damage.wheelLoose[i];
            if (loose > 0f)
            {
                float speed = Mathf.Abs(ForwardSpeed);
                angle += loose * maxWheelWobble * Mathf.Min(1f, speed / 10f) * Mathf.Sin(Time.time * (6f + speed * 0.8f) + i);
            }

            return Quaternion.AngleAxis(angle, transform.up) * transform.forward;
        }

        void ApplyWheelForces(int i, int drivenGrounded, float dt)
        {
            Wheel w = wheels[i];
            Vector3 point = transform.TransformPoint(w.localPosition);
            Vector3 normal = w.hit.normal;

            // Suspension.
            float springVel = (w.compression - w.lastCompression) / dt;
            float load = Mathf.Max(0f, w.compression * springStiffness + springVel * springDamping);
            // Straight out of the ground, not along the car: one that sits nose or tail heavy leans, and its springs
            // would push it along level ground. Up to a limit, so a wheel meeting a rock face isn't thrown back by it.
            Vector3 springWay = Vector3.Angle(transform.up, normal) <= MostSpringLean ? normal : Vector3.RotateTowards(transform.up, normal, MostSpringLean * Mathf.Deg2Rad, 0f);
            Body.AddForceAtPosition(springWay * load, point);

            // Which way the wheels point makes no difference to a car that is held.
            Vector3 fwd = Vector3.ProjectOnPlane(holding ? transform.forward : WheelForward(i), normal).normalized;
            Vector3 right = Vector3.Cross(normal, fwd);
            Vector3 vel = Body.GetPointVelocity(point);
            float fwdSpeed = Vector3.Dot(vel, fwd);
            float sideSpeed = Vector3.Dot(vel, right);
            float massPerWheel = Body.mass / wheels.Length;
            bool rear = i >= 2;

            // Sideways grip, capped by load so the car can slide.
            float grip = lateralGrip * (1f - damage.wheelLoose[i] * 0.3f);
            float surface = SurfaceUnder?.Invoke(w.hit) is Surface ground ? SurfaceGrip.On(ground, looseSurfaceGrip, Icy) : 1f;
            grip *= surface;
            if (rear && HandbrakeOn) grip *= handbrakeRearGrip;
            float lateral = -sideSpeed * massPerWheel * grip;
            float maxGrip = load * frictionCoefficient * surface * (rear && HandbrakeOn ? handbrakeRearGrip : 1f);
            lateral = Mathf.Clamp(lateral, -maxGrip, maxGrip);

            // Drive, brakes and rolling resistance.
            float longitudinal = -fwdSpeed * massPerWheel * rollingResistance;
            float throttle = Mathf.Clamp(input.throttle, -1f, 1f);
            bool braking = stop.Braking || LampRules.Braking(throttle, ForwardSpeed);

            if (braking)
            {
                longitudinal -= Mathf.Clamp(fwdSpeed, -1f, 1f) * brakeForce / wheels.Length * Mathf.Abs(throttle) * BrakeEfficiency();
            }
            else if (w.driven && drivenGrounded > 0 && throttle != 0f)
            {
                float limit = throttle > 0f ? maxSpeed : maxReverseSpeed;
                float headroom = 1f - Mathf.Clamp01(Mathf.Abs(ForwardSpeed) / limit);
                longitudinal += throttle * motorForce * EnginePower / drivenGrounded * headroom;
            }

            // Not on a rope, where it would be left in neutral, and not with nobody at the wheel.
            if (w.driven && drivenGrounded > 0 && !braking && !driverless && !towed)
                longitudinal -= fwdSpeed * Body.mass / drivenGrounded * engineBraking * (1f - Mathf.Abs(throttle));

            if (HandbrakeOn && rear)
            {
                float most = brakeForce * HandbrakeMath.RearShare;
                float push = holding ? (Vector3.Dot(Physics.gravity, fwd) * Body.mass + HandbrakeMath.PullBack * crept.y) / rearGrounded : 0f;
                longitudinal += HandbrakeMath.Hold(fwdSpeed, most, push, most);
            }
            if (holding)
            {
                float push = (Vector3.Dot(Physics.gravity, right) * Body.mass + HandbrakeMath.PullBack * crept.x) / GroundedWheelCount;
                lateral = HandbrakeMath.Hold(sideSpeed, massPerWheel * lateralGrip, push, load * frictionCoefficient * surface);
            }

            if (parked)
            {
                // Hold against gravity as well as slowing down, and pull back to where it was left, or a parked car creeps down the hill.
                float hold = Body.mass / Mathf.Max(1, GroundedWheelCount), most = load * frictionCoefficient;
                Vector2 back = crept * HandbrakeMath.PullBack / Mathf.Max(1, GroundedWheelCount);
                // It still holds against gravity while someone pushes it, and only rolls the way they push, at their pace.
                bool rolls = PushedAlong != 0 && ForwardSpeed * PushedAlong > -0.05f && Mathf.Abs(ForwardSpeed) < OnFoot.PushMath.NoneFrom;
                longitudinal = Mathf.Clamp(-fwdSpeed * massPerWheel * (rolls ? OnFoot.PushMath.Rolls : lateralGrip) - Vector3.Dot(Physics.gravity, fwd) * hold - back.y, -most, most);
                lateral = Mathf.Clamp(-sideSpeed * massPerWheel * lateralGrip - Vector3.Dot(Physics.gravity, right) * hold - back.x, -most, most);
            }

            Body.AddForceAtPosition(fwd * longitudinal, w.hit.point);
            // Sideways grip rolls the car over because it pulls well below the balance point. Pushing nearer to
            // that point or further from it changes how hard it tips and nothing else.
            float below = Vector3.Dot(Body.worldCenterOfMass - w.hit.point, transform.up);
            Vector3 sidePoint = w.hit.point + transform.up * below * (1f - 1f / Mathf.Max(0.1f, rolloverResistance));
            Body.AddForceAtPosition(right * lateral, sidePoint);
            w.spin += fwdSpeed / wheelRadius * Mathf.Rad2Deg * dt;
        }

        /// <summary>1 is full brakes. Faded brakes are worst nose-down on steep sections.</summary>
        public float BrakeEfficiency()
        {
            float steepness = Mathf.Clamp01(-transform.forward.y / 0.4f);
            return 1f - damage.brakeFade * Mathf.Lerp(0.3f, 0.9f, steepness);
        }

        void ApplyAirControl()
        {
            Vector3 torque = transform.right * input.throttle + transform.up * input.steer * 0.6f - transform.forward * input.steer * 0.4f;
            Body.AddTorque(torque * airControl, ForceMode.Acceleration);
        }

        void UpdateWheelVisual(int i)
        {
            Wheel w = wheels[i];
            if (w.visual == null) return;
            // Follows the damage every frame, so a repair brings the wheel back however the damage was cleared.
            bool attached = !IsDetached(i);
            if (w.visual.gameObject.activeSelf != attached) w.visual.gameObject.SetActive(attached);
            if (!attached) return;

            float drop = w.grounded ? w.hit.distance - wheelRadius : restLength;
            w.visual.position = transform.TransformPoint(w.localPosition) - transform.up * drop;

            float yaw = Vector3.SignedAngle(transform.forward, WheelForward(i), transform.up);
            float wobbleCamber = damage.wheelLoose[i] * 12f * Mathf.Sin(Time.time * 9f + i);
            w.visual.rotation = transform.rotation * Quaternion.Euler(0f, yaw, wobbleCamber) * Quaternion.Euler(w.spin, 0f, 0f);
        }

        public bool IsDetached(int i) => damage.wheelDetached != null && i < damage.wheelDetached.Length && damage.wheelDetached[i];

        /// <summary>Knock a wheel off. A copy of it becomes a loose physics object left on the mountain.</summary>
        public void DetachWheel(int i)
        {
            if (IsDetached(i)) return;
            damage.wheelDetached[i] = true;
            damage.wheelLoose[i] = 1f;
            wheels[i].grounded = false;

            Transform attached = wheels[i].visual;
            if (attached != null)
            {
                // The car keeps its own wheel, hidden, for when it is repaired.
                Debris.Throw(this, PartKind.Wheel, i, 20f, Velocity + transform.right * Mathf.Sign(wheels[i].localPosition.x) * 3f,
                    Simulate ? Body.angularVelocity : Vector3.zero);
                attached.gameObject.SetActive(false);
            }

            WheelDetached?.Invoke(i);
        }

        /// <summary>
        /// Puts the car upright where it is, keeping its heading and its damage, whatever state it is in. For the host's own
        /// use: a driver's button goes through <see cref="FlipRules"/> first.
        /// </summary>
        public void ResetUpright(float lift = 1.5f)
        {
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (heading.sqrMagnitude < 0.01f) heading = Vector3.ProjectOnPlane(transform.up, Vector3.up);
            if (heading.sqrMagnitude < 0.01f) heading = Vector3.forward;

            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            Body.position = transform.position + Vector3.up * lift;
            Body.rotation = Quaternion.LookRotation(heading.normalized, Vector3.up);
            transform.SetPositionAndRotation(Body.position, Body.rotation);
        }

        void OnDrawGizmosSelected()
        {
            if (wheels == null) return;
            Gizmos.color = Color.yellow;
            foreach (var w in wheels)
            {
                if (w == null) continue;
                Vector3 p = transform.TransformPoint(w.localPosition);
                Gizmos.DrawLine(p, p - transform.up * (restLength + wheelRadius));
                Gizmos.DrawWireSphere(p - transform.up * restLength, wheelRadius);
            }
        }
    }
}
