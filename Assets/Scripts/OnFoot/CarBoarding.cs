using System;
using Downhill.Cars;
using Downhill.Towing;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// Getting out of a car and into one, your own or anyone else's. Only the machine simulating the cars decides;
    /// NetworkCar tells the rest. Leaving a slow car puts the handbrake on. Bailing out of a fast one sends the
    /// driver tumbling, and the car carries on without them until it stops.
    /// <para>
    /// Every player's own car stands for them wherever they are, so this has two halves. <see cref="Walker"/> and
    /// <see cref="Driving"/> are about the player whose car this is. <see cref="Driver"/> is about this car's seat,
    /// and names whoever is in it by their own car. Nothing changes owner when someone borrows a car.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CarBoarding : MonoBehaviour
    {
        [Tooltip("Made when the driver gets out. Without one they have to stay in.")]
        public PlayerWalker walkerPrefab;
        [Tooltip("How close a player must be to the car to get in, metres.")]
        public float reach = 1.5f;
        [Tooltip("Getting out faster than this, m/s, ends in a tumble. Nobody can take their car back while it goes faster either.")]
        public float tumbleSpeed = 5f;
        [Tooltip("Nobody can get in or stow things on it.")]
        [SerializeField] bool wrecked;

        static readonly RaycastHit[] hits = new RaycastHit[16];

        /// <summary>This car's player, while they are on foot. Only known to the machine simulating the cars.</summary>
        public PlayerWalker Walker { get; private set; }
        /// <summary>The car that this car's player is driving, usually this one. Null while they are on foot.</summary>
        public CarBoarding Driving { get; private set; }
        /// <summary>Who is driving this car, given as their own car. Null while it is empty.</summary>
        public CarBoarding Driver { get; private set; }

        /// <summary>This car's player has just got out of a car. NetworkCar spawns them for everyone, and LocalCarInput gives them controls in the solo scenes.</summary>
        public event Action<PlayerWalker> GotOut;
        /// <summary>How to remove a walker, if destroying it isn't enough. Set by NetworkCar.</summary>
        public Action<PlayerWalker> Remove;

        /// <summary>The car is totalled, or never was anyone's. Set on every machine: by NetworkRun for players' cars, and by the scene or NetworkCar for the wreck.</summary>
        public bool Wrecked { get => wrecked; set => wrecked = value; }

        public CarController Car { get; private set; }

        /// <summary>Where this car's player is, in a car or out.</summary>
        public Vector3 PlayerPosition => Walker != null ? Walker.transform.position : Driving != null ? Driving.transform.position : transform.position;

        CarBoarding lastDriven;
        Vector3 lastPlace;

        void Awake()
        {
            Car = GetComponent<CarController>();
            Driving = Driver = lastDriven = this;
            lastPlace = transform.position;
        }

        void OnEnable() => Car.ExitRequested += GetOut;
        void OnDisable() => Car.ExitRequested -= GetOut;

        // The player left the game, or the car went away.
        void OnDestroy()
        {
            if (Walker != null) Destroy(Walker.gameObject);
        }

        /// <summary>Stands whoever is driving this car beside it.</summary>
        public void GetOut()
        {
            var who = Driver;
            if (!Car.Simulate || Car.Driverless || who == null || who.walkerPrefab == null) return;
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up), velocity = Car.Velocity, spot = FreeSpot();
            SetDriver(null);
            if (velocity.magnitude < tumbleSpeed && !BeingTowed()) Car.parked = true;
            who.StandUp(spot, heading.sqrMagnitude > 0.01f ? Quaternion.LookRotation(heading) : Quaternion.identity, velocity);
        }

        /// <summary>Puts this car's player on foot.</summary>
        void StandUp(Vector3 at, Quaternion facing, Vector3 velocity)
        {
            Walker = Instantiate(walkerPrefab, at, facing);
            Walker.name = name + " (on foot)";
            Walker.Car = this;
            if (TryGetComponent(out CarPaint paint)) Walker.SetColor(paint.Color);
            GotOut?.Invoke(Walker);

            // After spawning, which resets the body.
            Walker.Body.linearVelocity = velocity;
            if (velocity.magnitude >= tumbleSpeed) Walker.KnockDown(velocity + Vector3.up * 2f);
        }

        public bool CanReach(PlayerWalker walker)
        {
            if (walker.Limp || Wrecked) return false;
            Vector3 chest = walker.transform.position + Vector3.up;
            return Vector3.Distance(Car.Body.ClosestPointOnBounds(chest), chest) <= reach;
        }

        /// <summary>Whether the seat is free for this player. It is always free for the car's owner, once whoever has it slows down.</summary>
        public bool CanBoard(PlayerWalker walker) =>
            walker.Car != null && BoardingRules.CanTakeSeat(Wrecked, Car.Driverless, walker.Car == this, Car.Velocity.magnitude, tumbleSpeed);

        /// <summary>
        /// Puts a player who is on foot at the wheel. False if they can't have it, for one because someone else
        /// got there first: walkers are asked one at a time, so there are never two in a seat.
        /// </summary>
        public bool GetIn(PlayerWalker walker)
        {
            if (!Car.Simulate || !CanBoard(walker)) return false;
            var who = walker.Car;
            GetOut(); // whoever borrowed it, if anyone
            if (!Car.Driverless) return false;
            who.Walker = null;
            SetDriver(who);
            Car.parked = false;
            if (who.Remove != null) who.Remove(walker);
            else Destroy(walker.gameObject);
            return true;
        }

        /// <summary>
        /// Puts someone at the wheel, given as their own car, or empties the seat with null. Nobody walks about.
        /// Clients use it to show what the host says.
        /// </summary>
        public void SetDriver(CarBoarding who)
        {
            if (Driver != null && Driver != who && Driver.Driving == this) Driver.Driving = null;
            if (who != null && who.Driving != null && who.Driving != this) who.Driving.SetDriver(null);
            Driver = who;
            if (who != null) who.Driving = who.lastDriven = this;
            Car.Driverless = true; // forgets what the last driver was doing
            Car.Driverless = who == null;
            if (TryGetComponent(out CarDriver seat)) seat.Occupied = who != null;
            if (TryGetComponent(out CarPaint paint)) paint.DressDriver();
        }

        void FixedUpdate()
        {
            if (!Car.Simulate) return;
            if (!Car.Driverless && Driver == null) SetDriver(null); // they left the game
            if (Car.Driverless && !Car.parked && Car.Velocity.magnitude < 1f && !BeingTowed()) Car.parked = true;

            if (Driving == null && Walker == null) FindPlayer();
            lastPlace = PlayerPosition;
            if (Walker != null && lastPlace.y < -100f) Walker.MoveTo(RescueSpot()); // off the edge of the world, and well below any ravine
        }

        /// <summary>This car's player is nowhere, so don't strand them.</summary>
        void FindPlayer()
        {
            // The car they borrowed went away with its owner. They are left standing where it was.
            bool carGone = !ReferenceEquals(Driving, null);
            Driving = null;
            if (!carGone && Car.Driverless)
            {
                SetDriver(this);
                Car.parked = false;
            }
            else if (walkerPrefab != null) StandUp(carGone ? lastPlace + Vector3.up * 0.5f : FreeSpot(), Quaternion.identity, Vector3.zero);
        }

        /// <summary>Somewhere to put this car's player when they are stuck: by the last car they drove.</summary>
        public Vector3 RescueSpot() => (lastDriven != null ? lastDriven : this).FreeSpot();

        bool BeingTowed()
        {
            foreach (var other in CarController.All)
                if (other != Car && other.TryGetComponent(out TowRope rope) && rope.Towed == Car) return true;
            return false;
        }

        /// <summary>Somewhere beside the car with ground and room to stand, or else its roof.</summary>
        public Vector3 FreeSpot()
        {
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            Quaternion level = heading.sqrMagnitude > 0.01f ? Quaternion.LookRotation(heading) : Quaternion.identity;
            // In order of choice: by the door, the other side, behind, in front. Metres from the car.
            var shape = CarBody.ShapeOf(this);
            StretchMap body = TryGetComponent(out CarFitter fitter) ? fitter.Body : default;
            float behind = body.Map(shape.boxes[0].Back) - 0.75f, ahead = body.Map(shape.boxes[0].Front) + 0.85f;
            foreach (var spot in new[] { new Vector3(-1.5f, 0f, shape.seat), new Vector3(1.5f, 0f, shape.seat), new Vector3(0f, 0f, behind), new Vector3(0f, 0f, ahead) })
            {
                Vector3 above = transform.position + level * spot + Vector3.up * 1.8f;
                if (!Physics.Raycast(above, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                Vector3 feet = hit.point + Vector3.up * 0.05f;
                if (Physics.CheckCapsule(feet + Vector3.up * 0.4f, feet + Vector3.up * 1.3f, 0.27f, ~0, QueryTriggerInteraction.Ignore)) continue;
                // Not through a wall or a tree.
                if (Blocked(transform.position + Vector3.up * 2.2f, feet + Vector3.up * 1.3f)) continue;
                return feet;
            }
            return transform.position + Vector3.up * 2.2f;
        }

        /// <summary>Whether anything but this car is in the way. On a slope its own roof often is.</summary>
        bool Blocked(Vector3 from, Vector3 to)
        {
            int count = Physics.RaycastNonAlloc(from, to - from, hits, Vector3.Distance(from, to), ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (hits[i].rigidbody != Car.Body) return true;
            return false;
        }
    }
}
