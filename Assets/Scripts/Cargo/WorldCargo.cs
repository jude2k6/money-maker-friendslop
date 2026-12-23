using System.Collections.Generic;
using Downhill.OnFoot;
using Downhill.Rules.Economy;
using Downhill.Rules.Run;
using UnityEngine;

namespace Downhill.Cargo
{
    /// <summary>
    /// A piece of cargo in the world: loose on the ground, in someone's arms, or stowed on a car. Loose, it is an
    /// ordinary physics object. Held, its physics is off and it follows whatever holds it. It isn't made a child of
    /// the holder, because network objects can't be moved about like that freely. The machine simulating the cars
    /// decides everything. Everywhere else NetworkCargo says who holds it.
    /// </summary>
    [DefaultExecutionOrder(-50)] // in place before RattleAnimator looks at how it moved
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    public class WorldCargo : MonoBehaviour
    {
        [Tooltip("What it is, what it's worth and the state it's in.")]
        public CargoItem item = new CargoItem();
        [Tooltip("Seconds after a damaging knock before another one counts, so one crash isn't several.")]
        public float hitCooldown = 0.25f;

        static readonly List<WorldCargo> all = new List<WorldCargo>();
        /// <summary>Every piece of cargo in the scene.</summary>
        public static IReadOnlyList<WorldCargo> All => all;

        /// <summary>False on network clients, as for CarController.</summary>
        public bool Simulate { get; set; } = true;
        public Rigidbody Body { get; private set; }
        public BoxCollider Box { get; private set; }
        public CargoType Type { get; private set; }

        /// <summary>Whose arms it is in, if anyone's.</summary>
        public WalkerHands Carrier { get; private set; }
        /// <summary>The car it is stowed on, if any, and where on it.</summary>
        public CarCargo Car { get; private set; }
        public int Slot { get; private set; }
        public bool IsLoose { get; private set; } = true;
        /// <summary>For cargo that needs two cars, and null for the rest. Strapped on, it is still loose.</summary>
        public CargoStraps Straps { get; private set; }

        Vector3 home;
        Quaternion homeRotation;
        float safeUntil;

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            Box = GetComponent<BoxCollider>();
            Type = CargoCatalogue.Get(item.typeId);
            Body.mass = Type.weightKg;
            home = transform.position;
            homeRotation = transform.rotation;
            if (Type.twoCar) Straps = gameObject.AddComponent<CargoStraps>();
        }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);
        void OnDestroy() => LeaveHolder();

        public void PutInHands(WalkerHands hands) => SetHolder(hands, null, 0);
        public void PutOnCar(CarCargo car, int slot) => SetHolder(null, car, slot);

        /// <summary>Lets go of it where it is, moving at this speed.</summary>
        public void Release(Vector3 velocity)
        {
            Follow(); // the holder may have moved since the last frame
            Release(transform.position, transform.rotation, velocity);
        }

        /// <summary>
        /// Lets go of it after a crash or a fall. Held cargo's own collider is off, so it may be in the ground (under a car
        /// on its roof) or in whatever hit its holder. Then it is let go above the holder instead: a body that starts
        /// under the terrain falls for ever.
        /// </summary>
        /// <param name="from">The middle of the holder, which is never in the ground.</param>
        public void ReleaseClear(Vector3 velocity, Rigidbody holder, Vector3 from)
        {
            Follow();
            Physics.SyncTransforms(); // something else may just have been let go too
            Vector3 middle = transform.TransformPoint(Box.center);
            if (!Blocked(from, middle, holder) && !Overlaps(middle, transform.rotation, holder))
            {
                Release(transform.position, transform.rotation, velocity);
                return;
            }
            Quaternion level = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            Vector3 foot = from + Vector3.up * 1.7f;
            for (int i = 0; i < 3 && Overlaps(foot + Vector3.up * Box.size.y * 0.5f, level, holder); i++) foot += Vector3.up * Box.size.y;
            Release(foot - level * Foot, level, velocity);
        }

        static readonly RaycastHit[] hits = new RaycastHit[16];
        static readonly Collider[] near = new Collider[16];

        static bool Blocked(Vector3 from, Vector3 to, Rigidbody holder)
        {
            int count = Physics.RaycastNonAlloc(from, to - from, hits, Vector3.Distance(from, to), ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (hits[i].rigidbody != holder) return true;
            return false;
        }

        bool Overlaps(Vector3 middle, Quaternion rotation, Rigidbody holder)
        {
            int count = Physics.OverlapBoxNonAlloc(middle, Box.size * 0.45f, near, rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) if (near[i].attachedRigidbody != holder) return true;
            return false;
        }

        /// <summary>Lets go of it somewhere else.</summary>
        public void Release(Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            SetHolder(null, null, 0);
            transform.SetPositionAndRotation(position, rotation);
            if (!Simulate) return;
            Body.position = position;
            Body.rotation = rotation;
            Body.linearVelocity = velocity;
            Body.angularVelocity = Vector3.zero;
            safeUntil = Time.time + hitCooldown; // a crash that threw it off has already hurt it
        }

        void SetHolder(WalkerHands hands, CarCargo car, int slot)
        {
            LeaveHolder();
            if (Straps != null) Straps.ReleaseAll();
            Carrier = hands;
            Car = car;
            Slot = slot;
            IsLoose = hands == null && car == null;
            if (hands != null) hands.Held = this;
            if (car != null) car.Put(slot, this);

            Box.enabled = IsLoose; // or it would shove whoever holds it. In someone's arms, WalkerHands stands in for it
            if (Simulate)
            {
                Body.isKinematic = !IsLoose;
                Body.interpolation = IsLoose ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            }
            Follow();
        }

        void LeaveHolder()
        {
            // On a client the next item can arrive before this one has left.
            if (Carrier != null && Carrier.Held == this) Carrier.Held = null;
            if (Car != null) Car.Take(Slot, this);
        }

        void LateUpdate()
        {
            // The holder left the game, or their car did.
            if (!IsLoose && Carrier == null && Car == null && Simulate) Release(Vector3.zero);
            Follow();
        }

        void Follow()
        {
            if (Carrier != null) Stand(Carrier.transform, Carrier.HoldPoint(this));
            else if (Car != null) Stand(Car.transform, Car.StowPoint(Slot, this));
        }

        void Stand(Transform holder, Vector3 localPoint) =>
            transform.SetPositionAndRotation(holder.TransformPoint(localPoint) - holder.rotation * Foot, holder.rotation);

        /// <summary>The middle of its underside, in its own space.</summary>
        public Vector3 Foot => Box.center + Vector3.down * Box.size.y * 0.5f;

        void FixedUpdate()
        {
            // Off the edge of the world, and well below any ravine. There's no other way to get it back.
            if (Simulate && IsLoose && transform.position.y < -100f) Release(home, homeRotation, Vector3.zero);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (Simulate && IsLoose) Knock(collision.impulse.magnitude / Body.mass);
        }

        /// <summary>Damages it if the knock, a change in speed in m/s, is hard enough.</summary>
        public void Knock(float changeInSpeed)
        {
            if (Time.time < safeUntil) return;
            float severity = CargoImpact.Severity(changeInSpeed, stowed: Car != null);
            if (severity <= 0f) return;
            safeUntil = Time.time + hitCooldown;
            item.ApplyImpact(severity);
        }

        public string Describe()
        {
            string bound = item.destinationStop == 0 ? "" // not part of a run
                : item.destinationStop == EconomyConfig.StagesPerMountain ? ", for the base" : $", for camp {item.destinationStop}";
            return $"{RunText.Name(item)} ({item.condition:P0}{bound})";
        }
    }
}
