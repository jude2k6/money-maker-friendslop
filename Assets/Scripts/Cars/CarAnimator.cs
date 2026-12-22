using System.Collections.Generic;
using Downhill.Animation;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Moves the parts of the car model: the steering wheel, the whip aerial, and doors, lids and bumpers that a
    /// crash has knocked loose. Only for looks. Each machine works it out from how the car moves, and only which
    /// panels are loose is synced, so a door may swing a little differently on another player's screen.
    /// Parts a model doesn't have are skipped.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CarAnimator : MonoBehaviour
    {
        [Tooltip("How far the aerial bends per m/s^2 the car is thrown about.")]
        public float aerialWhip = 0.05f;
        [Tooltip("How far the aerial leans back per m/s of speed.")]
        public float aerialDrag = 0.012f;
        [Tooltip("How fast a panel flies open when a hit springs it, radians per second.")]
        public float burstSpeed = 7f;

        /// <summary>Panels that a fitted mod keeps shut, however loose they are.</summary>
        public CarPanels HeldShut { get; set; }

        class Panel
        {
            public ModelJoint joint;
            public CarPanels flag;
            public Vector3 outward, along;
            public float open, wind; // open is the joint's far limit in degrees, with its sign
            public bool loose;
            public Flap flap;
        }

        static readonly string[] AerialParts = { "Antenna", "Antenna2", "Antenna3" };
        static readonly float[] AerialRates = { 3.2f, 2.6f, 2.1f }; // swings a second, slower towards the tip

        CarController car;
        ModelJoint steeringWheel;
        readonly List<Panel> panels = new List<Panel>();
        readonly ModelJoint[] aerial = new ModelJoint[3];
        readonly Wobble[] lean = new Wobble[3], tilt = new Wobble[3];
        Vector3 lastVelocity, acceleration, turning;
        Quaternion lastRotation;

        void Awake()
        {
            car = GetComponent<CarController>();
            foreach (var joint in GetComponentsInChildren<ModelJoint>(true))
            {
                switch (joint.name)
                {
                    case "SteeringWheel": steeringWheel = joint; break;
                    case "Door_L": AddPanel(joint, CarPanels.LeftDoor, Vector3.left, Vector3.back, 0.04f); break;
                    case "Door_R": AddPanel(joint, CarPanels.RightDoor, Vector3.right, Vector3.back, 0.04f); break;
                    case "Bonnet": AddPanel(joint, CarPanels.Bonnet, Vector3.up, Vector3.forward, 0.3f); break;
                    case "Boot": AddPanel(joint, CarPanels.Boot, Vector3.up, Vector3.back, 0.03f); break;
                    case "Bumper_F": AddPanel(joint, CarPanels.FrontBumper, Vector3.down, Vector3.right, 0f); break;
                    case "Bumper_R": AddPanel(joint, CarPanels.RearBumper, Vector3.down, Vector3.right, 0f); break;
                    default:
                        int i = System.Array.IndexOf(AerialParts, joint.name);
                        if (i >= 0 && joint.axes.Length == 2) aerial[i] = joint;
                        break;
                }
            }
        }

        void AddPanel(ModelJoint joint, CarPanels flag, Vector3 outward, Vector3 along, float wind)
        {
            if (joint.axes.Length == 0) return;
            var axis = joint.axes[0];
            panels.Add(new Panel
            {
                joint = joint, flag = flag, outward = outward, along = along, wind = wind,
                open = Mathf.Abs(axis.low) > Mathf.Abs(axis.high) ? axis.low : axis.high,
            });
        }

        void Start()
        {
            lastVelocity = car.Velocity;
            lastRotation = transform.rotation;
            // Already loose when we first see it (the wreck, or a car that crashed before we joined): no bang.
            foreach (var p in panels) p.loose = IsLoose(p);
        }

        bool IsLoose(Panel p) => (car.damage.loosePanels & ~HeldShut & p.flag) != 0;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Measure(dt);
            if (steeringWheel != null) steeringWheel.SetAmount(car.CurrentSteer);
            MovePanels(dt);
            MoveAerial(dt);
        }

        /// <summary>How the car is being thrown about, in its own directions.</summary>
        void Measure(float dt)
        {
            float blend = 1f - Mathf.Exp(-20f * dt);
            Vector3 velocity = car.Velocity;
            Vector3 raw = transform.InverseTransformDirection((velocity - lastVelocity) / dt);
            acceleration = Vector3.Lerp(acceleration, Vector3.ClampMagnitude(raw, 150f), blend);
            lastVelocity = velocity;

            (Quaternion.Inverse(lastRotation) * transform.rotation).ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            Vector3 rate = Mathf.Abs(angle) < 0.001f ? Vector3.zero : axis * (angle * Mathf.Deg2Rad / dt);
            turning = Vector3.Lerp(turning, Vector3.ClampMagnitude(rate, 15f), blend);
            lastRotation = transform.rotation;
        }

        void MovePanels(float dt)
        {
            Vector3 felt = transform.InverseTransformDirection(Physics.gravity) - acceleration;
            Vector3 air = -transform.InverseTransformDirection(car.Velocity);
            foreach (var p in panels)
            {
                bool loose = IsLoose(p);
                if (loose && !p.loose) p.flap.speed = burstSpeed;
                p.loose = loose;
                if (loose)
                    p.flap.Step(dt, Mathf.Abs(p.open) * Mathf.Deg2Rad, Vector3.Dot(felt, p.outward), Vector3.Dot(felt, p.along),
                        Vector3.Dot(air, p.outward), Vector3.Dot(air, p.along), p.wind);
                else if (p.flap.angle > 0f) p.flap.Shut(dt);
                else continue;
                p.joint.Set(p.flap.angle * Mathf.Rad2Deg * Mathf.Sign(p.open));
            }
        }

        void MoveAerial(float dt)
        {
            // The tip lags behind whatever the car does. Turning about x tips it forward, and about z to the left.
            float forward = -acceleration.z * aerialWhip - car.ForwardSpeed * aerialDrag - turning.x * 0.15f;
            float left = acceleration.x * aerialWhip - turning.z * 0.15f;
            for (int i = 0; i < aerial.Length; i++)
            {
                if (aerial[i] == null) continue;
                lean[i].Step(dt, Mathf.Clamp(forward, -1f, 1f), AerialRates[i], 0.12f);
                tilt[i].Step(dt, Mathf.Clamp(left, -1f, 1f), AerialRates[i], 0.12f);
                aerial[i].SetAmount(Mathf.Clamp(lean[i].value, -1f, 1f), 0);
                aerial[i].SetAmount(Mathf.Clamp(tilt[i].value, -1f, 1f), 1);
            }
        }
    }
}
