using System;
using Downhill.Cars;
using Downhill.Towing;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// Getting out of a car and back in. Only the machine simulating the car decides; NetworkCar tells the rest.
    /// Leaving a slow car puts the handbrake on. Bailing out of a fast one sends the driver tumbling, and the car
    /// carries on without them until it stops.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CarBoarding : MonoBehaviour
    {
        [Tooltip("Made when the driver gets out. Without one they have to stay in.")]
        public PlayerWalker walkerPrefab;
        [Tooltip("How close a player must be to the car to get in, metres.")]
        public float reach = 1.5f;
        [Tooltip("Getting out faster than this, m/s, ends in a tumble.")]
        public float tumbleSpeed = 5f;

        // Where to get out, in order of choice: by the door, the other side, behind, in front. Metres from the car.
        static readonly Vector3[] Spots =
        {
            new Vector3(-1.5f, 0f, -0.1f), new Vector3(1.5f, 0f, -0.1f), new Vector3(0f, 0f, -2.7f), new Vector3(0f, 0f, 2.8f),
        };

        static readonly RaycastHit[] hits = new RaycastHit[16];

        /// <summary>The driver, while they are out. Only known to the machine simulating the car.</summary>
        public PlayerWalker Walker { get; private set; }

        /// <summary>The driver has just got out. NetworkCar spawns them for everyone, and LocalCarInput gives them controls in the solo scenes.</summary>
        public event Action<PlayerWalker> GotOut;
        /// <summary>How to remove a walker, if destroying it isn't enough. Set by NetworkCar.</summary>
        public Action<PlayerWalker> Remove;

        /// <summary>The car is totalled, so nobody can get in or stow things on it. NetworkRun sets it on every machine.</summary>
        public bool Wrecked { get; set; }

        public CarController Car { get; private set; }

        void Awake() => Car = GetComponent<CarController>();
        void OnEnable() => Car.ExitRequested += GetOut;
        void OnDisable() => Car.ExitRequested -= GetOut;

        // The player left the game, or the car went away.
        void OnDestroy()
        {
            if (Walker != null) Destroy(Walker.gameObject);
        }

        public void GetOut()
        {
            if (!Car.Simulate || Car.Driverless || walkerPrefab == null) return;
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            Walker = Instantiate(walkerPrefab, FreeSpot(), heading.sqrMagnitude > 0.01f ? Quaternion.LookRotation(heading) : Quaternion.identity);
            Walker.name = name + " (on foot)";
            Walker.Car = this;
            if (TryGetComponent(out CarPaint paint)) Walker.SetColor(paint.Color);

            Vector3 velocity = Car.Velocity;
            SetDriverOut(true);
            if (velocity.magnitude < tumbleSpeed && !BeingTowed()) Car.parked = true;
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

        public void GetIn()
        {
            if (!Car.Simulate || !Car.Driverless) return;
            var leaving = Walker;
            Walker = null;
            Car.parked = false;
            SetDriverOut(false);
            if (leaving == null) return;
            if (Remove != null) Remove(leaving);
            else Destroy(leaving.gameObject);
        }

        /// <summary>Empties or fills the seat, without anyone walking about. Clients use it to show what the host says.</summary>
        public void SetDriverOut(bool isOut)
        {
            Car.Driverless = isOut;
            if (TryGetComponent(out CarDriver seat)) seat.Occupied = !isOut;
        }

        void FixedUpdate()
        {
            if (!Car.Simulate || !Car.Driverless) return;
            if (Walker == null) { GetIn(); return; } // lost somehow, so don't strand the player
            if (!Car.parked && Car.Velocity.magnitude < 1f && !BeingTowed()) Car.parked = true;
            if (Walker.transform.position.y < -100f) Walker.MoveTo(FreeSpot()); // off the edge of the world, and well below any ravine
        }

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
            foreach (var spot in Spots)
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
