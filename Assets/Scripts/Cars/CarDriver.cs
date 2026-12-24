using Downhill.Animation;
using Downhill.Radio;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Shows a player in the driver's seat: hands on the wheel, feet on the pedals, thrown about with the car. They
    /// reach for the hand mic to talk on the CB, and scream when the car has been in the air too long.
    /// </summary>
    [DefaultExecutionOrder(50)] // after CarAnimator turns the wheel, before PlayerAnimator reaches for it
    [RequireComponent(typeof(CarController))]
    public class CarDriver : MonoBehaviour
    {
        [Tooltip("The player model. Its parts are posed by its PlayerAnimator.")]
        public PlayerAnimator driver;
        [Tooltip("Off for a car nobody is driving, such as the wreck.")]
        [SerializeField] bool occupied = true;

        CarController car;
        CarRadio radio;
        CarLights lamps;
        Transform wheel, mic, pedals;
        Vector3 lastVelocity, thrown;
        float airTime;
        float gripRadius;
        bool canSit;

        public bool Occupied
        {
            get => occupied;
            set { occupied = value; Show(); }
        }

        /// <summary>Where the hips of whoever is driving are, or null if nobody can be seen to.</summary>
        public Transform Hips => occupied && canSit ? driver.Seat : null;

        void Awake()
        {
            car = GetComponent<CarController>();
            radio = GetComponent<CarRadio>();
            lamps = GetComponent<CarLights>();
            if (TryGetComponent(out CarBody body)) body.Changed += FindSeat;
            FindSeat();
        }

        void FindSeat()
        {
            Transform seat = wheel = mic = pedals = null;
            gripRadius = CarBody.ShapeOf(this).grip;
            foreach (var t in CarBody.Parts<Transform>(this))
            {
                switch (t.name)
                {
                    case "DriverSeat": seat = t; break;
                    case "Pedals": pedals = t; break;
                    case "SteeringWheel": wheel = t; break;
                    case "CBMic": mic = t; break;
                }
            }
            canSit = driver != null && seat != null && pedals != null && wheel != null;
            if (canSit) driver.Seat = seat;
            Show();
        }

        void Start() => lastVelocity = car.Velocity;

        void Show()
        {
            if (driver != null) driver.gameObject.SetActive(occupied && canSit);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (!occupied || !canSit || dt <= 0f) return;

            Vector3 acceleration = transform.InverseTransformDirection((car.Velocity - lastVelocity) / dt);
            lastVelocity = car.Velocity;
            thrown = Vector3.Lerp(thrown, Vector3.ClampMagnitude(-acceleration, 40f), 1f - Mathf.Exp(-9f * dt));
            driver.leanRight = Mathf.Clamp(thrown.x * 1.4f, -18f, 18f);
            driver.leanForward = Mathf.Clamp(thrown.z * 1.2f, -8f, 28f);
            driver.lookRight = car.CurrentSteer * 35f;

            airTime = car.GroundedWheelCount == 0 ? airTime + dt : 0f;
            driver.Falling = airTime > 0.7f;
            var voice = radio != null ? radio.AtWheel : null;
            driver.Talking = voice != null && voice.IsSpeaking;

            // Hands follow the wheel only part of the way round, so the arms never tangle.
            Vector3 up = Quaternion.AngleAxis(26.6f, transform.right) * transform.up; // up the face of the wheel
            Vector3 column = Vector3.Cross(transform.right, up);
            Quaternion turned = Quaternion.AngleAxis(-car.CurrentSteer * 55f, column);
            driver.leftHand = wheel.position + turned * (-transform.right * gripRadius);
            driver.rightHand = wheel.position + turned * (transform.right * gripRadius);
            if (voice != null && voice.IsTalking && mic != null) driver.rightHand = mic.position;

            // Right foot to the throttle or the brake, a little apart.
            // A car that is only shown has no pedals here, just the lamps to go by.
            float press = car.Simulate ? car.Input.throttle : lamps != null && (lamps.Braking || lamps.Reversing) ? -1f : 0f;
            Vector3 ankle = pedals.position + transform.up * 0.11f;
            driver.leftFoot = ankle - transform.right * 0.13f;
            driver.rightFoot = ankle + transform.right * (press < 0f ? 0.05f : 0.13f) + transform.forward * (Mathf.Abs(press) * 0.04f);
        }
    }
}
