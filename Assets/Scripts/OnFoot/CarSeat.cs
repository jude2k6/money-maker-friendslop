using Downhill.Animation;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.Radio;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// A place on a car for someone who isn't driving: the passenger's seat, or the roof. CarBoarding adds both to
    /// every car. A passenger is still a player on foot who is riding something, so walking, looking round, voice and
    /// arriving at a camp all work as they do on an animal. They can lean, which shifts their weight. In the seat
    /// they can also grab the wheel for a moment, or slide over to it when nobody is driving.
    /// </summary>
    [DefaultExecutionOrder(-20)] // in place before its rider, and steering before the car reads it
    public class CarSeat : Ridable
    {
        const float RiderKg = 75f, LeanSpeed = 3f;
        const float SeatLean = 0.12f, RoofLean = 0.35f; // how far leaning moves their weight, metres
        const float HipsAboveRoof = 0.1f;

        public bool OnRoof { get; private set; }
        public CarBoarding Boarding { get; private set; }
        /// <summary>-1 is all the way left. On clients it is what the host says.</summary>
        public float Lean { get; private set; }
        /// <summary>They have a hand on the wheel.</summary>
        public bool Grabbing { get; private set; }

        public override float HalfWidth => 0.9f;
        public override float Reach => CarBody.ShapeOf(this).boxes[0].length * 0.5f;
        public override float Height => 2.1f;
        public override Vector3 FootPoint => foot;
        public override Vector3 HoldPoint => OnRoof ? new Vector3(0f, -0.04f, 0.38f) : new Vector3(0f, 0.12f, 0.34f); // the roof, or their knees
        public override float TumbleSpeed => Boarding.tumbleSpeed;

        readonly WheelGrab grab = new WheelGrab();
        readonly RoofGrip grip = new RoofGrip();
        CarController car;
        CarDamage damage;
        CarLoad load;
        CarCargo cargo;
        Transform driverSeat, pedals, wheel, mic;
        PlayerWalker sitting; // who was in it at the last tick
        Vector3 foot, velocityBefore, weighedAt, thrownAt;
        float wanted, airTime;
        bool weighed, thrown, takeWheel;

        /// <summary>Called by CarBoarding, once.</summary>
        internal void SetUp(CarBoarding boarding, bool onRoof)
        {
            Boarding = boarding;
            OnRoof = onRoof;
            car = GetComponent<CarController>();
            Body = GetComponent<Rigidbody>();
            damage = GetComponent<CarDamage>();
            load = GetComponent<CarLoad>();
            cargo = GetComponent<CarCargo>();
            Saddle = new GameObject(onRoof ? "RoofSaddle" : "PassengerSaddle").transform;
            Saddle.SetParent(transform, false);
            if (TryGetComponent(out CarBody body)) body.Changed += FindParts;
            FindParts();
            if (onRoof && damage != null) damage.Impact += OnImpact;
        }

        void OnDestroy()
        {
            if (damage != null) damage.Impact -= OnImpact;
            if (TryGetComponent(out CarBody body)) body.Changed -= FindParts;
        }

        void FindParts()
        {
            driverSeat = pedals = wheel = mic = null;
            foreach (var t in CarBody.Parts<Transform>(this))
            {
                switch (t.name)
                {
                    case "DriverSeat": driverSeat = t; break;
                    case "Pedals": pedals = t; break;
                    case "SteeringWheel": wheel = t; break;
                    case "CBMic": mic = t; break;
                }
            }
            Place();
        }

        /// <summary>This car, as it is now, has such a place, with nothing in the way.</summary>
        public bool Exists => OnRoof ? cargo != null && cargo.RoofIsClear : CarBody.ShapeOf(this).passengerSeat && driverSeat != null && pedals != null;
        public bool IsFree => Exists && Rider == null && !Boarding.Wrecked;

        /// <summary>Puts someone here, if there is room. Only on the machine simulating the cars, which asks one walker at a time.</summary>
        public bool TryTake(PlayerWalker walker)
        {
            if (!car.Simulate || !IsFree || walker.Limp || walker.Hands.Held != null) return false;
            Place();
            walker.Ride(this);
            if (Rider != walker) return false;
            Begin();
            if (walker.Car != null) walker.Car.LastCar = Boarding;
            return true;
        }

        void Begin()
        {
            sitting = Rider;
            grip.Reset();
            Lean = wanted = 0f;
            thrown = takeWheel = false;
        }

        // The seat is the driver's in the mirror. Worked out each time, as another build or body moves it.
        void Place()
        {
            if (OnRoof)
            {
                if (cargo != null) Saddle.localPosition = cargo.RoofPoint + Vector3.up * HipsAboveRoof;
                foot = new Vector3(0.14f, 0.02f, 0.6f); // legs out in front
                return;
            }
            if (driverSeat == null || pedals == null) return;
            Vector3 seat = transform.InverseTransformPoint(driverSeat.position), floor = transform.InverseTransformPoint(pedals.position);
            Saddle.localPosition = new Vector3(-seat.x, seat.y, seat.z);
            foot = new Vector3(0.11f, floor.y - seat.y + 0.11f, floor.z - seat.z); // 0.11 is the ankle
        }

        public override void Steer(float x, float z, bool jumpNow, float loadKg)
        {
            Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up);
            wanted = right.sqrMagnitude > 0.01f ? Mathf.Clamp(Vector3.Dot(new Vector3(x, 0f, z), right.normalized), -1f, 1f) : 0f;
            if (!jumpNow || OnRoof) return;
            if (car.Driverless) takeWheel = true;
            else grab.TryGrab(wanted);
        }

        // Before the physics, so after a crash this is still how fast the car was going.
        void FixedUpdate()
        {
            if (!car.Simulate) return;
            if (Rider == null) Leave();
            else if (sitting != Rider) Begin();
            float dt = Time.fixedDeltaTime;
            grab.Tick(dt);
            if (!OnRoof) car.SteerNudge = grab.Steer;
            Grabbing = grab.Active;
            if (Rider == null) { velocityBefore = car.Velocity; return; }

            if (Boarding.Wrecked || !Exists) { Rider.GetOff(); Leave(); return; }
            if (takeWheel)
            {
                takeWheel = false;
                if (Boarding.GetIn(Rider)) { Leave(); return; }
            }
            if (OnRoof && !thrown && transform.up.y < RoofGrip.MostLean) (thrown, thrownAt) = (true, car.Velocity);
            velocityBefore = car.Velocity;
            if (thrown) { ThrowOff(); return; }

            grip.Tick(dt);
            Lean = Mathf.MoveTowards(Lean, wanted, LeanSpeed * dt);
            Place();
            Weigh();
        }

        void Leave()
        {
            sitting = null;
            thrown = takeWheel = false;
            Lean = wanted = 0f;
            grab.LetGo();
            if (!OnRoof) car.SteerNudge = 0f;
            if (weighed && load != null) load.Remove(LoadKey);
            weighed = false;
        }

        string LoadKey => OnRoof ? "rider/roof" : "rider/seat";

        Vector3 WeightPoint => Saddle.localPosition + new Vector3(Lean * (OnRoof ? RoofLean : SeatLean), 0.2f, 0f);

        /// <summary>What the rider weighs and where. Only the host puts it on the car, but every machine can ask.</summary>
        public Rules.Weight RiderWeight
        {
            get
            {
                Vector3 at = WeightPoint;
                return new Rules.Weight(RiderKg, at.x, at.y, at.z);
            }
        }

        void Weigh()
        {
            Vector3 at = WeightPoint;
            if (load == null || weighed && (at - weighedAt).sqrMagnitude < 0.02f * 0.02f) return;
            load.Set(LoadKey, RiderKg, at);
            weighedAt = at;
            weighed = true;
        }

        // Acted on in the next physics tick, because a collision is no time to throw anyone about.
        void OnImpact(float changeInSpeed)
        {
            if (Rider == null || thrown || !grip.Hit(changeInSpeed)) return;
            thrown = true;
            thrownAt = velocityBefore; // the car stops and they don't
        }

        void ThrowOff()
        {
            var rider = Rider;
            rider.KnockDown(thrownAt + Vector3.up * 2.5f);
            if (Rider != null) rider.GetOff(); // a model that can't go limp
            Leave();
        }

        /// <summary>Beside the car, on the passenger's side if there is room.</summary>
        public override bool FindExit(out Vector3 feet)
        {
            feet = Boarding.FreeSpot(passengerSide: !OnRoof);
            return true;
        }

        /// <summary>Network clients: what the host says the rider is doing.</summary>
        public void ShowRemote(float lean, bool grabbing)
        {
            Lean = lean;
            Grabbing = grabbing;
        }

        void LateUpdate()
        {
            if (Rider == null) return;
            airTime = car.GroundedWheelCount == 0 ? airTime + Time.deltaTime : 0f;
            Place();
        }

        public override void Pose(PlayerAnimator model)
        {
            model.leanRight = Lean * 18f;
            model.leanForward = OnRoof ? 24f : 4f;
            model.Falling = airTime > 0.7f;
            if (OnRoof) return;
            if (Grabbing && wheel != null) model.leftHand = wheel.position + transform.right * CarBody.ShapeOf(this).grip;
            else if (mic != null && Rider.Car != null && Rider.Car.TryGetComponent(out CarRadio radio) && radio.IsTalking) model.leftHand = mic.position;
        }
    }
}
